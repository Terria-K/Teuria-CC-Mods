using System.Reflection;
using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;
using Teuria.OnlineCoOp.TheServer;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class StatePatches
{
    [HarmonyPatch(typeof(State), nameof(State.Update))]
    [HarmonyPostfix]
    public static void State_Update_Postfix(State __instance)
    {
        SteamLobby.Pump();
        ServerManager.Instance.Poll();
        ClientManager.Instance.Poll();
        MapRoutePatches.ApplyPendingTravel(__instance);
        DialogueSyncPatches.ApplyPendingChoice(MG.inst.g);
        DialogueAdvanceSync.ApplyPending(MG.inst.g);
        ShopSync.Update(__instance);
        CrewHands.Update(__instance);
        CombatSync.Update(__instance);
        CrewAssignment.UpdateAsHost(__instance);
        CrewHandover.Update(__instance);
    }
}

[HarmonyPatch]
public static class StateHiddenPatches
{
    public static MethodBase TargetMethod()
    {
        return typeof(State).GetNestedTypes(AccessTools.all)
            .SelectMany(t => t.GetMethods(AccessTools.all))
            .First(m => m.Name.StartsWith("<PopulateRun>") && m.ReturnType == typeof(Route));
    }

    public static void Prefix() => ArtifactSync.Suppress();

    public static void Finalizer() => ArtifactSync.Release();

    public static void Postfix()
    {
        if (!CoOpSession.IsActive)
        {
            return;
        }

        MG.inst.g.state.deck.RemoveAll(CoOpSession.IsForeignCard);
    }
}
