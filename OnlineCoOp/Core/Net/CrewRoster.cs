namespace Teuria.OnlineCoOp;

public static class CrewRoster
{
    private static readonly string?[] names = new string?[NetConstants.MaxPlayers];
    private static readonly string[] fallbackNames = ["P1", "P2", "P3"];

    private static readonly Color[] PlayerColors =
    [
        new(0.36, 0.79, 1.0),
        new(1.0, 0.55, 0.42),
        new(0.55, 0.95, 0.5)
    ];

    public static Color ColorOf(int player) => PlayerColors[player % PlayerColors.Length];

    public static string NameOf(int player)
    {
        if (player < 0 || player >= names.Length)
        {
            return "?";
        }
        return names[player] is { Length: > 0 } name ? name : fallbackNames[player];
    }

    public static bool IsPresent(int player) => player >= 0 && player < names.Length && names[player] is not null;

    public static void Clear() => Array.Clear(names);

    public static void Set(int player)
    {
        if (player >= 0 && player < names.Length)
        {
            names[player] = "";
        }
    }
}
