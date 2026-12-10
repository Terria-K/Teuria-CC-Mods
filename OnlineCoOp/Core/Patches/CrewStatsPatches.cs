using HarmonyLib;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class CrewStatsPatches
{
    private static readonly Stack<EffectSnapshot> pool = new();

    [HarmonyPatch(typeof(Combat), nameof(Combat.BeginCardAction))]
    [HarmonyPrefix]
    public static void BeginAction_Prefix(Combat __instance, G g, CardAction a, out EffectSnapshot? __state)
    {
        __state = null;
        if (!CoOpSession.IsActive || !CrewStats.HasRun || __instance.otherShip is null)
        {
            return;
        }

        if (CrewStats.OwnerOf(a, __instance) is not { } actor)
        {
            return;
        }

        __state = pool.Count > 0 ? pool.Pop() : new EffectSnapshot();
        __state.Capture(actor, CrewStats.CurrentActor, g.state, __instance);
        CrewStats.CurrentActor = actor;
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.BeginCardAction))]
    [HarmonyFinalizer]
    public static void BeginAction_Finalizer(Combat __instance, G g, CardAction a, EffectSnapshot? __state)
    {
        if (__state is null)
        {
            return;
        }

        CrewStats.Record(__state.Actor, __state.Measure(g.state, __instance));
        if (a is ASpawn spawn)
        {
            CrewStats.OwnSpawn(__instance, spawn.thing, __state.Actor);
        }

        CrewStats.CurrentActor = __state.PreviousActor;
        pool.Push(__state);
    }

    [HarmonyPatch(typeof(RunSummaryRoute), nameof(RunSummaryRoute.LeaveScreen))]
    [HarmonyPrefix]
    public static bool LeaveScreen_Prefix(RunSummaryRoute __instance, G g)
    {
        if (g.state.route != __instance || __instance.runSummary is not { } summary || !CrewStats.ShouldShowFor(summary))
        {
            return true;
        }

        CrewStats.SummaryShown = true;
        g.state.ChangeRoute(() => new CrewSummaryRoute(__instance));
        return false;
    }
}
