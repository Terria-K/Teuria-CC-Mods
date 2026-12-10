using HarmonyLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class DialogueAdvanceSync
{
    private const int MaxPending = 32;

    private static readonly List<(string Script, int Line)> pending = [];
    private static (string Script, int Line)? requested;
    private static bool applying;

    public static void Reset()
    {
        pending.Clear();
        requested = null;
    }

    public static void Forget(string script) => pending.RemoveAll(p => p.Script == script);

    public static void Receive(string script, int line)
    {
        if (pending.Count >= MaxPending)
        {
            pending.RemoveAt(0);
        }
        pending.Add((script, line));
    }

    [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.OnPlayerAdvanceInput))]
    [HarmonyPrefix]
    public static bool OnPlayerAdvanceInput_Prefix(Dialogue __instance, G g)
    {
        if (applying || !DialogueSyncPatches.IsShared(__instance))
        {
            return true;
        }

        var shout = __instance.shout;
        if (shout is null || shout.GetChoices(g) is not null || !shout.IsDonePrinting())
        {
            return true;
        }

        var key = (__instance.ctx.script ?? "", __instance.ctx.idx);
        if (requested == key)
        {
            return false;
        }

        requested = key;
        var writer = ClientManager.Instance.Begin(PacketType.DialogueAdvance);
        writer.Put(key.Item1);
        writer.Put(key.idx);
        ClientManager.Instance.Send(writer);
        return false;
    }

    public static void ApplyPending(G g)
    {
        if (pending.Count == 0 || DialogueSyncPatches.CurrentDialogue(g) is not { } dialogue || dialogue.shout is null)
        {
            return;
        }

        string script = dialogue.ctx.script ?? "";
        int line = dialogue.ctx.idx;
        int match = pending.FindIndex(p => p.Script == script && p.Line == line);
        if (match < 0)
        {
            return;
        }

        pending.RemoveAt(match);
        requested = null;
        applying = true;
        try
        {
            dialogue.shout.SkipToEnd();
            dialogue.Advance(g);
        }
        finally
        {
            applying = false;
        }
    }
}
