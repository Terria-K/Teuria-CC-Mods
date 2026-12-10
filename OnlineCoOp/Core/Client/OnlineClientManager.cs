using LiteNetLib;
using LiteNetLib.Utils;
using Microsoft.Extensions.Logging;
using Teuria.OnlineCoOp.TheServer;

namespace Teuria.OnlineCoOp.TheClient;

public enum ConnectionStatus
{
    Disconnected,
    Connecting,
    Connected
}

public sealed class ClientManager
{
    public static ClientManager Instance { get; private set; } = null!;

    private readonly EventBasedNetListener listener = new();
    private readonly NetDataWriter writer = new();
    private NetManager? manager;
    private NetPeer? server;
    private bool announceRoster;

    public ConnectionStatus Status { get; private set; }
    public byte PlayerIndex { get; private set; }
    public int LobbyPlayerCount { get; private set; }
    public string? LastError { get; private set; }
    public bool IsHost => Status == ConnectionStatus.Connected && PlayerIndex == NetConstants.HostIndex;
    public bool IsConnected => Status == ConnectionStatus.Connected;

    public ClientManager()
    {
        Instance = this;
        listener.PeerConnectedEvent += OnConnected;
        listener.PeerDisconnectedEvent += OnDisconnected;
        listener.NetworkReceiveEvent += OnReceive;
    }

    public void Connect(string host, int port, string password)
    {
        Close();
        LastError = null;
        manager = new NetManager(listener) { AutoRecycle = true, DisconnectTimeout = 10000 };
        manager.Start();
        announceRoster = false;
        var request = new NetDataWriter();
        request.Put(NetConstants.ConnectionKey);
        request.Put(CrewRoster.Sanitize(CrewRoster.Settings.Name));
        request.Put(password);
        server = manager.Connect(host, port, request);
        Status = server is null ? ConnectionStatus.Disconnected : ConnectionStatus.Connecting;
    }

    public void Disconnect()
    {
        Close();
        SteamLobby.Leave();
    }

    private void Close()
    {
        manager?.Stop(true);
        manager = null;
        server = null;
        Status = ConnectionStatus.Disconnected;
        LobbyPlayerCount = 0;
        CrewRoster.Clear();
        CrewAssignment.Clear();
        CoOpSession.End();
    }

    public void Poll() => manager?.PollEvents();

    public bool TryGetLatency(out int roundTrip, out float silenceMs)
    {
        if (IsHost)
        {
            return ServerManager.Instance.TryGetWorstLatency(out roundTrip, out silenceMs);
        }

        roundTrip = server?.RoundTripTime ?? 0;
        silenceMs = server?.TimeSinceLastPacket ?? 0;
        return IsConnected && server is not null;
    }

    public NetDataWriter Begin(PacketType type)
    {
        writer.Reset();
        writer.Put((byte)type);
        return writer;
    }

    public void Send(NetDataWriter data)
    {
        server?.Send(data, DeliveryMethod.ReliableOrdered);
    }

    private void OnConnected(NetPeer peer)
    {
        Status = ConnectionStatus.Connected;
    }

    private void OnDisconnected(NetPeer peer, DisconnectInfo info)
    {
        if (peer != server)
        {
            return;
        }

        LastError = info.Reason switch
        {
            DisconnectReason.DisconnectPeerCalled => null,
            DisconnectReason.ConnectionRejected => RejectMessage(info.AdditionalData),
            DisconnectReason.ConnectionFailed => Localize("unreachable"),
            DisconnectReason.Timeout => Localize("timedOut"),
            DisconnectReason.RemoteConnectionClose => Localize("hostClosed"),
            _ => info.Reason.ToString()
        };

        ModEntry.Instance.Logger.LogInformation("Disconnected from host: {reason}", info.Reason);
        bool hostLost = CoOpSession.IsActive && info.Reason != DisconnectReason.DisconnectPeerCalled;
        server = null;
        Status = ConnectionStatus.Disconnected;
        LobbyPlayerCount = 0;
        CrewRoster.Clear();
        CrewAssignment.Clear();
        CoOpSession.End();
        SteamLobby.Leave();
        if (hostLost)
        {
            CrewHandover.ExplodeShip(MG.inst.g, "hostLost");
        }
    }

    private static string RejectMessage(NetPacketReader data)
    {
        var reason = data.TryGetByte(out byte value) ? (RejectReason)value : RejectReason.Version;
        return Localize(reason switch
        {
            RejectReason.Full => "rejectFull",
            RejectReason.Password => "rejectPassword",
            RejectReason.Started => "rejectStarted",
            _ => "rejectVersion"
        });
    }

    private static string Localize(string key) => ModEntry.Instance.Localizations.Localize(["lobby", "errors", key]);

    private void ReadLobby(NetPacketReader reader)
    {
        Span<bool> wasPresent = stackalloc bool[NetConstants.MaxPlayers];
        var previousNames = new string[NetConstants.MaxPlayers];
        for (int i = 0; i < NetConstants.MaxPlayers; i++)
        {
            wasPresent[i] = CrewRoster.IsPresent(i);
            previousNames[i] = CrewRoster.NameOf(i);
        }

        LobbyPlayerCount = reader.GetByte();
        CoOpSession.PlayerCount = Math.Max(1, LobbyPlayerCount);
        CrewRoster.Clear();
        for (int i = 0; i < LobbyPlayerCount; i++)
        {
            int index = reader.GetByte();
            CrewRoster.Set(index, reader.GetString(), reader.GetBool());
        }
        CrewStats.RefreshNames();

        if (announceRoster)
        {
            AnnounceRosterChanges(wasPresent, previousNames);
        }
        announceRoster = true;
    }

    private void AnnounceRosterChanges(ReadOnlySpan<bool> wasPresent, string[] previousNames)
    {
        for (int i = 0; i < NetConstants.MaxPlayers; i++)
        {
            bool isPresent = CrewRoster.IsPresent(i);
            string name = CrewRoster.NameOf(i);
            object? tokens = null;
            string? key = null;
            if (!wasPresent[i] && isPresent && i != PlayerIndex)
            {
                key = "joined";
                tokens = new { Name = name };
            }
            else if (wasPresent[i] && !isPresent)
            {
                key = "left";
                tokens = new { Name = previousNames[i] };
            }
            else if (wasPresent[i] && isPresent && previousNames[i] != name)
            {
                key = "renamed";
                tokens = new { Old = previousNames[i], Name = name };
            }

            if (key is not null)
            {
                CrewChat.Notice((byte)i, ModEntry.Instance.Localizations.Localize(["chat", key], tokens));
            }
        }
    }

    private void OnReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        if (reader.AvailableBytes == 0)
        {
            return;
        }

        try
        {
            switch ((PacketType)reader.GetByte())
            {
                case PacketType.Welcome:
                    PlayerIndex = reader.GetByte();
                    break;
                case PacketType.Lobby:
                    ReadLobby(reader);
                    break;
                case PacketType.DeckSnapshot:
                    CrewHandover.ReceiveBackup(reader.GetByte(), reader.GetRemainingBytesSpan());
                    break;
                case PacketType.CrewLeft:
                    CrewHandover.OnCrewLeft(MG.inst.g.state, reader.GetByte());
                    break;
                case PacketType.ShipLost:
                    CrewHandover.ExplodeShip(MG.inst.g, "hostAbandoned");
                    break;
                case PacketType.LobbyConfig:
                    reader.GetByte();
                    CrewAssignment.Read(reader);
                    break;
                case PacketType.StartRun:
                    ClientMessages.StartRun(reader, PlayerIndex);
                    break;
                case PacketType.Actions:
                    ClientMessages.Actions(reader, PlayerIndex);
                    break;
                case PacketType.StatusDelta:
                    ClientMessages.StatusDelta(reader);
                    break;
                case PacketType.EndTurnVotes:
                    CoOpSession.EndTurnVotes = reader.GetByte();
                    CoOpSession.PlayerCount = reader.GetByte();
                    break;
                case PacketType.EndTurnResolved:
                    CoOpSession.ResolveEndTurn();
                    break;
                case PacketType.ArtifactGained:
                    reader.GetByte();
                    ArtifactSync.ApplyGained(MG.inst.g.state, reader.GetRemainingBytesSpan());
                    break;
                case PacketType.ArtifactLost:
                    reader.GetByte();
                    ArtifactSync.ApplyLost(MG.inst.g.state, reader.GetString());
                    break;
                case PacketType.ChoiceResolved:
                    reader.GetByte();
                    DialogueSyncPatches.Enqueue(new ChoicePick(
                        reader.GetByte(),
                        reader.GetString(),
                        reader.GetInt(),
                        reader.GetInt(),
                        reader.GetBool(),
                        reader.GetString()
                    ));
                    break;
                case PacketType.CombatGo:
                    CoOpSession.CombatGoIndex = Math.Max(CoOpSession.CombatGoIndex, reader.GetInt());
                    break;
                case PacketType.NodeDialogue:
                    reader.GetByte();
                    CoOpSession.PendingNodeDialogue = new NodeDialogue(
                        new Vec(reader.GetInt(), reader.GetInt()),
                        reader.GetString(),
                        reader.GetUInt(),
                        reader.GetUInt()
                    );
                    break;
                case PacketType.Chat:
                    CrewChat.Receive(reader.GetByte(), reader.GetString());
                    break;
                case PacketType.HandSnapshot:
                    CrewHands.ReceiveSnapshot(reader.GetByte(), reader.GetInt(), reader.GetRemainingBytesSpan());
                    break;
                case PacketType.CardSuggestion:
                    CrewHands.ReceiveSuggestion(reader.GetByte(), reader.GetByte(), reader.GetInt(), reader.GetString());
                    break;
                case PacketType.ChecksumRequest:
                    CombatSync.ChecksumRequested = true;
                    break;
                case PacketType.ResyncRequest:
                    CombatSync.SendSnapshot(MG.inst.g.state);
                    break;
                case PacketType.ResyncState:
                    CombatSync.Apply(MG.inst.g.state, reader.GetRemainingBytesSpan());
                    break;
                case PacketType.SyncResult:
                    CombatSync.Report(reader.GetByte());
                    break;
                case PacketType.ChoiceVotes:
                    DialogueSyncPatches.ReceiveVotes(reader);
                    break;
                case PacketType.ChoiceDecide:
                    DialogueSyncPatches.Decide(MG.inst.g, reader.GetByte(), reader.GetString(), reader.GetInt(), reader.GetInt());
                    break;
                case PacketType.DialogueScript:
                    reader.GetByte();
                    DialogueScriptSync.Receive(reader.GetInt(), reader.GetString(), reader.GetUInt());
                    break;
                case PacketType.DialogueAdvance:
                    reader.GetByte();
                    DialogueAdvanceSync.Receive(reader.GetString(), reader.GetInt());
                    break;
                case PacketType.HullDelta:
                    reader.GetByte();
                    ShopSync.ReceiveHull(MG.inst.g.state, reader.GetInt(), reader.GetInt());
                    break;
                case PacketType.MapVotes:
                    ClientMessages.MapVotes(reader);
                    break;
                case PacketType.MapTravel:
                    Array.Clear(CoOpSession.MapVotes);
                    CoOpSession.PendingTravel = new Vec(reader.GetInt(), reader.GetInt());
                    break;
            }
        }
        catch (Exception e)
        {
            ModEntry.Instance.Logger.LogError(e, "Failed to handle packet");
        }
    }
}
