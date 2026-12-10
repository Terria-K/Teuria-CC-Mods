using HarmonyLib;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class CrewOverlayPatches
{
    [HarmonyPatch(typeof(Input), nameof(Input.UpdateKeyboard))]
    [HarmonyPostfix]
    public static void UpdateKeyboard_Postfix() => CrewOverlay.Instance.AfterKeyboard();

    [HarmonyPatch(typeof(State), nameof(State.DrawOverlay))]
    [HarmonyPostfix]
    public static void DrawOverlay_Postfix(G g) => CrewOverlay.Instance.Render(g);

    [HarmonyPatch(typeof(Combat), nameof(Combat.RenderCards))]
    [HarmonyPrefix]
    public static void RenderCards_Prefix(Combat __instance)
    {
        if (CrewHands.Suggestion is { } suggestion)
        {
            __instance.hilightedCards.Add(suggestion.Uuid);
        }
    }
}
