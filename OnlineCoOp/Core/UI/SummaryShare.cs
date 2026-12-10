using HarmonyLib;
using Microsoft.Extensions.Logging;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class SummaryShare
{
    private static string? pendingPath;
    private static Action<bool>? pendingDone;

    public static string Folder => Path.GetFullPath(Path.Combine("Screenshots", "WhoCarried"));

    public static void CaptureAfterFrame(string path, Action<bool> done)
    {
        pendingPath = path;
        pendingDone = done;
    }

    [HarmonyPatch(typeof(MG), "Draw")]
    [HarmonyPostfix]
    public static void Draw_Postfix(MG __instance)
    {
        if (pendingPath is not { } path)
        {
            return;
        }

        var done = pendingDone;
        pendingPath = null;
        pendingDone = null;
        bool saved;
        try
        {
            __instance.TakeScreenshot(path);
            saved = true;
        }
        catch (Exception e)
        {
            ModEntry.Instance.Logger.LogError(e, "Could not save the summary screenshot");
            saved = false;
        }
        done?.Invoke(saved);
    }
}
