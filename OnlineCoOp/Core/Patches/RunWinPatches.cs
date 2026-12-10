using HarmonyLib;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class RunWinPatches
{
    private static bool skippingStory;

    [HarmonyPatch(typeof(State), nameof(State.MakeRunWinRoute))]
    [HarmonyPrefix]
    public static void MakeRunWinRoute_Prefix() => skippingStory = CoOpSession.IsActive;

    [HarmonyPatch(typeof(State), nameof(State.MakeRunWinRoute))]
    [HarmonyPostfix]
    public static void MakeRunWinRoute_Postfix(State __instance, ref Route __result)
    {
        if (!skippingStory || __result is RunSummaryRoute || __instance.pendingRunSummary is not { } summary)
        {
            return;
        }

        __instance.pendingRunSummary = null;
        __result = new RunSummaryRoute { runSummary = summary };
    }

    [HarmonyPatch(typeof(State), nameof(State.MakeRunWinRoute))]
    [HarmonyFinalizer]
    public static void MakeRunWinRoute_Finalizer() => skippingStory = false;

    [HarmonyPatch(typeof(RunWinHelpers), nameof(RunWinHelpers.GetChoices))]
    [HarmonyPrefix]
    public static bool GetChoices_Prefix(ref List<Choice> __result)
    {
        if (!skippingStory)
        {
            return true;
        }

        __result = [];
        return false;
    }
}
