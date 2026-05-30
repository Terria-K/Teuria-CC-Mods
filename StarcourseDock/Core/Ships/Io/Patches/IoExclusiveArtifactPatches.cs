using HarmonyLib;

namespace Teuria.StarcourseDock;

[HarmonyPatch]
internal partial class IoExclusiveArtifactPatches
{
    [HarmonyPatch(typeof(ArtifactReward), nameof(ArtifactReward.GetBlockedArtifacts))]
    [HarmonyPostfix]
    private static void GetBlockedArtifacts_Postfix(HashSet<Type> __result, State s)
    {
        if (s.ship.key == IoShip.IoShipEntry.UniqueName)
        {
            if (s.HasArtifactFromColorless<TrashHatch>())
            {
                __result.Add(typeof(AsteroidAirlock));
            }

            if (!s.HasArtifactFromColorless<AsteroidAirlock>())
            {
                __result.Add(typeof(TrashHatch));
            }
        }
    }
}

