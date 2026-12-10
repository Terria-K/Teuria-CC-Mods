using LiteNetLib.Utils;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public static class ActionCapture
{
    private static readonly List<QueuedActions> captured = [];
    private static readonly Dictionary<Status, int> statusSnapshot = [];
    private static readonly List<(Status Status, int Delta)> statusDeltas = [];
    private static int depth;
    private static SharedRngs sharedRngs;
    private static string? captureSource;
    private static int captureSourceDeck;

    public static bool IsCapturing => depth > 0;

    public static int Outstanding { get; private set; }

    public static void ResetOutstanding() => Outstanding = 0;

    public static void Acknowledge() => Outstanding = Math.Max(0, Outstanding - 1);

    public static void Begin(State state, Card? source = null)
    {
        if (!CoOpSession.IsActive || !ClientManager.Instance.IsConnected)
        {
            return;
        }

        if (depth++ > 0)
        {
            return;
        }

        sharedRngs = CoOpRng.Isolate(state);
        captureSource = source?.GetLocName();
        captureSourceDeck = source is null ? 0 : (int)source.GetMeta().deck;
        captured.Clear();
        statusSnapshot.Clear();
        foreach (var (status, amount) in state.ship.statusEffects)
        {
            statusSnapshot[status] = amount;
        }
    }

    public static void End(State state)
    {
        if (depth == 0 || --depth > 0)
        {
            return;
        }

        CoOpRng.Restore(state, sharedRngs);

        if (captured.Count > 0)
        {
            var writer = ClientManager.Instance.Begin(PacketType.Actions);
            writer.Put(NetCodec.Encode(captured));
            ClientManager.Instance.Send(writer);
            Outstanding++;
            captured.Clear();
        }

        SendStatusDeltas(state.ship);
    }

    public static bool TryCapture(bool immediate, CardAction? action)
    {
        if (depth == 0)
        {
            return false;
        }

        if (action is not null)
        {
            captured.Add(new QueuedActions(immediate, [action], captureSource, captureSourceDeck));
        }

        return true;
    }

    public static bool TryCapture(bool immediate, IEnumerable<CardAction>? actions)
    {
        if (depth == 0)
        {
            return false;
        }

        if (actions is not null)
        {
            captured.Add(new QueuedActions(immediate, [.. actions], captureSource, captureSourceDeck));
        }

        return true;
    }

    private static void SendStatusDeltas(Ship ship)
    {
        statusDeltas.Clear();
        foreach (var (status, amount) in ship.statusEffects)
        {
            int delta = amount - statusSnapshot.GetValueOrDefault(status);
            if (delta != 0)
            {
                statusDeltas.Add((status, delta));
            }
        }

        foreach (var (status, before) in statusSnapshot)
        {
            if (before != 0 && !ship.statusEffects.ContainsKey(status))
            {
                statusDeltas.Add((status, -before));
            }
        }

        if (statusDeltas.Count == 0)
        {
            return;
        }

        NetDataWriter writer = ClientManager.Instance.Begin(PacketType.StatusDelta);
        writer.Put((byte)statusDeltas.Count);
        foreach (var (status, delta) in statusDeltas)
        {
            writer.Put((int)status);
            writer.Put(delta);
        }
        ClientManager.Instance.Send(writer);
    }
}
