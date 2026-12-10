using LiteNetLib;
using Microsoft.Extensions.Logging;

namespace Teuria.OnlineCoOp.TheClient;

public static class ClientMessages
{
    private static readonly HashSet<Type> LocalOnlyActions = [
        typeof(AAddCard),
        typeof(ADrawCard),
        typeof(ADiscard),
        typeof(APlayOtherCard),
        typeof(AReverseHand),
        typeof(AShuffleHand),
        typeof(ACardOffering),
        typeof(ACardSelect),
        typeof(AArtifactOffering)
    ];

    public static bool IsLocalOnly(CardAction action) => LocalOnlyActions.Contains(action.GetType());

    public static void StartRun(NetPacketReader reader, byte localIndex)
    {
        int playerCount = reader.GetByte();
        uint seed = reader.GetUInt();
        string shipKey = reader.GetString();
        int difficulty = reader.GetInt();
        int charCount = reader.GetByte();
        var crew = new List<(Deck Deck, byte Owner)>(charCount);
        for (int i = 0; i < charCount; i++)
        {
            crew.Add(((Deck)reader.GetInt(), reader.GetByte()));
        }
        var chars = crew.ConvertAll(member => member.Deck);

        if (!StarterShip.ships.TryGetValue(shipKey, out var ship))
        {
            ModEntry.Instance.Logger.LogError("Host picked ship '{ship}' which is not installed", shipKey);
            ClientManager.Instance.Disconnect();
            return;
        }

        var state = MG.inst.g.state;
        CoOpSession.Begin(localIndex, playerCount, seed, crew);
        HostProgress.Begin(reader, state);

        state.CleanupDailyRun();
        state.PopulateRun(ship, null, chars, false, difficulty, seed, true);
    }

    public static void Actions(NetPacketReader reader, byte localIndex)
    {
        byte sender = reader.GetByte();
        bool fromSelf = sender == localIndex;
        if (fromSelf)
        {
            ActionCapture.Acknowledge();
        }

        var batch = NetCodec.Decode<List<QueuedActions>>(reader.GetRemainingBytesSpan()) ?? [];

        if (!CoOpSession.IsActive || MG.inst.g.state.route is not Combat combat)
        {
            return;
        }

        CrewStats.OnBatch(sender, batch);

        foreach (var queued in batch)
        {
            var actions = fromSelf ? queued.Actions : queued.Actions.FindAll(a => !IsLocalOnly(a));
            if (actions.Count == 0)
            {
                continue;
            }

            if (queued.Immediate)
            {
                combat.QueueImmediate(actions);
            }
            else
            {
                combat.Queue(actions);
            }
        }
    }

    public static void MapVotes(NetPacketReader reader)
    {
        Array.Clear(CoOpSession.MapVotes);
        for (int i = reader.GetByte(); i > 0; i--)
        {
            int player = reader.GetByte();
            var node = new Vec(reader.GetInt(), reader.GetInt());
            if (player < CoOpSession.MapVotes.Length)
            {
                CoOpSession.MapVotes[player] = node;
            }
        }
    }

    public static void StatusDelta(NetPacketReader reader)
    {
        reader.GetByte();
        if (!CoOpSession.IsActive)
        {
            return;
        }

        var ship = MG.inst.g.state.ship;
        for (int i = reader.GetByte(); i > 0; i--)
        {
            var status = (Status)reader.GetInt();
            ship.Set(status, ship.Get(status) + reader.GetInt());
        }
    }
}
