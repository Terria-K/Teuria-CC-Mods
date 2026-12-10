using LiteNetLib;
using LiteNetLib.Utils;
using Microsoft.Extensions.Logging;

namespace Teuria.OnlineCoOp.TheServer;

public sealed class ServerManager
{
    public static ServerManager Instance { get; private set; } = null!;

    private readonly EventBasedNetListener listener = new();
    private readonly NetDataWriter writer = new();
    private readonly NetPeer?[] slots = new NetPeer?[NetConstants.MaxPlayers];
    private readonly string[] names = new string[NetConstants.MaxPlayers];
    private readonly bool[] endTurnVotes = new bool[NetConstants.MaxPlayers];
    private readonly VoteBox<(int X, int Y)> mapVotes = new();
    private readonly VoteBox<int> choiceVotes = new();
    private readonly int[] combatReady = new int[NetConstants.MaxPlayers];
    private int combatGo;
    private string choiceScript = "";
    private string advanceScript = "";
    private int advanceLine = -1;
    private int choiceLine = -1;
    private NetManager? manager;
    private bool runStarted;

    public bool IsRunning => manager?.IsRunning ?? false;
    public int Port => manager?.LocalPort ?? 0;

    public int PlayerCount
    {
        get
        {
            int count = 0;
            foreach (var slot in slots)
            {
                if (slot is not null)
                {
                    count++;
                }
            }
            return count;
        }
    }

    public ServerManager()
    {
        Instance = this;
        listener.ConnectionRequestEvent += OnConnectionRequest;
        listener.PeerConnectedEvent += OnPeerConnected;
        listener.PeerDisconnectedEvent += OnPeerDisconnected;
        listener.NetworkReceiveEvent += OnReceive;
    }

    public bool Start(int port)
    {
        Stop();
        manager = new NetManager(listener) { AutoRecycle = true, DisconnectTimeout = 10000 };
        if (manager.Start(port))
        {
            return true;
        }

        manager = null;
        return false;
    }

    public void Stop()
    {
        manager?.Stop(true);
        manager = null;
        runStarted = false;
        Array.Clear(slots);
        Array.Clear(names);
        Array.Clear(endTurnVotes);
        mapVotes.Clear();
        ResetRunState();
    }

    private void ResetRunState()
    {
        Array.Clear(combatReady);
        combatGo = 0;
        choiceVotes.Clear();
        choiceScript = "";
        choiceLine = -1;
        ForgetAdvance();
    }

    public void Poll() => manager?.PollEvents();

    private void OnConnectionRequest(ConnectionRequest request)
    {
        if (runStarted || PlayerCount >= NetConstants.MaxPlayers)
        {
            request.Reject();
            return;
        }

        var data = request.Data;
        if (!data.TryGetString(out var key) || key != NetConstants.ConnectionKey)
        {
            request.Reject();
            return;
        }

        string name = data.TryGetString(out var requested) ? CrewRoster.Sanitize(requested ?? "") : "";
        request.Accept().Tag = name;
    }

    private void OnPeerConnected(NetPeer peer)
    {
        int index = Array.IndexOf(slots, null);
        if (index < 0)
        {
            manager!.DisconnectPeer(peer);
            return;
        }

        slots[index] = peer;
        names[index] = peer.Tag as string ?? "";
        peer.Tag = (byte)index;
        ModEntry.Instance.Logger.LogInformation("Player {index} connected from {endpoint}", index, peer);

        Begin(PacketType.Welcome).Put((byte)index);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);

        BroadcastLobby();
    }

    private void OnPeerDisconnected(NetPeer peer, DisconnectInfo info)
    {
        if (peer.Tag is not byte index || slots[index] != peer)
        {
            return;
        }

        ModEntry.Instance.Logger.LogInformation("Player {index} disconnected: {reason}", index, info.Reason);
        slots[index] = null;
        names[index] = "";
        endTurnVotes[index] = false;
        mapVotes.Remove(index);
        combatReady[index] = 0;
        choiceVotes.Remove(index);
        BroadcastLobby();
        TryResolveEndTurn();
        ResolveMapVote();
        ResolveChoiceVote();
        TryStartCombat();
    }

    private void OnReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        if (peer.Tag is not byte sender || reader.AvailableBytes == 0)
        {
            return;
        }

        var type = (PacketType)reader.GetByte();
        switch (type)
        {
            case PacketType.StartRun when sender == NetConstants.HostIndex:
                runStarted = true;
                Array.Clear(endTurnVotes);
                mapVotes.Clear();
                ResetRunState();
                Begin(PacketType.StartRun).Put((byte)PlayerCount);
                writer.Put(reader.GetRemainingBytesSpan());
                manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered);
                break;
            case PacketType.Hello:
                names[sender] = CrewRoster.Sanitize(reader.GetString());
                BroadcastLobby();
                break;
            case PacketType.Actions:
                Relay(PacketType.Actions, sender, reader, null);
                break;
            case PacketType.LobbyConfig when sender == NetConstants.HostIndex:
                Relay(type, sender, reader, peer);
                break;
            case PacketType.NodeDialogue when sender == NetConstants.HostIndex:
            case PacketType.DialogueScript when sender == NetConstants.HostIndex:
                ForgetAdvance();
                Relay(type, sender, reader, peer);
                break;
            case PacketType.DialogueAdvance:
                RelayAdvance(sender, reader);
                break;
            case PacketType.ChoiceVote:
                CastChoiceVote(sender, reader);
                break;
            case PacketType.Chat:
            case PacketType.CardSuggestion:
                Relay(type, sender, reader, null);
                break;
            case PacketType.StatusDelta:
            case PacketType.HullDelta:
            case PacketType.HandSnapshot:
            case PacketType.ArtifactGained:
            case PacketType.ArtifactLost:
                Relay(type, sender, reader, peer);
                break;
            case PacketType.EndTurn:
                endTurnVotes[sender] = true;
                TryResolveEndTurn();
                break;
            case PacketType.MapVote:
                mapVotes.Cast(sender, (reader.GetInt(), reader.GetInt()));
                ResolveMapVote();
                break;
            case PacketType.ChoicePick when sender == NetConstants.HostIndex:
                ForgetAdvance();
                Relay(PacketType.ChoiceResolved, sender, reader, null);
                break;
            case PacketType.CombatReady:
                combatReady[sender] = Math.Max(combatReady[sender], reader.GetInt());
                TryStartCombat();
                break;
        }
    }

    private void Relay(PacketType type, byte sender, NetPacketReader reader, NetPeer? exclude)
    {
        Begin(type).Put(sender);
        writer.Put(reader.GetRemainingBytesSpan());

        if (exclude is null)
        {
            manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered);
        }
        else
        {
            manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered, exclude);
        }
    }

    private void TryResolveEndTurn()
    {
        int votes = 0;
        int players = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] is null)
            {
                continue;
            }

            players++;
            if (endTurnVotes[i])
            {
                votes++;
            }
        }

        if (votes == 0)
        {
            return;
        }

        if (votes < players)
        {
            Begin(PacketType.EndTurnVotes).Put((byte)votes);
            writer.Put((byte)players);
            manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered);
            return;
        }

        Array.Clear(endTurnVotes);
        Begin(PacketType.EndTurnResolved);
        manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered);
    }

    private void ForgetAdvance()
    {
        advanceScript = "";
        advanceLine = -1;
    }

    private void RelayAdvance(byte sender, NetPacketReader reader)
    {
        int start = reader.Position;
        string script = reader.GetString();
        int line = reader.GetInt();
        if (script == advanceScript && line == advanceLine)
        {
            return;
        }

        advanceScript = script;
        advanceLine = line;
        reader.SetPosition(start);
        Relay(PacketType.DialogueAdvance, sender, reader, null);
    }

    private void CastChoiceVote(byte sender, NetPacketReader reader)
    {
        string script = reader.GetString();
        int line = reader.GetInt();
        int choice = reader.GetInt();
        if (script != choiceScript || line != choiceLine)
        {
            choiceVotes.Clear();
            choiceScript = script;
            choiceLine = line;
        }

        choiceVotes.Cast(sender, choice);
        ResolveChoiceVote();
    }

    private void ResolveChoiceVote()
    {
        if (choiceLine < 0)
        {
            return;
        }

        if (choiceVotes.TryResolve(slots, out int choice, out int owner))
        {
            if (slots[NetConstants.HostIndex] is { } host)
            {
                Begin(PacketType.ChoiceDecide).Put((byte)owner);
                writer.Put(choiceScript);
                writer.Put(choiceLine);
                writer.Put(choice);
                host.Send(writer, DeliveryMethod.ReliableOrdered);
            }

            choiceLine = -1;
            choiceScript = "";
            return;
        }

        Begin(PacketType.ChoiceVotes).Put(choiceScript);
        writer.Put(choiceLine);
        choiceVotes.Write(writer, slots, static (w, vote) => w.Put(vote));
        manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered);
    }

    private void ResolveMapVote()
    {
        if (mapVotes.TryResolve(slots, out var destination))
        {
            Begin(PacketType.MapTravel).Put(destination.X);
            writer.Put(destination.Y);
        }
        else
        {
            mapVotes.Write(Begin(PacketType.MapVotes), slots, WriteMapVote);
        }

        manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered);
    }

    private void TryStartCombat()
    {
        int ready = int.MaxValue;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] is not null)
            {
                ready = Math.Min(ready, combatReady[i]);
            }
        }

        if (ready == int.MaxValue || ready <= combatGo)
        {
            return;
        }

        combatGo = ready;
        Begin(PacketType.CombatGo).Put(combatGo);
        manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered);
    }

    private static void WriteMapVote(NetDataWriter writer, (int X, int Y) node)
    {
        writer.Put(node.X);
        writer.Put(node.Y);
    }

    private void BroadcastLobby()
    {
        Begin(PacketType.Lobby).Put((byte)PlayerCount);
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] is not null)
            {
                writer.Put((byte)i);
                writer.Put(names[i] ?? "");
            }
        }
        manager!.SendToAll(writer, DeliveryMethod.ReliableOrdered);
    }

    private NetDataWriter Begin(PacketType type)
    {
        writer.Reset();
        writer.Put((byte)type);
        return writer;
    }
}
