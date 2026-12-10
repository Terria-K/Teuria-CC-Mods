using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class AAfterPlayerTurnPatches
{
    [HarmonyPatch(typeof(AAfterPlayerTurn), nameof(AAfterPlayerTurn.Begin))]
    [HarmonyPrefix]
    public static bool Begin_Prefix(AAfterPlayerTurn __instance)
    {
        if (CoOpSession.EndTurnReleased)
        {
            CoOpSession.EndTurnReleased = false;
            return true;
        }

        if (!CoOpSession.IsActive || !ClientManager.Instance.IsConnected)
        {
            return true;
        }

        if (CoOpSession.PendingEndTurn is null)
        {
            CoOpSession.PendingEndTurn = __instance;
            CoOpSession.EndTurnVoteSent = false;
        }

        return false;
    }
}
