using FSPRO;
using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class NewRunOptionsPatches
{
    private static readonly UK OpenLobbyUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK? StartRunUK = Enum.TryParse<UK>("newRun_continue", out var start) ? start : null;
    private static readonly UK? DailyRunUK = Enum.TryParse<UK>("newRun_dailyRun", out var daily) ? daily : null;

    [HarmonyPatch(typeof(NewRunOptions), nameof(NewRunOptions.Render))]
    [HarmonyPostfix]
    public static void Render_Postfix(NewRunOptions __instance, G g)
    {
        if (__instance.subRoute is not null)
        {
            return;
        }

        var client = ClientManager.Instance;
        var label = client.IsConnected
            ? ModEntry.Instance.Localizations.Localize(["lobby", "openButtonConnected"], new { Count = client.LobbyPlayerCount })
            : ModEntry.Instance.Localizations.Localize(["lobby", "openButton"]);

        SharedArt.ButtonText(g, new Vec(404, 88 + 95 + 31), OpenLobbyUK, label, onMouseDown: new OpenLobby(__instance));
    }

    private static bool BlocksSoloRun => ClientManager.Instance.IsConnected && !CoOpSession.IsActive;

    private static bool IsSoloRunKey(UIKey key) => key.k == StartRunUK || key.k == DailyRunUK;

    [HarmonyPatch(typeof(NewRunOptions), nameof(NewRunOptions.OnMouseDown))]
    [HarmonyPrefix]
    public static bool OnMouseDown_Prefix(Box b) => !(BlocksSoloRun && b.key is { } key && IsSoloRunKey(key));

    [HarmonyPatch(typeof(SharedArt), nameof(SharedArt.ButtonText))]
    [HarmonyPrefix]
    public static void ButtonText_Prefix(UIKey key, ref Color? textColor, ref Color? boxColor, ref bool inactive, ref OnMouseDown? onMouseDown)
    {
        if (onMouseDown is NewRunOptions && IsSoloRunKey(key) && BlocksSoloRun)
        {
            textColor = Colors.buttonInactive;
            boxColor = Colors.buttonInactive;
            inactive = true;
            onMouseDown = null;
        }
    }
}

file sealed class OpenLobby(NewRunOptions options) : OnMouseDown
{
    public void OnMouseDown(G g, Box b)
    {
        Audio.Play(Event.Click);
        options.subRoute = new CoOpLobby();
    }
}
