using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public readonly record struct ChatLine(byte Sender, string Text, double Time, bool IsNotice);

public static class CrewChat
{
    public const int MaxMessageLength = 100;
    private const int MaxLines = 32;

    private static readonly List<ChatLine> lines = [];

    public static IReadOnlyList<ChatLine> Lines => lines;

    public static double Now => MG.inst.g?.time ?? 0;

    public static bool IsAllowedChar(char c) => !char.IsControl(c) && c is not '<' and not '>';

    public static void Send(string text)
    {
        text = Sanitize(text);
        if (text.Length == 0 || !ClientManager.Instance.IsConnected)
        {
            return;
        }

        var writer = ClientManager.Instance.Begin(PacketType.Chat);
        writer.Put(text);
        ClientManager.Instance.Send(writer);
    }

    public static void Receive(byte sender, string text)
    {
        text = Sanitize(text);
        if (text.Length > 0)
        {
            Add(new ChatLine(sender, text, Now, false));
        }
    }

    public static void Notice(byte sender, string text) => Add(new ChatLine(sender, Sanitize(text), Now, true));

    private static void Add(ChatLine line)
    {
        if (lines.Count >= MaxLines)
        {
            lines.RemoveAt(0);
        }
        lines.Add(line);
    }

    private static string Sanitize(string text)
    {
        var trimmed = text.AsSpan().Trim();
        if (trimmed.Length > MaxMessageLength)
        {
            trimmed = trimmed[..MaxMessageLength];
        }

        Span<char> buffer = stackalloc char[trimmed.Length];
        int length = 0;
        foreach (char c in trimmed)
        {
            if (IsAllowedChar(c))
            {
                buffer[length++] = c;
            }
        }
        return new string(buffer[..length]);
    }
}
