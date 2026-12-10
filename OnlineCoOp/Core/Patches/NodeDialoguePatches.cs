using Newtonsoft.Json;
using daisyowl.text;
using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public sealed record NodeDialogue(Vec Node, string Script, uint EventSeed, uint ScriptSeed);

[HarmonyPatch]
public static class NodeDialoguePatches
{
    private static bool runningOriginal;

    private static bool IsSynced => !runningOriginal && CoOpSession.IsActive && ClientManager.Instance.IsConnected;

    [HarmonyPatch(typeof(MapEvent), nameof(MapEvent.MakeRoute))]
    [HarmonyPrefix]
    public static bool MapEvent_Prefix(State s, Vec coord, ref Route __result) => InterceptForHost(s, coord, ref __result);

    [HarmonyPatch(typeof(MapEvent), nameof(MapEvent.MakeRoute))]
    [HarmonyPostfix]
    public static void MapEvent_Postfix(State s, Vec coord, Route __result) => ShareWithCrew(s, coord, __result);

    [HarmonyPatch(typeof(MapEvent), nameof(MapEvent.MakeRoute))]
    [HarmonyFinalizer]
    public static void MapEvent_Finalizer() => DialogueScriptSync.IsBuildingNode = false;

    [HarmonyPatch(typeof(MapShop), nameof(MapShop.MakeRoute))]
    [HarmonyFinalizer]
    public static void MapShop_Finalizer() => DialogueScriptSync.IsBuildingNode = false;

    [HarmonyPatch(typeof(MapShop), nameof(MapShop.MakeRoute))]
    [HarmonyPrefix]
    public static bool MapShop_Prefix(State s, Vec coord, ref Route __result) => InterceptForHost(s, coord, ref __result);

    [HarmonyPatch(typeof(MapShop), nameof(MapShop.MakeRoute))]
    [HarmonyPostfix]
    public static void MapShop_Postfix(State s, Vec coord, Route __result) => ShareWithCrew(s, coord, __result);

    private static bool InterceptForHost(State s, Vec coord, ref Route __result)
    {
        if (!IsSynced)
        {
            return true;
        }

        if (ClientManager.Instance.IsHost)
        {
            DialogueScriptSync.IsBuildingNode = true;
            return true;
        }

        __result = new AwaitHostDialogue(coord);
        return false;
    }

    private static void ShareWithCrew(State s, Vec coord, Route __result)
    {
        if (!IsSynced || !ClientManager.Instance.IsHost)
        {
            return;
        }

        var writer = ClientManager.Instance.Begin(PacketType.NodeDialogue);
        writer.Put((int)coord.x);
        writer.Put((int)coord.y);
        writer.Put(__result is Dialogue dialogue ? dialogue.ctx.script ?? "" : "");
        writer.Put(s.rngCurrentEvent.seed);
        writer.Put(s.rngScript.seed);
        ClientManager.Instance.Send(writer);
    }

    public static Route MakeLocalRoute(State s, Vec node)
    {
        runningOriginal = true;
        try
        {
            return DialogueScriptSync.RunLocally(() => s.map.markers[node].contents.MakeRoute(s, node));
        }
        finally
        {
            runningOriginal = false;
        }
    }

    public static Route MakeHostRoute(State s, NodeDialogue host)
    {
        Route route = DialogueScriptSync.BuildDialogue(s, host.Script, OnDone.map) ?? Dialogue.MakeNextRoute(s, OnDone.map);

        s.rngCurrentEvent.seed = host.EventSeed;
        s.rngScript.seed = host.ScriptSeed;
        return route;
    }
}

public sealed class AwaitHostDialogue(Vec node) : Route
{
    [JsonProperty] private readonly Vec node = node;
    private bool leaving;

    public override bool GetShowCockpit() => false;

    public override void Render(G g)
    {
        Draw.Fill(Colors.black);
        var text = ModEntry.Instance.Localizations.Localize(["map", "waitingForHost"]);
        Draw.Text(text, G.screenSize.x / 2.0, G.screenSize.y / 2.0, DB.pinch, Colors.textMain, align: TAlign.Center);

        var state = g.state;
        if (leaving)
        {
            return;
        }

        if (CoOpSession.PendingNodeDialogue is { } host && host.Node == node)
        {
            CoOpSession.PendingNodeDialogue = null;
            leaving = true;
            state.ChangeRoute(() => NodeDialoguePatches.MakeHostRoute(state, host));
        }
        else if (!CoOpSession.IsActive || !ClientManager.Instance.IsConnected)
        {
            leaving = true;
            state.ChangeRoute(() => NodeDialoguePatches.MakeLocalRoute(state, node));
        }
    }
}
