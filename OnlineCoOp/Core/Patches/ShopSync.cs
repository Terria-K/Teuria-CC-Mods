using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class ShopSync
{
    private const string FightShopkeepKey = ".shopAboutToDestroyYou";

    private static int? trackedHull;
    private static int trackedHullMax;

    private static bool IsOnline => CoOpSession.IsActive && ClientManager.Instance.IsConnected;

    [HarmonyPatch(typeof(Events), nameof(Events.NewShop))]
    [HarmonyPostfix]
    public static void NewShop_Postfix(List<Choice> __result)
    {
        if (IsOnline)
        {
            __result.RemoveAll(choice => choice.key == FightShopkeepKey);
        }
    }

    public static void Update(State state)
    {
        if (!IsOnline || DialogueSyncPatches.CurrentDialogue(MG.inst.g) is not { } dialogue || !DialogueSyncPatches.IsShop(dialogue))
        {
            trackedHull = null;
            return;
        }

        var ship = state.ship;
        if (trackedHull is not { } hull)
        {
            Track(ship);
            return;
        }

        int hullDelta = ship.hull - hull;
        int maxDelta = ship.hullMax - trackedHullMax;
        if (hullDelta == 0 && maxDelta == 0)
        {
            return;
        }

        Track(ship);
        var writer = ClientManager.Instance.Begin(PacketType.HullDelta);
        writer.Put(hullDelta);
        writer.Put(maxDelta);
        ClientManager.Instance.Send(writer);
    }

    public static void ReceiveHull(State state, int hullDelta, int maxDelta)
    {
        if (!CoOpSession.IsActive)
        {
            return;
        }

        var ship = state.ship;
        ship.hullMax = Math.Max(1, ship.hullMax + maxDelta);
        ship.hull = Math.Clamp(ship.hull + hullDelta, 0, ship.hullMax);
        if (trackedHull is not null)
        {
            Track(ship);
        }
    }

    private static void Track(Ship ship)
    {
        trackedHull = ship.hull;
        trackedHullMax = ship.hullMax;
    }
}
