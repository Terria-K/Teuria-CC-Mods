using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class RngPatches
{
    [HarmonyPatch(typeof(Combat), nameof(Combat.Make))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static void Make_Prefix(State s, bool doForReal)
    {
        if (doForReal && CoOpSession.IsActive)
        {
            CoOpRng.ReseedForCombat(s);
        }
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.BeginCardAction))]
    [HarmonyPrefix]
    public static void BeginCardAction_Prefix(G g, CardAction a, out SharedRngs? __state)
    {
        __state = CoOpSession.IsActive && ClientMessages.IsLocalOnly(a) ? CoOpRng.Isolate(g.state) : null;
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.BeginCardAction))]
    [HarmonyFinalizer]
    public static void BeginCardAction_Finalizer(G g, SharedRngs? __state)
    {
        if (__state is { } shared)
        {
            CoOpRng.Restore(g.state, shared);
        }
    }
}
