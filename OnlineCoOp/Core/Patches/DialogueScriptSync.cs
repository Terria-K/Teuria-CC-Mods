using Newtonsoft.Json;
using daisyowl.text;
using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public readonly record struct HostScript(string Script, uint ScriptSeed);

[HarmonyPatch]
public static class DialogueScriptSync
{
    private sealed class HostFrame(int seq)
    {
        public int Seq { get; } = seq;
        public bool Skipped { get; set; }
    }

    private static readonly Dictionary<int, HostScript> received = [];
    private static readonly Stack<HostFrame> hostFrames = [];
    private static int sequence;
    private static bool bypass;
    private static AwaitHostScript? lastAwait;

    public static bool IsBuildingNode { get; set; }

    private static bool IsSynced => !bypass && !IsBuildingNode && CoOpSession.IsActive && ClientManager.Instance.IsConnected;

    public static void Reset()
    {
        sequence = 0;
        received.Clear();
        hostFrames.Clear();
        lastAwait = null;
    }

    public static void Receive(int seq, string script, uint scriptSeed) => received[seq] = new HostScript(script, scriptSeed);

    public static bool TryTake(int seq, out HostScript host) => received.Remove(seq, out host);

    [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.MakeDialogueRouteOrSkip))]
    [HarmonyPrefix]
    public static bool MakeDialogue_Prefix(State s, string? script, OnDone? onDone, ref Route __result, out bool __state)
    {
        lastAwait = null;
        __state = false;
        if (!IsSynced)
        {
            return true;
        }

        if (ClientManager.Instance.IsHost)
        {
            hostFrames.Push(new HostFrame(++sequence));
            __state = true;
            return true;
        }

        int seq = ++sequence;
        if (TryTake(seq, out var host))
        {
            __result = Build(s, host, onDone);
            return false;
        }

        __result = lastAwait = new AwaitHostScript(seq, script, onDone);
        return false;
    }

    [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.MakeDialogueRouteOrSkip))]
    [HarmonyPostfix]
    public static void MakeDialogue_Postfix(State s, Route __result, bool __state)
    {
        if (!__state || !hostFrames.TryPeek(out var frame))
        {
            return;
        }

        var writer = ClientManager.Instance.Begin(PacketType.DialogueScript);
        writer.Put(frame.Seq);
        writer.Put(!frame.Skipped && __result is Dialogue dialogue ? dialogue.ctx.script ?? "" : "");
        writer.Put(s.rngScript.seed);
        ClientManager.Instance.Send(writer);
    }

    [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.MakeDialogueRouteOrSkip))]
    [HarmonyFinalizer]
    public static void MakeDialogue_Finalizer(bool __state)
    {
        if (__state)
        {
            hostFrames.TryPop(out _);
        }
    }

    [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.MakeNextRoute))]
    [HarmonyPrefix]
    public static void MakeNextRoute_Prefix()
    {
        if (hostFrames.TryPeek(out var frame))
        {
            frame.Skipped = true;
        }
    }

    [HarmonyPatch(typeof(AMidCombatDialogue), nameof(AMidCombatDialogue.Begin))]
    [HarmonyPostfix]
    public static void MidCombatDialogue_Postfix(Combat c)
    {
        if (lastAwait is { } waiting && c.routeOverride is null)
        {
            c.routeOverride = waiting;
        }
        lastAwait = null;
    }

    public static Route Build(State s, HostScript host, OnDone? onDone)
    {
        var route = BuildDialogue(s, host.Script, onDone) ?? Dialogue.MakeNextRoute(s, onDone);
        s.rngScript.seed = host.ScriptSeed;
        return route;
    }

    public static Dialogue? BuildDialogue(State s, string script, OnDone? onDone)
    {
        if (script.Length == 0 || !DB.story.all.TryGetValue(script, out var node) || node.lines.Count == 0)
        {
            return null;
        }

        var dialogue = new Dialogue
        {
            ctx = new ScriptCtx { script = script },
            onDone = onDone
        };
        dialogue.SetBg(s, node.bg, node.bgSetup);
        if (!(node.introDelay ?? true))
        {
            dialogue.introTimer = 0.8;
        }
        return dialogue;
    }

    public static Route RunLocally(Func<Route> make)
    {
        bypass = true;
        try
        {
            return make();
        }
        finally
        {
            bypass = false;
        }
    }
}

public sealed class AwaitHostScript(int seq, string? requested, OnDone? onDone) : Route
{
    [JsonProperty] private readonly int seq = seq;
    [JsonProperty] private readonly string? requested = requested;
    [JsonProperty] private readonly OnDone? onDone = onDone;
    private bool leaving;

    public override bool GetShowCockpit() => false;

    public override void Render(G g)
    {
        Draw.Fill(Colors.black);
        var text = ModEntry.Instance.Localizations.Localize(["dialogue", "waitingForHost"]);
        Draw.Text(text, G.screenSize.x / 2.0, G.screenSize.y / 2.0, DB.pinch, Colors.textMain, align: TAlign.Center);

        if (leaving)
        {
            return;
        }

        var state = g.state;
        Func<Route> next;
        if (DialogueScriptSync.TryTake(seq, out var host))
        {
            next = () => DialogueScriptSync.Build(state, host, onDone);
        }
        else if (!CoOpSession.IsActive || !ClientManager.Instance.IsConnected)
        {
            next = () => DialogueScriptSync.RunLocally(() => Dialogue.MakeDialogueRouteOrSkip(state, requested, onDone));
        }
        else
        {
            return;
        }

        leaving = true;
        if (state.route is Combat combat && combat.routeOverride == this)
        {
            combat.routeOverride = next() is var route and (Dialogue or AwaitHostScript) ? route : null;
        }
        else
        {
            state.ChangeRoute(next);
        }
    }
}
