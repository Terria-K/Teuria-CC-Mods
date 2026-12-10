using HarmonyLib;
using Microsoft.Extensions.Logging;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class CrewHandover
{
    private const double MinSnapshotInterval = 1.0;
    private const double CheckInterval = 0.25;

    private static readonly List<Card>?[] backups = new List<Card>?[NetConstants.MaxPlayers];
    private static int lastSignature;
    private static double lastSendTime = double.NegativeInfinity;
    private static double lastCheckTime = double.NegativeInfinity;

    public static void Reset()
    {
        Array.Clear(backups);
        lastSignature = 0;
        lastSendTime = double.NegativeInfinity;
        lastCheckTime = double.NegativeInfinity;
    }

    public static void Update(State state)
    {
        var client = ClientManager.Instance;
        double now = CrewChat.Now;
        if (!CoOpSession.IsActive || !client.IsConnected || client.IsHost
            || now - lastCheckTime < CheckInterval || now - lastSendTime < MinSnapshotInterval)
        {
            return;
        }

        lastCheckTime = now;
        int signature = Signature(state);
        if (signature == lastSignature)
        {
            return;
        }

        lastSignature = signature;
        lastSendTime = now;
        SendSnapshot(client, state);
    }

    public static void ReceiveBackup(byte sender, ReadOnlySpan<byte> payload)
    {
        if (sender >= backups.Length)
        {
            return;
        }

        try
        {
            backups[sender] = NetCodec.Decode<List<Card>>(payload);
        }
        catch (Exception e)
        {
            ModEntry.Instance.Logger.LogWarning(e, "Could not read the deck backup of player {index}", sender + 1);
        }
    }

    public static void OnCrewLeft(State state, byte player)
    {
        if (!CoOpSession.IsActive || player == NetConstants.HostIndex)
        {
            return;
        }

        CoOpSession.TransferToHost(player);
        CrewHands.Forget(player);

        int handedOver = 0;
        if (ClientManager.Instance.IsHost && backups[player] is { } cards)
        {
            var takenIds = PermanentCards(state).Select(card => card.uuid).ToHashSet();
            foreach (var card in cards)
            {
                while (!takenIds.Add(card.uuid))
                {
                    card.uuid = Random.Shared.Next();
                }
                ClearCombatOverrides(card);
                card.targetPos = card.pos = Combat.deckPos + new Vec(2.0, 0.0);
                state.deck.Insert(Random.Shared.Next(state.deck.Count + 1), card);
                handedOver++;
            }
            backups[player] = null;
        }
        else if (ClientManager.Instance.IsHost)
        {
            ModEntry.Instance.Logger.LogWarning("Player {index} left without a deck backup", player + 1);
        }

        ModEntry.Instance.Logger.LogInformation("Player {index} left the run, {count} cards handed to the host", player + 1, handedOver);
        CrewChat.Notice(player, ModEntry.Instance.Localizations.Localize(
            ["chat", "crewLeft"],
            new { Name = CrewStats.NameOf(player), Host = CrewRoster.NameOf(NetConstants.HostIndex) }
        ));
    }

    public static void ExplodeShip(G g, string reasonKey)
    {
        CrewChat.Notice(NetConstants.HostIndex, ModEntry.Instance.Localizations.Localize(["chat", reasonKey]));
        CoOpSession.End();

        var state = g.state;
        if (state.route.CanBeDeadHere() || state.ship.hull <= 0)
        {
            return;
        }

        if (g.metaRoute is MainMenu)
        {
            g.metaRoute = null;
        }

        state.ship.hull = 0;
        state.routeOverride = null;
        if (state.route is Combat combat)
        {
            combat.routeOverride = null;
        }
    }

    [HarmonyPatch(typeof(MainMenu), nameof(MainMenu.CommitAbandon))]
    [HarmonyPrefix]
    public static void CommitAbandon_Prefix(G g)
    {
        var client = ClientManager.Instance;
        if (!CoOpSession.IsActive || !client.IsConnected || g.state.route.CanBeDeadHere())
        {
            return;
        }

        if (!client.IsHost)
        {
            SendSnapshot(client, g.state);
        }

        client.Send(client.Begin(PacketType.Abandon));
        CoOpSession.End();
    }

    private static void SendSnapshot(ClientManager client, State state)
    {
        var writer = client.Begin(PacketType.DeckSnapshot);
        writer.Put(NetCodec.Encode(PermanentCards(state)));
        client.Send(writer);
    }

    private static List<Card> PermanentCards(State state)
    {
        var cards = new List<Card>(state.deck);
        if (state.route is Combat combat)
        {
            cards.AddRange(combat.hand);
            cards.AddRange(combat.discard);
            cards.AddRange(combat.exhausted);
        }
        cards.RemoveAll(card => card.GetDataWithOverrides(state).temporary);
        return cards;
    }

    private static void ClearCombatOverrides(Card card)
    {
        card.flipped = false;
        card.discount = 0;
        if (!card.retainOverrideIsPermanent)
        {
            card.retainOverride = null;
        }
        if (!card.exhaustOverrideIsPermanent)
        {
            card.exhaustOverride = null;
        }
        if (!card.recycleOverrideIsPermanent)
        {
            card.recycleOverride = null;
        }
        if (!card.unplayableOverrideIsPermanent)
        {
            card.unplayableOverride = null;
        }
        if (!card.buoyantOverrideIsPermanent)
        {
            card.buoyantOverride = null;
        }
    }

    private static int Signature(State state)
    {
        int count = 0;
        uint mix = 0;
        AddPile(state, state.deck, ref count, ref mix);
        if (state.route is Combat combat)
        {
            AddPile(state, combat.hand, ref count, ref mix);
            AddPile(state, combat.discard, ref count, ref mix);
            AddPile(state, combat.exhausted, ref count, ref mix);
        }

        var hash = StableHash.Create();
        hash.Add(count);
        hash.Add(unchecked((int)mix));
        return unchecked((int)hash.Value) | 1;
    }

    private static void AddPile(State state, List<Card> pile, ref int count, ref uint mix)
    {
        foreach (var card in pile)
        {
            if (card.GetDataWithOverrides(state).temporary)
            {
                continue;
            }

            count++;
            mix += unchecked(((uint)card.uuid * 2654435761u) ^ ((uint)card.upgrade + 1) * 40503u);
        }
    }
}
