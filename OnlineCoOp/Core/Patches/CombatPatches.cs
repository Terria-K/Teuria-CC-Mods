using daisyowl.text;
using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class CombatPatches
{
    [HarmonyPatch(typeof(Combat), nameof(Combat.DoEvade))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static void BeginEvadeCapture(G g) => ActionCapture.Begin(g.state);

    [HarmonyPatch(typeof(Combat), nameof(Combat.DoEvade))]
    [HarmonyPriority(Priority.Last)]
    [HarmonyFinalizer]
    public static void EndEvadeCapture(G g) => ActionCapture.End(g.state);

    [HarmonyPatch(typeof(Combat), nameof(Combat.DoDroneShift))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static void BeginDroneShiftCapture(G g) => ActionCapture.Begin(g.state);

    [HarmonyPatch(typeof(Combat), nameof(Combat.DoDroneShift))]
    [HarmonyPriority(Priority.Last)]
    [HarmonyFinalizer]
    public static void EndDroneShiftCapture(G g) => ActionCapture.End(g.state);

    [HarmonyPatch(typeof(Combat), nameof(Combat.TryPlayCard))]
    [HarmonyPriority(Priority.Last)]
    [HarmonyFinalizer]
    public static void EndCardCapture(State s) => ActionCapture.End(s);

    [HarmonyPatch(typeof(Combat), nameof(Combat.TryPlayCard))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static void BeginCardCapture(State s, Card card) => ActionCapture.Begin(s, card);

    [HarmonyPatch(typeof(Combat), nameof(Combat.DrawCards))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static void BeginDrawCapture(State s) => ActionCapture.Begin(s);

    [HarmonyPatch(typeof(Combat), nameof(Combat.DrawCards))]
    [HarmonyPriority(Priority.Last)]
    [HarmonyFinalizer]
    public static void EndDrawCapture(State s) => ActionCapture.End(s);

    [HarmonyPatch(typeof(Combat), nameof(Combat.SendCardToHand))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static void BeginToHandCapture(State s) => ActionCapture.Begin(s);

    [HarmonyPatch(typeof(Combat), nameof(Combat.SendCardToHand))]
    [HarmonyPriority(Priority.Last)]
    [HarmonyFinalizer]
    public static void EndToHandCapture(State s) => ActionCapture.End(s);

    [HarmonyPatch(typeof(Combat), nameof(Combat.DiscardHand))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static void BeginDiscardCapture(State s) => ActionCapture.Begin(s);

    [HarmonyPatch(typeof(Combat), nameof(Combat.DiscardHand))]
    [HarmonyPriority(Priority.Last)]
    [HarmonyFinalizer]
    public static void EndDiscardCapture(State s) => ActionCapture.End(s);

    [HarmonyPatch(typeof(Combat), nameof(Combat.FlipCardInHand))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static void BeginFlipCapture(G g) => ActionCapture.Begin(g.state);

    [HarmonyPatch(typeof(Combat), nameof(Combat.FlipCardInHand))]
    [HarmonyPriority(Priority.Last)]
    [HarmonyFinalizer]
    public static void EndFlipCapture(G g) => ActionCapture.End(g.state);

    [HarmonyPatch(typeof(Combat), nameof(Combat.Queue), typeof(CardAction))]
    [HarmonyPrefix]
    public static bool Queue_Prefix(CardAction __0)
    {
        CrewStats.Inherit(__0);
        return !ActionCapture.TryCapture(false, __0);
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.Queue), typeof(IEnumerable<CardAction>))]
    [HarmonyPrefix]
    public static bool QueueMany_Prefix(IEnumerable<CardAction> __0)
    {
        CrewStats.Inherit(__0);
        return !ActionCapture.TryCapture(false, __0);
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.QueueImmediate), typeof(CardAction))]
    [HarmonyPrefix]
    public static bool QueueImmediate_Prefix(CardAction __0)
    {
        CrewStats.Inherit(__0);
        return !ActionCapture.TryCapture(true, __0);
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.QueueImmediate), typeof(IEnumerable<CardAction>))]
    [HarmonyPrefix]
    public static bool QueueImmediateMany_Prefix(IEnumerable<CardAction> __0)
    {
        CrewStats.Inherit(__0);
        return !ActionCapture.TryCapture(true, __0);
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.Make))]
    [HarmonyPostfix]
    public static void Make_Postfix(bool doForReal)
    {
        if (!doForReal || !CoOpSession.IsActive || !ClientManager.Instance.IsConnected)
        {
            return;
        }

        var writer = ClientManager.Instance.Begin(PacketType.CombatReady);
        writer.Put(CoOpSession.BeginCombat());
        ClientManager.Instance.Send(writer);
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.Update))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    public static bool Update_Prefix() => !CoOpSession.IsWaitingToBoard;

    [HarmonyPatch(typeof(Combat), nameof(Combat.Update))]
    [HarmonyPostfix]
    public static void Update_Postfix(Combat __instance)
    {
        if (CoOpSession.PendingEndTurn is not { } turn)
        {
            return;
        }

        if (CoOpSession.EndTurnReleased)
        {
            CoOpSession.PendingEndTurn = null;
            __instance.QueueImmediate(turn);
        }
        else if (!CoOpSession.EndTurnVoteSent && ActionCapture.Outstanding == 0 && CombatSync.IsSettled(__instance))
        {
            CoOpSession.EndTurnVoteSent = true;
            ClientManager.Instance.Send(ClientManager.Instance.Begin(PacketType.EndTurn));
        }
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.PlayerCanAct))]
    [HarmonyPostfix]
    public static void PlayerCanAct_Postfix(ref bool __result)
    {
        __result &= !CoOpSession.IsWaitingForCrew && !CoOpSession.IsWaitingToBoard;
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.Render))]
    [HarmonyPostfix]
    public static void Render_Postfix()
    {
        string text;
        if (CoOpSession.IsWaitingToBoard)
        {
            text = ModEntry.Instance.Localizations.Localize(["combat", "waitingToBoard"]);
        }
        else if (CoOpSession.IsWaitingForCrew)
        {
            text = ModEntry.Instance.Localizations.Localize(
                ["combat", "waitingForCrew"],
                new { Votes = Math.Max(1, CoOpSession.EndTurnVotes), Players = CoOpSession.PlayerCount }
            );
        }
        else
        {
            return;
        }

        var bounds = Draw.Text(text, G.screenSize.x / 2.0, 4.0, DB.pinch, Colors.textMain, align: TAlign.Center, outline: Colors.black);
        Icons.Draw(CoOpSession.IsWaitingToBoard ? Icons.StartCombat : Icons.EndTurn, bounds.x - 12, 2.0);
    }
}
