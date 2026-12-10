using LiteNetLib.Utils;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public static class CrewAssignment
{
    private static readonly Dictionary<Deck, byte> owners = [];
    private static readonly List<int> present = [];
    private static readonly List<Deck> pending = [];
    private static int sentSignature;

    public static string Ship { get; private set; } = "";
    public static int Difficulty { get; private set; }
    public static bool IsKnown { get; private set; }

    public static List<int> PresentPlayers
    {
        get
        {
            present.Clear();
            for (int i = 0; i < NetConstants.MaxPlayers; i++)
            {
                if (CrewRoster.IsPresent(i))
                {
                    present.Add(i);
                }
            }
            return present;
        }
    }

    public static void Clear()
    {
        owners.Clear();
        Ship = "";
        Difficulty = 0;
        IsKnown = false;
        sentSignature = 0;
    }

    public static List<Deck> DecksOf(int player)
    {
        var decks = new List<Deck>();
        foreach (var (deck, owner) in owners)
        {
            if (owner == player)
            {
                decks.Add(deck);
            }
        }
        decks.Sort();
        return decks;
    }

    public static Color ColorOf(int player)
    {
        Deck? first = null;
        foreach (var (deck, owner) in owners)
        {
            if (owner == player && (first is null || deck < first))
            {
                first = deck;
            }
        }
        return first is { } lead && DB.decks.TryGetValue(lead, out var def) ? def.color : CrewRoster.ColorOf(player);
    }

    public static bool EveryoneHasCrew()
    {
        foreach (int player in PresentPlayers)
        {
            if (!owners.ContainsValue((byte)player))
            {
                return false;
            }
        }
        return true;
    }

    public static void UpdateAsHost(State state)
    {
        var client = ClientManager.Instance;
        if (!client.IsHost || state.route is not NewRunOptions)
        {
            return;
        }

        var runConfig = state.runConfig;
        Ship = runConfig.selectedShip ?? "";
        Difficulty = runConfig.hardmode ? runConfig.difficulty : 0;
        IsKnown = true;
        Reconcile(runConfig.selectedChars);

        int signature = Signature();
        if (signature == sentSignature)
        {
            return;
        }

        sentSignature = signature;
        var writer = client.Begin(PacketType.LobbyConfig);
        Write(writer);
        client.Send(writer);
    }

    public static void Cycle(Deck deck)
    {
        var players = PresentPlayers;
        if (players.Count == 0 || !owners.TryGetValue(deck, out byte owner))
        {
            return;
        }

        int next = (players.IndexOf(owner) + 1) % players.Count;
        owners[deck] = (byte)players[next];
    }

    public static void Write(NetDataWriter writer)
    {
        writer.Put(Ship);
        writer.Put(Difficulty);
        writer.Put((byte)owners.Count);
        foreach (var (deck, owner) in owners.OrderBy(pair => pair.Key))
        {
            writer.Put((int)deck);
            writer.Put(owner);
        }
    }

    public static void Read(NetDataReader reader)
    {
        Ship = reader.GetString();
        Difficulty = reader.GetInt();
        owners.Clear();
        for (int i = reader.GetByte(); i > 0; i--)
        {
            var deck = (Deck)reader.GetInt();
            owners[deck] = reader.GetByte();
        }
        IsKnown = true;
    }

    private static void Reconcile(HashSet<Deck> selected)
    {
        List<int> players = PresentPlayers;
        if (players.Count == 0)
        {
            return;
        }

        pending.Clear();
        foreach (var (deck, owner) in owners)
        {
            if (!selected.Contains(deck) || !players.Contains(owner))
            {
                pending.Add(deck);
            }
        }
        foreach (var deck in pending)
        {
            owners.Remove(deck);
        }

        pending.Clear();
        foreach (var deck in selected)
        {
            if (deck != Deck.colorless && !owners.ContainsKey(deck))
            {
                pending.Add(deck);
            }
        }
        pending.Sort();

        foreach (var deck in pending)
        {
            owners[deck] = (byte)LeastCrewed(players);
        }
    }

    private static int LeastCrewed(List<int> players)
    {
        int best = players[0];
        int bestCount = int.MaxValue;
        foreach (int player in players)
        {
            int count = 0;
            foreach (byte owner in owners.Values)
            {
                if (owner == player)
                {
                    count++;
                }
            }

            if (count < bestCount)
            {
                best = player;
                bestCount = count;
            }
        }
        return best;
    }

    private static int Signature()
    {
        var hash = StableHash.Create();
        hash.Add(Ship);
        hash.Add(Difficulty);
        hash.Add(ClientManager.Instance.LobbyPlayerCount);
        foreach (var (deck, owner) in owners.OrderBy(pair => pair.Key))
        {
            hash.Add((int)deck);
            hash.Add(owner);
        }
        return unchecked((int)hash.Value) | 1;
    }
}
