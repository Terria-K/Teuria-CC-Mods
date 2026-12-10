using HarmonyLib;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class SaveGuardPatches
{
    public readonly record struct Swapped(Route? Route, NewRunOptions? LobbyOptions, Route? Lobby, Combat? HeldTurnCombat, AAfterPlayerTurn? HeldTurn);

    [HarmonyPatch(typeof(State), "SaveToPath")]
    [HarmonyPrefix]
    public static void SaveToPath_Prefix(State __instance, out Swapped __state)
    {
        Route? route = null;
        NewRunOptions? lobbyOptions = null;
        Route? lobby = null;
        Combat? heldTurnCombat = null;
        AAfterPlayerTurn? heldTurn = null;

        switch (__instance.route)
        {
            case CrewSummaryRoute summary:
                route = summary;
                __instance.route = summary.Summary;
                break;
            case NewRunOptions { subRoute: CoOpLobby } options:
                lobbyOptions = options;
                lobby = options.subRoute;
                options.subRoute = null;
                break;
            case Combat combat when CoOpSession.PendingEndTurn is { } turn && !combat.cardActions.Contains(turn):
                heldTurnCombat = combat;
                heldTurn = turn;
                combat.cardActions.Insert(0, turn);
                break;
        }

        __state = new Swapped(route, lobbyOptions, lobby, heldTurnCombat, heldTurn);
    }

    [HarmonyPatch(typeof(State), "SaveToPath")]
    [HarmonyFinalizer]
    public static void SaveToPath_Finalizer(State __instance, Swapped __state)
    {
        if (__state.Route is { } route)
        {
            __instance.route = route;
        }
        if (__state.LobbyOptions is { } options)
        {
            options.subRoute = __state.Lobby;
        }
        if (__state.HeldTurnCombat is { } combat && __state.HeldTurn is { } turn)
        {
            combat.cardActions.Remove(turn);
        }
    }
}
