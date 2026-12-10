using System.Text;
using Microsoft.Xna.Framework;

namespace Teuria.OnlineCoOp;

public static class TextInput
{
    private const int MaxPending = 128;
    private static readonly Queue<char> pending = new();
    private static bool subscribed;
    private static object? owner;

    public static bool IsIdle => owner is null;

    public static bool IsOwnedBy(object who) => owner == who;

    public static void SetCapturing(object who, bool value)
    {
        if (!subscribed)
        {
            MG.inst.Window.TextInput += OnTextInput;
            subscribed = true;
        }

        if (value && owner != who)
        {
            owner = who;
            pending.Clear();
        }
        else if (!value && owner == who)
        {
            owner = null;
            pending.Clear();
        }
    }

    public static bool Apply(object who, StringBuilder text, int maxLength, Func<char, bool> accept)
    {
        if (owner != who)
        {
            return false;
        }

        bool submitted = false;
        while (pending.TryDequeue(out char c))
        {
            switch (c)
            {
                case '\b':
                    if (text.Length > 0)
                    {
                        text.Length--;
                    }
                    break;
                case '\r' or '\n':
                    submitted = true;
                    break;
                default:
                    if (text.Length < maxLength && accept(c))
                    {
                        text.Append(c);
                    }
                    break;
            }
        }

        return submitted;
    }

    private static void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (owner is not null && pending.Count < MaxPending)
        {
            pending.Enqueue(e.Character);
        }
    }
}
