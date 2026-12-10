using System.Text;
using daisyowl.text;
using FSPRO;
using Microsoft.Xna.Framework.Input;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public sealed class CrewOverlay : OnMouseDown
{
    public static readonly CrewOverlay Instance = new();

    private static readonly UK PeekTabUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK PeekBackdropUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK PeekCardUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();

    private const double ChatX = 4;
    private const double ChatWidth = 170;
    private const double ChatInputY = 178;
    private const double ChatInputHeight = 11;
    private const double ChatFadeAfter = 8.0;
    private const int ClosedLineCount = 6;
    private const int OpenLineCount = 12;

    private const double TabX = 408;
    private const double TabY = 150;
    private const double TabWidth = 68;
    private const double TabHeight = 13;

    private const double CardWidth = 59;
    private const double PeekRowY = 90;
    private const double PeekMaxRowWidth = 440;

    private readonly StringBuilder draft = new();
    private readonly StringBuilder line = new();
    private bool chatOpen;
    private int peeking = -1;

    private static bool IsInCrewCombat(G g) => CoOpSession.IsActive && g.state.route is Combat;

    public static Color ColorOf(int player) => CoOpSession.ColorOf(player);

    public void AfterKeyboard()
    {
        var keysDown = Input.keysDown;
        if (!ClientManager.Instance.IsConnected)
        {
            CloseChat();
            peeking = -1;
            return;
        }

        var g = MG.inst.g;
        if (CoOpLobby.IsOpen(g))
        {
            CloseChat();
            return;
        }

        if (chatOpen)
        {
            UpdateChat(keysDown);
            keysDown.Clear();
            return;
        }

        if (peeking >= 0 && (keysDown.Remove(Keys.Escape) || !IsInCrewCombat(g)))
        {
            peeking = -1;
        }

        if (!TextInput.IsIdle)
        {
            return;
        }

        if (keysDown.Remove(Keys.Enter))
        {
            chatOpen = true;
            draft.Clear();
            TextInput.SetCapturing(this, true);
        }
        else if (IsInCrewCombat(g) && keysDown.Remove(Keys.Tab))
        {
            CyclePeek();
        }
    }

    private void UpdateChat(HashSet<Keys> keysDown)
    {
        if (!TextInput.IsOwnedBy(this) || keysDown.Contains(Keys.Escape))
        {
            CloseChat();
            return;
        }

        if (Input.ctrl && keysDown.Contains(Keys.V) && Clipboard.Get() is { } pasted)
        {
            foreach (char c in pasted)
            {
                if (draft.Length < CrewChat.MaxMessageLength && CrewChat.IsAllowedChar(c))
                {
                    draft.Append(c);
                }
            }
        }

        if (TextInput.Apply(this, draft, CrewChat.MaxMessageLength, CrewChat.IsAllowedChar))
        {
            CrewChat.Send(draft.ToString());
            CloseChat();
        }
    }

    private void CloseChat()
    {
        chatOpen = false;
        draft.Clear();
        TextInput.SetCapturing(this, false);
    }

    private void CyclePeek()
    {
        int start = peeking + 1;
        peeking = -1;
        for (int i = start; i < NetConstants.MaxPlayers; i++)
        {
            if (i != ClientManager.Instance.PlayerIndex && CrewHands.HandOf(i) is not null)
            {
                peeking = i;
                break;
            }
        }
        Audio.Play(Event.Click);
    }

    public void Render(G g)
    {
        if (!ClientManager.Instance.IsConnected)
        {
            return;
        }

        if (CoOpSession.IsActive && g.state.route is not (CrewSummaryRoute or RunSummaryRoute) && !CoOpLobby.IsOpen(g))
        {
            PingIndicator.Render();
        }
        if (IsInCrewCombat(g))
        {
            RenderSuggestionMarker(g);
            RenderPeekTabs(g);
            if (peeking >= 0)
            {
                RenderPeek(g);
            }
        }

        if (!CoOpLobby.IsOpen(g))
        {
            RenderChat(g);
        }
    }

    private static void RenderSuggestionMarker(G g)
    {
        if (CrewHands.Suggestion is not { } suggestion || g.state.route is not Combat combat)
        {
            return;
        }

        var card = combat.hand.Find(c => c.uuid == suggestion.Uuid);
        if (card is null)
        {
            return;
        }

        var text = ModEntry.Instance.Localizations.Localize(["chat", "suggestedBy"], new { From = CrewRoster.NameOf(suggestion.From) });
        double bob = Math.Round(Math.Sin(g.time * 6) * 1.5);
        Draw.Text(text, card.pos.x + CardWidth / 2, card.pos.y - 10 + bob, DB.pinch, ColorOf(suggestion.From), align: TAlign.Center, outline: Colors.black);
    }

    private void RenderPeekTabs(G g)
    {
        double y = TabY;
        for (int i = 0; i < NetConstants.MaxPlayers; i++)
        {
            if (i == ClientManager.Instance.PlayerIndex || CrewHands.HandOf(i) is not { } hand)
            {
                continue;
            }

            var box = g.Push(new UIKey(PeekTabUK, i), new Rect(TabX, y, TabWidth, TabHeight), onMouseDown: this);
            var rect = box.rect;
            bool active = peeking == i || box.IsHover();
            Draw.Rect(rect.x, rect.y, rect.w, rect.h, Colors.black.fadeAlpha(active ? 0.9 : 0.75));
            Draw.Rect(rect.x, rect.y, 2, rect.h, ColorOf(i));
            Icons.Draw(Icons.SearchCard, rect.x + 4, rect.y + 1);
            Draw.Text(Fit(CrewRoster.NameOf(i), 36), rect.x + 15, rect.y + 3, DB.pinch, active ? Colors.textBold : ColorOf(i));
            Draw.Text(hand.Count.ToString(), rect.x + rect.w - 3, rect.y + 3, DB.pinch, Colors.textFaint, align: TAlign.Right);
            g.Pop();
            y += TabHeight + 2;
        }
    }

    private void RenderPeek(G g)
    {
        if (CrewHands.HandOf(peeking) is not { } hand)
        {
            peeking = -1;
            return;
        }

        g.Push(PeekBackdropUK, new Rect(0, 0, G.screenSize.x, G.screenSize.y), onMouseDown: this);
        Draw.Fill(Colors.black.fadeAlpha(0.7));

        double cx = G.screenSize.x / 2;
        var title = ModEntry.Instance.Localizations.Localize(["chat", "peekTitle"], new { Name = CrewRoster.NameOf(peeking) });
        Draw.Text(title, cx, PeekRowY - 26, DB.pinch, ColorOf(peeking), align: TAlign.Center, outline: Colors.black);
        Draw.Text(ModEntry.Instance.Localizations.Localize(["chat", "peekHint"]), cx, PeekRowY - 16, DB.pinch, Colors.textFaint, align: TAlign.Center, outline: Colors.black);

        if (hand.Count > 0)
        {
            double spacing = hand.Count > 1 ? Math.Min(CardWidth + 3, (PeekMaxRowWidth - CardWidth) / (hand.Count - 1)) : 0;
            double x = Math.Round(cx - (spacing * (hand.Count - 1) + CardWidth) / 2);
            for (int i = 0; i < hand.Count; i++)
            {
                hand[i].Render(
                    g,
                    posOverride: new Vec(x + Math.Round(spacing * i), PeekRowY),
                    ignoreAnim: true,
                    keyOverride: new UIKey(PeekCardUK, i),
                    onMouseDown: this,
                    forceIsInteractible: true
                );
            }
        }

        g.Pop();
    }

    private void RenderChat(G g)
    {
        var lines = CrewChat.Lines;
        double now = CrewChat.Now;
        int maxLines = chatOpen ? OpenLineCount : ClosedLineCount;

        int first = lines.Count;
        double height = 0;
        while (first > 0 && lines.Count - first < maxLines)
        {
            var candidate = lines[first - 1];
            if (!chatOpen && now - candidate.Time > ChatFadeAfter)
            {
                break;
            }

            height += Draw.Text(Format(candidate), 0, 0, DB.pinch, maxWidth: ChatWidth - 12, dontDraw: true).h + 1;
            first--;
        }

        double y = ChatInputY - height - 1;
        if (chatOpen && height > 0)
        {
            Draw.Rect(ChatX, y - 1, ChatWidth, height + 1, Colors.black.fadeAlpha(0.6));
        }

        for (int i = first; i < lines.Count; i++)
        {
            var entry = lines[i];
            double alpha = chatOpen ? 1 : Math.Clamp(ChatFadeAfter - (now - entry.Time), 0, 1);
            var color = entry.IsNotice ? Colors.textFaint : ColorOf(entry.Sender);
            if (entry.IsNotice)
            {
                Icons.Draw(Icons.Talk, ChatX, y - 1, color: Colors.white.fadeAlpha(alpha));
            }
            else
            {
                Draw.Rect(ChatX + 1, y + 1, 3, 5, color.fadeAlpha(alpha));
            }
            var rect = Draw.Text(Format(entry), ChatX + 10, y, DB.pinch, color.fadeAlpha(alpha), maxWidth: ChatWidth - 12, outline: Colors.black.fadeAlpha(alpha));
            y += rect.h + 1;
        }

        if (!chatOpen)
        {
            return;
        }

        Draw.Rect(ChatX, ChatInputY, ChatWidth, ChatInputHeight, Colors.black.fadeAlpha(0.85));
        Draw.Rect(ChatX, ChatInputY, 2, ChatInputHeight, ColorOf(ClientManager.Instance.PlayerIndex));
        if (draft.Length == 0)
        {
            Draw.Text(ModEntry.Instance.Localizations.Localize(["chat", "placeholder"]), ChatX + 5, ChatInputY + 2, DB.pinch, Colors.textFaint.fadeAlpha(0.6));
        }
        line.Clear().Append(draft);
        if (g.time % 1.0 < 0.5)
        {
            line.Append('_');
        }
        Draw.Text(line.ToString(), ChatX + 5, ChatInputY + 2, DB.pinch, Colors.textMain);
    }

    private string Format(ChatLine entry)
    {
        if (entry.IsNotice)
        {
            return entry.Text;
        }

        line.Clear().Append(CrewRoster.NameOf(entry.Sender)).Append(": ").Append(entry.Text);
        return line.ToString();
    }

    private static string Fit(string text, double maxWidth)
    {
        if (Draw.Text(text, 0, 0, DB.pinch, dontDraw: true).w <= maxWidth)
        {
            return text;
        }

        for (int length = text.Length - 1; length > 0; length--)
        {
            var candidate = string.Concat(text.AsSpan(0, length), "..");
            if (Draw.Text(candidate, 0, 0, DB.pinch, dontDraw: true).w <= maxWidth)
            {
                return candidate;
            }
        }
        return "..";
    }

    public void OnMouseDown(G g, Box b)
    {
        if (b.key is not { } key)
        {
            return;
        }

        if (key.k == PeekTabUK)
        {
            peeking = peeking == key.v ? -1 : key.v;
            Audio.Play(Event.Click);
        }
        else if (key.k == PeekBackdropUK)
        {
            peeking = -1;
        }
        else if (key.k == PeekCardUK && peeking >= 0 && CrewHands.HandOf(peeking) is { } hand && key.v < hand.Count)
        {
            CrewHands.Suggest((byte)peeking, hand[key.v]);
            Audio.Play(Event.Click);
            peeking = -1;
        }
    }
}
