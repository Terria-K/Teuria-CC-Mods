using System.Text;
using Microsoft.Xna.Framework.Input;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public sealed class CrewOverlay
{
    public static readonly CrewOverlay Instance = new();

    private const double ChatX = 4;
    private const double ChatWidth = 170;
    private const double ChatInputY = 178;
    private const double ChatInputHeight = 11;
    private const double ChatFadeAfter = 8.0;
    private const int ClosedLineCount = 6;
    private const int OpenLineCount = 12;

    private readonly StringBuilder draft = new();
    private readonly StringBuilder line = new();
    private bool chatOpen;

    public static Color ColorOf(int player) => CrewRoster.ColorOf(player);

    public void AfterKeyboard()
    {
        var keysDown = Input.keysDown;
        if (!ClientManager.Instance.IsConnected)
        {
            CloseChat();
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

    public void Render(G g)
    {
        if (!ClientManager.Instance.IsConnected)
        {
            return;
        }

        if (!CoOpLobby.IsOpen(g))
        {
            RenderChat(g);
        }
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
}
