using daisyowl.text;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public static class PingIndicator
{
    private const double IconSize = 15;
    private const double Margin = 3;
    private const float StalledAfterMs = 1500;

    private static readonly int[] UpperBounds = [250, 150, 80];
    private static readonly Color[] LevelColors =
    [
        new(1.0, 0.0, 0.0),
        new(0.92, 0.93, 0.35),
        new(0.31, 0.64, 0.25),
        new(0.14, 1.0, 0.0)
    ];

    private static int shownRoundTrip = -1;
    private static string label = "";

    public static void Render()
    {
        if (!ClientManager.Instance.TryGetLatency(out int roundTrip, out float silenceMs))
        {
            return;
        }

        bool stalled = silenceMs > StalledAfterMs;
        int level = stalled ? 0 : LevelOf(roundTrip);
        double x = G.screenSize.x - IconSize - Margin;
        double y = Margin;
        Draw.Sprite(ModEntry.Instance.PingSprites[level], x, y);
        Draw.Text(stalled ? "..." : Label(roundTrip), x - 2, y + 6, DB.pinch, LevelColors[level], align: TAlign.Right, outline: Colors.black);
    }

    private static int LevelOf(int roundTrip)
    {
        int level = 0;
        while (level < UpperBounds.Length && roundTrip < UpperBounds[level])
        {
            level++;
        }
        return level;
    }

    private static string Label(int roundTrip)
    {
        if (roundTrip != shownRoundTrip)
        {
            shownRoundTrip = roundTrip;
            label = $"{roundTrip}ms";
        }
        return label;
    }
}
