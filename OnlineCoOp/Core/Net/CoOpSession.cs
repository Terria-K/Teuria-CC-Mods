namespace Teuria.OnlineCoOp;

public static class CoOpSession
{
    public static bool IsActive { get; private set; }
    public static byte LocalIndex { get; private set; }
    public static int PlayerCount { get; set; } = 1;
    public static int EndTurnVotes { get; set; }
    public static HashSet<Deck> RunDecks { get; } = [];
    public static HashSet<Deck> LocalDecks { get; } = [];
    public static Dictionary<Deck, byte> Owners { get; } = [];

    public static AAfterPlayerTurn? PendingEndTurn { get; set; }
    public static bool EndTurnReleased { get; set; }
    public static bool EndTurnVoteSent { get; set; }

    public static bool IsWaitingForCrew => PendingEndTurn is not null;

    public static Vec?[] MapVotes { get; } = new Vec?[NetConstants.MaxPlayers];
    public static Vec? PendingTravel { get; set; }

    public static List<ChoicePick> PendingPicks { get; } = [];
    public static ChoiceTally? ChoiceVotes { get; set; }

    public static int CombatIndex { get; private set; }
    public static int CombatGoIndex { get; set; }

    public static bool IsWaitingToBoard => IsActive && CombatGoIndex < CombatIndex;

    public static NodeDialogue? PendingNodeDialogue { get; set; }

    public static double EnemyScaling => 1.0 + NetConstants.EnemyScalingPerExtraPlayer * (PlayerCount - 1);

    public static void Begin(byte localIndex, int playerCount, uint seed, IReadOnlyList<(Deck Deck, byte Owner)> crew)
    {
        CoOpRng.Reset(seed, localIndex);
        ActionCapture.ResetOutstanding();
        CombatSync.ChecksumRequested = false;
        DialogueScriptSync.Reset();
        DialogueAdvanceSync.Reset();
        ChoiceVotes = null;
        EndTurnVoteSent = false;
        PendingNodeDialogue = null;
        PendingPicks.Clear();
        CombatIndex = 0;
        CombatGoIndex = 0;
        IsActive = true;
        LocalIndex = localIndex;
        PlayerCount = Math.Max(1, playerCount);
        EndTurnVotes = 0;
        PendingEndTurn = null;
        EndTurnReleased = false;
        PendingTravel = null;
        Array.Clear(MapVotes);

        RunDecks.Clear();
        LocalDecks.Clear();
        Owners.Clear();
        CrewHandover.Reset();
        CrewStats.Begin(seed, crew);

        foreach (var (deck, owner) in crew)
        {
            RunDecks.Add(deck);
            Owners[deck] = owner;
            if (owner == localIndex)
            {
                LocalDecks.Add(deck);
            }
        }
    }

    public static void End()
    {
        IsActive = false;
        HostProgress.End();
        EndTurnVotes = 0;
        PendingTravel = null;
        Array.Clear(MapVotes);
        PendingNodeDialogue = null;
        PendingPicks.Clear();
        ChoiceVotes = null;
        CrewHands.Clear();
        CombatSync.ChecksumRequested = false;
        EndTurnReleased = PendingEndTurn is not null;
    }

    public static int BeginCombat()
    {
        PendingPicks.Clear();
        ChoiceVotes = null;
        CrewHands.Clear();
        ActionCapture.ResetOutstanding();
        return ++CombatIndex;
    }

    public static void ResolveEndTurn()
    {
        EndTurnVotes = 0;
        EndTurnVoteSent = false;
        EndTurnReleased = true;
    }

    public static void TransferToHost(byte player)
    {
        foreach (var (deck, owner) in Owners.ToList())
        {
            if (owner != player)
            {
                continue;
            }

            Owners[deck] = NetConstants.HostIndex;
            if (LocalIndex == NetConstants.HostIndex)
            {
                LocalDecks.Add(deck);
            }
        }
    }

    public static Color ColorOf(int player)
    {
        if (!IsActive)
        {
            return CrewAssignment.ColorOf(player);
        }

        Deck? first = null;
        foreach (var (deck, owner) in Owners)
        {
            if (owner == player && (first is null || deck < first))
            {
                first = deck;
            }
        }
        return first is { } lead && DB.decks.TryGetValue(lead, out var def) ? def.color : CrewRoster.ColorOf(player);
    }

    public static bool IsForeignCard(Card card) => IsForeignDeck(card.GetMeta().deck);

    public static bool IsForeignDeck(Deck deck)
    {
        return deck != Deck.colorless && RunDecks.Contains(deck) && !LocalDecks.Contains(deck);
    }
}
