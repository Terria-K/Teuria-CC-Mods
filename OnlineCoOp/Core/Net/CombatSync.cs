using Microsoft.Extensions.Logging;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public sealed record CombatSnapshot(Ship Player, Ship Enemy, Dictionary<int, StuffBase> Stuff, uint RngActions, uint RngAi, int Turn);

public static class CombatSync
{
    public static bool ChecksumRequested { get; set; }

    public static bool IsSettled(Combat combat) => combat.currentCardAction is null && combat.cardActions.Count == 0;

    public static void Update(State state)
    {
        if (!ChecksumRequested || !ClientManager.Instance.IsConnected)
        {
            return;
        }

        uint checksum = 0;
        if (state.route is Combat combat)
        {
            if (!IsSettled(combat))
            {
                return;
            }
            checksum = Checksum(state, combat);
        }

        ChecksumRequested = false;
        var writer = ClientManager.Instance.Begin(PacketType.Checksum);
        writer.Put(checksum);
        ClientManager.Instance.Send(writer);
    }

    public static uint Checksum(State state, Combat combat)
    {
        var hash = StableHash.Create();
        hash.Add(combat.turn);
        hash.Add(state.rngActions.seed);
        hash.Add(state.rngAi.seed);
        AddShip(ref hash, state.ship);
        AddShip(ref hash, combat.otherShip);

        foreach (var key in combat.stuff.Keys.Order())
        {
            var stuff = combat.stuff[key];
            hash.Add(key);
            hash.Add(stuff.GetType().FullName);
            hash.Add(stuff.x);
            hash.Add(stuff.targetPlayer);
            hash.Add(stuff.bubbleShield);
        }

        return hash.Value;
    }

    private static void AddShip(ref StableHash hash, Ship ship)
    {
        hash.Add(ship.x);
        hash.Add(ship.hull);
        hash.Add(ship.hullMax);
        hash.Add(ship.shieldMaxBase);

        foreach (var status in ship.statusEffects.Keys.Order())
        {
            int amount = ship.statusEffects[status];
            if (amount != 0)
            {
                hash.Add((int)status);
                hash.Add(amount);
            }
        }

        hash.Add(ship.parts.Count);
        foreach (var part in ship.parts)
        {
            hash.Add((int)part.type);
            hash.Add(part.key);
            hash.Add((int)part.damageModifier);
            hash.Add((int)part.stunModifier);
            hash.Add(part.active);
            hash.Add(part.invincible);
            hash.Add(part.brittleIsHidden);
        }
    }

    public static void SendSnapshot(State state)
    {
        if (state.route is not Combat combat)
        {
            ClientManager.Instance.Send(ClientManager.Instance.Begin(PacketType.ResyncState));
            return;
        }

        var snapshot = new CombatSnapshot(state.ship, combat.otherShip, combat.stuff, state.rngActions.seed, state.rngAi.seed, combat.turn);
        var writer = ClientManager.Instance.Begin(PacketType.ResyncState);
        writer.Put(NetCodec.Encode(snapshot, JSONSettings.serializer));
        ClientManager.Instance.Send(writer);
    }

    public static void Apply(State state, ReadOnlySpan<byte> payload)
    {
        if (payload.Length == 0 || state.route is not Combat combat)
        {
            return;
        }

        CombatSnapshot? snapshot;
        try
        {
            snapshot = NetCodec.Decode<CombatSnapshot>(payload, JSONSettings.serializer);
        }
        catch (Exception e)
        {
            ModEntry.Instance.Logger.LogError(e, "Could not read the host's combat snapshot");
            return;
        }

        if (snapshot is null)
        {
            return;
        }

        CopyShip(state.ship, snapshot.Player);
        CopyShip(combat.otherShip, snapshot.Enemy);
        combat.otherShip.ai = snapshot.Enemy.ai;
        combat.stuff = snapshot.Stuff;
        state.rngActions.seed = snapshot.RngActions;
        state.rngAi.seed = snapshot.RngAi;
        combat.turn = snapshot.Turn;

        uint after = Checksum(state, combat);
        ModEntry.Instance.Logger.LogInformation("Applied host snapshot, checksum now {checksum:X8}", after);
    }

    private static void CopyShip(Ship target, Ship source)
    {
        target.x = source.x;
        target.hull = source.hull;
        target.hullMax = source.hullMax;
        target.shieldMaxBase = source.shieldMaxBase;
        target.evadeMax = source.evadeMax;
        target.immovable = source.immovable;
        target.heatTrigger = source.heatTrigger;
        target.heatMin = source.heatMin;
        target.overheatDamage = source.overheatDamage;
        target.statusEffects = source.statusEffects;
        target.parts = source.parts;
    }

    public static void Report(int mismatched)
    {
        if (mismatched == 0)
        {
            return;
        }

        byte local = ClientManager.Instance.PlayerIndex;
        for (int i = 0; i < NetConstants.MaxPlayers; i++)
        {
            if ((mismatched & (1 << i)) == 0)
            {
                continue;
            }

            var key = i == local ? "resyncedSelf" : "resyncedOther";
            CrewChat.Notice(NetConstants.HostIndex, ModEntry.Instance.Localizations.Localize(["chat", key], new { Name = CrewRoster.NameOf(i) }));
        }
    }
}
