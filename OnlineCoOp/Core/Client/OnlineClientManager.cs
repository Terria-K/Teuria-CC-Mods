using LiteNetLib;
using LiteNetLib.Utils;
using Microsoft.Extensions.Logging;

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

    public void Connect(string host, int port)
    {
        Disconnect();
        LastError = null;
        manager = new NetManager(listener) { AutoRecycle = true, DisconnectTimeout = 10000 };
        manager.Start();
        var request = new NetDataWriter();
        request.Put(NetConstants.ConnectionKey);
        request.Put(CrewRoster.Sanitize(CrewRoster.Settings.Name));
        server = manager.Connect(host, port, request);
        Status = server is null ? ConnectionStatus.Disconnected : ConnectionStatus.Connecting;
    }

    public void Disconnect()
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
            DisconnectReason.RemoteConnectionClose => "Host closed the session.",
            DisconnectReason.ConnectionRejected => "Session is full or running a different version.",
            DisconnectReason.ConnectionFailed => "Could not reach the host.",
            DisconnectReason.Timeout => "Connection timed out.",
            _ => info.Reason.ToString()
        };

        ModEntry.Instance.Logger.LogInformation("Disconnected from host: {reason}", info.Reason);
        server = null;
        Status = ConnectionStatus.Disconnected;
        LobbyPlayerCount = 0;
        CrewRoster.Clear();
        CrewAssignment.Clear();
        CoOpSession.End();
    }

    private void ReadLobby(NetPacketReader reader)
    {
        LobbyPlayerCount = reader.GetByte();
        CoOpSession.PlayerCount = Math.Max(1, LobbyPlayerCount);
        CrewRoster.Clear();
        for (int i = 0; i < LobbyPlayerCount; i++)
        {
            int index = reader.GetByte();
            CrewRoster.Set(index, reader.GetString());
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
