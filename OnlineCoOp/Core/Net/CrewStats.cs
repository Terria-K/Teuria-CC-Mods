using System.Runtime.CompilerServices;

namespace Teuria.OnlineCoOp;

public readonly record struct Attribution(byte Player, string? Source, int SourceDeck, bool FromMidrow = false);

public sealed class SourceStat(string name, Deck deck)
{
    public string Name { get; } = name;
    public Deck Deck { get; } = deck;
    public int Damage { get; set; }
}

public enum StatKind
{
    Damage,
    Shield,
    Healing,
    Energy,
    Buffs,
    Debuffs
}

public sealed class PlayerStats
{
    public string Name { get; set; } = "";
    public List<Deck> Crew { get; } = [];
    public int[] Totals { get; } = new int[Enum.GetValues<StatKind>().Length];
    public int CardsPlayed { get; set; }
    public int FinalBlows { get; set; }
    public int BiggestHit { get; set; }
    public int MidrowLaunched { get; set; }
    public int MidrowCleared { get; set; }
    public int MidrowDamage { get; set; }
    public Dictionary<string, SourceStat> Sources { get; } = [];

    public int this[StatKind kind] => Totals[(int)kind];

    public void Add(StatKind kind, int amount)
    {
        if (amount > 0)
        {
            Totals[(int)kind] += amount;
        }
    }
}

public static class CrewStats
{
    private static ConditionalWeakTable<CardAction, object> actionOwners = new();
    private static ConditionalWeakTable<StuffBase, object> stuffOwners = new();

    public static PlayerStats[] Players { get; private set; } = [];
    public static int[] Participants { get; private set; } = [];
    public static bool HasRun => Participants.Length > 0;
    public static uint Seed { get; private set; }
    public static bool SummaryShown { get; set; }
    public static Attribution? CurrentActor { get; set; }

    public static void Begin(uint seed, IReadOnlyList<(Deck Deck, byte Owner)> crew)
    {
        actionOwners = new();
        stuffOwners = new();
        CurrentActor = null;
        Seed = seed;
        SummaryShown = false;

        Players = new PlayerStats[NetConstants.MaxPlayers];
        for (int i = 0; i < Players.Length; i++)
        {
            Players[i] = new PlayerStats { Name = CrewRoster.NameOf(i) };
        }

        var participants = new SortedSet<int>();
        for (int i = 0; i < NetConstants.MaxPlayers; i++)
        {
            if (CrewRoster.IsPresent(i))
            {
                participants.Add(i);
            }
        }

        foreach (var (deck, owner) in crew.OrderBy(member => member.Deck))
        {
            if (owner < Players.Length)
            {
                Players[owner].Crew.Add(deck);
                participants.Add(owner);
            }
        }

        Participants = [.. participants];
    }

    public static void RefreshNames()
    {
        for (int i = 0; i < Players.Length; i++)
        {
            if (CrewRoster.IsPresent(i))
            {
                Players[i].Name = CrewRoster.NameOf(i);
            }
        }
    }

    public static string NameOf(int player)
    {
        return player >= 0 && player < Players.Length ? Players[player].Name : CrewRoster.NameOf(player);
    }

    public static bool ShouldShowFor(RunSummary summary) => HasRun && !SummaryShown && summary.seed == Seed;

    public static void OnBatch(byte sender, List<QueuedActions> batch)
    {
        if (sender >= Players.Length)
        {
            return;
        }

        bool playedCard = false;
        foreach (var queued in batch)
        {
            playedCard |= queued.Source is not null;
            object owner = new Attribution(sender, queued.Source, queued.SourceDeck);
            foreach (var action in queued.Actions)
            {
                actionOwners.AddOrUpdate(action, owner);
            }
        }

        if (playedCard)
        {
            Players[sender].CardsPlayed++;
        }
    }

    public static void Inherit(CardAction? action)
    {
        if (action is not null && CurrentActor is { } actor && !actionOwners.TryGetValue(action, out _))
        {
            actionOwners.AddOrUpdate(action, actor);
        }
    }

    public static void Inherit(IEnumerable<CardAction>? actions)
    {
        if (actions is null || CurrentActor is null)
        {
            return;
        }

        foreach (var action in actions)
        {
            Inherit(action);
        }
    }

    public static Attribution? OwnerOf(CardAction action, Combat combat)
    {
        if (actionOwners.TryGetValue(action, out var owner))
        {
            return (Attribution)owner;
        }

        int? droneX = action switch
        {
            AAttack { fromDroneX: { } x } => x,
            AMissileHit hit => hit.worldX,
            _ => null
        };

        if (droneX is { } key && combat.stuff.TryGetValue(key, out var stuff) && stuffOwners.TryGetValue(stuff, out var stuffOwner))
        {
            return (Attribution)stuffOwner with { FromMidrow = true };
        }

        return null;
    }

    public static void OwnSpawn(Combat combat, StuffBase? thing, Attribution actor)
    {
        if (thing is null || !combat.stuff.ContainsValue(thing))
        {
            return;
        }

        stuffOwners.AddOrUpdate(thing, actor with { FromMidrow = false });
        if (actor.Player < Players.Length)
        {
            Players[actor.Player].MidrowLaunched++;
        }
    }

    public static void Record(Attribution actor, in ActionEffect effect)
    {
        if (actor.Player >= Players.Length)
        {
            return;
        }

        var player = Players[actor.Player];
        player.Add(StatKind.Damage, effect.Damage);
        player.Add(StatKind.Shield, effect.Shield);
        player.Add(StatKind.Healing, effect.Healing);
        player.Add(StatKind.Energy, effect.Energy);
        player.Add(StatKind.Buffs, effect.Buffs);
        player.Add(StatKind.Debuffs, effect.Debuffs);

        if (effect.FinalBlow)
        {
            player.FinalBlows++;
        }

        player.MidrowCleared += effect.MidrowCleared;
        if (actor.FromMidrow && effect.Damage > 0)
        {
            player.MidrowDamage += effect.Damage;
        }

        if (effect.Damage <= 0)
        {
            return;
        }

        player.BiggestHit = Math.Max(player.BiggestHit, effect.Damage);
        string key = actor.Source ?? "";
        if (!player.Sources.TryGetValue(key, out var source))
        {
            source = new SourceStat(key, (Deck)actor.SourceDeck);
            player.Sources[key] = source;
        }
        source.Damage += effect.Damage;
    }

    public static int Total(StatKind kind)
    {
        int total = 0;
        foreach (var player in Players)
        {
            total += player[kind];
        }
        return total;
    }
}

public struct ActionEffect
{
    public int Damage;
    public int Shield;
    public int Healing;
    public int Energy;
    public int Buffs;
    public int Debuffs;
    public int MidrowCleared;
    public bool FinalBlow;
}

public sealed class EffectSnapshot
{
    private readonly Dictionary<Status, int> playerStatuses = [];
    private readonly Dictionary<Status, int> enemyStatuses = [];
    private readonly List<StuffBase> hostileMidrow = [];
    private int enemyHull;
    private int enemyHp;
    private int playerHull;
    private int playerShield;
    private int energy;

    public Attribution Actor { get; private set; }
    public Attribution? PreviousActor { get; private set; }

    public void Capture(Attribution actor, Attribution? previous, State state, Combat combat)
    {
        Actor = actor;
        PreviousActor = previous;
        var player = state.ship;
        var enemy = combat.otherShip;
        enemyHull = enemy.hull;
        enemyHp = EffectiveHp(enemy);
        playerHull = player.hull;
        playerShield = Shield(player);
        energy = combat.energy;
        Copy(player.statusEffects, playerStatuses);
        Copy(enemy.statusEffects, enemyStatuses);

        hostileMidrow.Clear();
        foreach (var thing in combat.stuff.Values)
        {
            if (!thing.fromPlayer)
            {
                hostileMidrow.Add(thing);
            }
        }
    }

    public ActionEffect Measure(State state, Combat combat)
    {
        var player = state.ship;
        var enemy = combat.otherShip;
        return new ActionEffect
        {
            Damage = enemyHp - EffectiveHp(enemy),
            FinalBlow = enemyHull > 0 && enemy.hull <= 0,
            Healing = player.hull - playerHull,
            Shield = Shield(player) - playerShield,
            Energy = combat.energy - energy,
            Buffs = GainedStacks(player.statusEffects, playerStatuses, good: true),
            Debuffs = GainedStacks(enemy.statusEffects, enemyStatuses, good: false),
            MidrowCleared = ClearedMidrow(combat)
        };
    }

    private int ClearedMidrow(Combat combat)
    {
        int cleared = 0;
        foreach (var thing in hostileMidrow)
        {
            if (!combat.stuff.ContainsValue(thing))
            {
                cleared++;
            }
        }
        hostileMidrow.Clear();
        return cleared;
    }

    private static int Shield(Ship ship) => ship.Get(Status.shield) + ship.Get(Status.tempShield);

    private static int EffectiveHp(Ship ship) => ship.hull + Shield(ship);

    private static void Copy(Dictionary<Status, int> from, Dictionary<Status, int> to)
    {
        to.Clear();
        foreach (var (status, amount) in from)
        {
            to[status] = amount;
        }
    }

    private static int GainedStacks(Dictionary<Status, int> now, Dictionary<Status, int> before, bool good)
    {
        int gained = 0;
        foreach (var (status, amount) in now)
        {
            if (status is Status.shield or Status.tempShield || !DB.statuses.TryGetValue(status, out var def) || def.isGood != good)
            {
                continue;
            }

            int delta = amount - before.GetValueOrDefault(status);
            if (delta > 0)
            {
                gained += delta;
            }
        }
        return gained;
    }
}
