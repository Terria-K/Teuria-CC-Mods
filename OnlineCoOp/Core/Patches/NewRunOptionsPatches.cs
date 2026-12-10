using FSPRO;
using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class NewRunOptionsPatches
{
    private static readonly UK OpenLobbyUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();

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
}

file sealed class OpenLobby(NewRunOptions options) : OnMouseDown
{
    public void OnMouseDown(G g, Box b)
    {
        Audio.Play(Event.Click);
        options.subRoute = new CoOpLobby();
    }
}
