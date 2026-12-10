using Microsoft.Extensions.Logging;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public readonly record struct CardSuggestion(byte From, int Uuid, double Time);

public static class CrewHands
{
    private const double MinSendInterval = 0.2;
    public const double SuggestionLifetime = 12.0;

    private static readonly List<Card>?[] hands = new List<Card>?[NetConstants.MaxPlayers];
    private static readonly int[] handCombat = new int[NetConstants.MaxPlayers];
    private static int lastSignature;
    private static double lastSendTime = double.NegativeInfinity;

    public static CardSuggestion? Suggestion { get; private set; }

    public static void Clear()
    {
        Array.Clear(hands);
        Array.Clear(handCombat);
        lastSignature = 0;
        Suggestion = null;
    }

    public static void Forget(int player)
    {
        if (player < hands.Length)
        {
            hands[player] = null;
        }

        if (Suggestion is { } suggestion && suggestion.From == player)
        {
            Suggestion = null;
        }
    }

    public static IReadOnlyList<Card>? HandOf(int player)
    {
        return handCombat[player] == CoOpSession.CombatIndex ? hands[player] : null;
    }

    public static void Update(State state)
    {
        if (!CoOpSession.IsActive || !ClientManager.Instance.IsConnected || state.route is not Combat combat || CoOpSession.IsWaitingToBoard)
        {
            return;
        }

        if (Suggestion is { } suggestion && CrewChat.Now - suggestion.Time > SuggestionLifetime)
        {
            Suggestion = null;
        }

        int signature = Signature(combat.hand);
        if (signature == lastSignature || CrewChat.Now - lastSendTime < MinSendInterval)
        {
            return;
        }

        lastSignature = signature;
        lastSendTime = CrewChat.Now;

        var writer = ClientManager.Instance.Begin(PacketType.HandSnapshot);
        writer.Put(CoOpSession.CombatIndex);
        writer.Put(NetCodec.Encode(combat.hand));
        ClientManager.Instance.Send(writer);
    }

    public static void ReceiveSnapshot(byte sender, int combatIndex, ReadOnlySpan<byte> payload)
    {
        if (sender >= hands.Length)
        {
            return;
        }

        try
        {
            hands[sender] = NetCodec.Decode<List<Card>>(payload);
            handCombat[sender] = combatIndex;
        }
        catch (Exception e)
        {
            ModEntry.Instance.Logger.LogWarning(e, "Could not read the hand of player {index}", sender + 1);
        }
    }

    public static void Suggest(byte target, Card card)
    {
        var writer = ClientManager.Instance.Begin(PacketType.CardSuggestion);
        writer.Put(target);
        writer.Put(card.uuid);
        writer.Put(card.GetFullDisplayName());
        ClientManager.Instance.Send(writer);
    }

    public static void ReceiveSuggestion(byte sender, byte target, int uuid, string cardName)
    {
        CrewChat.Notice(sender, ModEntry.Instance.Localizations.Localize(
            ["chat", "suggestion"],
            new { From = CrewRoster.NameOf(sender), To = CrewRoster.NameOf(target), Card = cardName }
        ));

        if (target == ClientManager.Instance.PlayerIndex)
        {
            Suggestion = new CardSuggestion(sender, uuid, CrewChat.Now);
        }
    }

    private static int Signature(List<Card> hand)
    {
        var hash = new HashCode();
        hash.Add(CoOpSession.CombatIndex);
        hash.Add(hand.Count);
        foreach (var card in hand)
        {
            hash.Add(card.uuid);
            hash.Add(card.upgrade);
            hash.Add(card.flipped);
            hash.Add(card.discount);
            hash.Add(card.temporaryOverride);
            hash.Add(card.exhaustOverride);
            hash.Add(card.retainOverride);
            hash.Add(card.recycleOverride);
            hash.Add(card.unplayableOverride);
        }
        return hash.ToHashCode() | 1;
    }
}
