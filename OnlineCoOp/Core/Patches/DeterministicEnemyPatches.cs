using HarmonyLib;

namespace Teuria.OnlineCoOp;


// HACK: I know this is not a good idea and will break eventually soon, but I really really wanna get this to work..

[HarmonyPatch]
public static class DeterministicEnemyPatches
{
    private const uint CrystalSalt = 52746;

    // TODO: TURN THE WHOLE THING INTO TRANSPILER, STOP BEING LAZY TERRIA
    [HarmonyPatch(typeof(CrystalBoss), nameof(CrystalBoss.BuildShipForSelf))]
    [HarmonyPostfix]
    public static void CrystalBoss_BuildShipForSelf_Postfix(State s, Ship __result)
    {
        if (!CoOpSession.IsActive)
        {
            return;
        }

        var rng = new Rand(s.rngAi.seed + CrystalSalt);
        var parts = new List<Part>(12);
        for (int i = 0; i < 12; i++)
        {
            parts.Add(new Part
            {
                type = PType.cannon,
                skin = "crystal_" + rng.NextInt() % 4,
                flip = rng.Next() < 0.5,
                offset = new Vec(0.0, rng.NextInt() % 5),
                key = "crystalSolid" + i
            });
        }

        if (s.GetHarderBosses())
        {
            var slots = Enumerable.Range(1, 10).Shuffle(rng).Take(3).ToList();
            for (int i = 0; i < slots.Count; i++)
            {
                parts[slots[i]] = new Part
                {
                    type = PType.empty,
                    skin = "empty_crystal_" + (rng.NextInt() % 5 + 1),
                    flip = rng.Next() < 0.5,
                    key = "crystalEmpty" + i
                };
            }
        }

        __result.parts = parts;
    }
}
