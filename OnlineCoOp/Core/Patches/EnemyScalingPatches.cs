using HarmonyLib;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class EnemyScalingPatches
{
    [HarmonyPatch(typeof(Combat), nameof(Combat.Make))]
    [HarmonyPostfix]
    public static void Make_Postfix(Combat __result, bool doForReal)
    {
        double scale = CoOpSession.EnemyScaling;
        if (!doForReal || !CoOpSession.IsActive || scale <= 1.0)
        {
            return;
        }

        var enemy = __result.otherShip;
        enemy.hullMax = Scale(enemy.hullMax, scale);
        enemy.hull = Scale(enemy.hull, scale);
        enemy.shieldMaxBase = Scale(enemy.shieldMaxBase, scale);
        enemy.Set(Status.shield, Math.Min(Scale(enemy.Get(Status.shield), scale), enemy.GetMaxShield()));
    }

    private static int Scale(int value, double scale) => (int)Math.Ceiling(value * scale);
}
