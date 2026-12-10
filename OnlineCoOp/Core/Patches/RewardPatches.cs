using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Extensions.Logging;
using Nanoray.Shrike;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class RewardPatches
{
    [HarmonyPatch(typeof(CardReward), nameof(CardReward.GetOffering))]
    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> GetOffering_Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase originalMethod)
    {
        try
        {
            return new SequenceBlockMatcher<CodeInstruction>(instructions)
                .Find(new ElementMatch<CodeInstruction>("call List<Deck?> ToList", i =>
                    i.opcode == OpCodes.Call
                    && i.operand is MethodInfo { Name: nameof(Enumerable.ToList) } method
                    && method.ReturnType == typeof(List<Deck?>)))
                .Insert(SequenceMatcherPastBoundsDirection.After, SequenceMatcherInsertionResultingBounds.IncludingInsertion, [
                    new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(RewardPatches), nameof(KeepLocalDecks)))
                ])
                .AllElements();
        }
        catch (Exception e)
        {
            ModEntry.Instance.Logger.LogError(e, "Could not patch {method}", originalMethod);
            return instructions;
        }
    }

    public static List<Deck?> KeepLocalDecks(List<Deck?> decks)
    {
        if (!CoOpSession.IsActive)
        {
            return decks;
        }

        var local = decks.FindAll(deck => deck is not { } d || !CoOpSession.IsForeignDeck(d));
        return local.Count > 0 ? local : decks;
    }
}

[HarmonyPatch]
public static class ArtifactSyncPatches
{
    [HarmonyPatch(typeof(State), nameof(State.SendArtifactToChar))]
    [HarmonyPostfix]
    public static void SendArtifactToChar_Postfix(State __instance, Artifact r)
    {
        if (CoOpSession.IsActive)
        {
            ArtifactSync.SortForDeterminism(__instance);
        }

        ArtifactSync.Gained(r);
    }

    [HarmonyPatch(typeof(ALoseArtifact), nameof(ALoseArtifact.DoRemoveArtifact))]
    [HarmonyPostfix]
    public static void DoRemoveArtifact_Postfix(string artifactType) => ArtifactSync.Lost(artifactType);

    [HarmonyPatch(typeof(Combat), nameof(Combat.Make))]
    [HarmonyPrefix]
    public static void Make_Prefix() => ArtifactSync.Suppress();

    [HarmonyPatch(typeof(Combat), nameof(Combat.Make))]
    [HarmonyFinalizer]
    public static void Make_Finalizer() => ArtifactSync.Release();

    [HarmonyPatch(typeof(AAddArtifact), nameof(AAddArtifact.Begin))]
    [HarmonyPrefix]
    public static void AddArtifact_Prefix(out bool __state, State s) => __state = SuppressInCombat(s);

    [HarmonyPatch(typeof(AAddArtifact), nameof(AAddArtifact.Begin))]
    [HarmonyFinalizer]
    public static void AddArtifact_Finalizer(bool __state) => ReleaseIf(__state);

    [HarmonyPatch(typeof(ALoseArtifact), nameof(ALoseArtifact.Begin))]
    [HarmonyPrefix]
    public static void LoseArtifact_Prefix(out bool __state, State s) => __state = SuppressInCombat(s);

    [HarmonyPatch(typeof(ALoseArtifact), nameof(ALoseArtifact.Begin))]
    [HarmonyFinalizer]
    public static void LoseArtifact_Finalizer(bool __state) => ReleaseIf(__state);

    private static bool SuppressInCombat(State s)
    {
        if (s.route is not Combat)
        {
            return false;
        }

        ArtifactSync.Suppress();
        return true;
    }

    private static void ReleaseIf(bool suppressed)
    {
        if (suppressed)
        {
            ArtifactSync.Release();
        }
    }
}
