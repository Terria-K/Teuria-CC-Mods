using daisyowl.text;
using HarmonyLib;
using LiteNetLib;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public sealed record ChoicePick(byte Owner, string Script, int Line, int Choice, bool ChanceHit, string Jump);

public sealed record ChoiceTally(string Script, int Line, int?[] Votes)
{
    public bool Matches(Dialogue dialogue) => Script == (dialogue.ctx.script ?? "") && Line == dialogue.ctx.idx;
}

[HarmonyPatch]
public static class DialogueSyncPatches
{
    private const int MaxPendingPicks = 8;
    private const double ForcedChanceHit = 2.0;

    private static ChoicePick? applying;

    public static Dialogue? CurrentDialogue(G g)
    {
        return g.state.route switch
        {
            Dialogue dialogue => dialogue,
            Combat { routeOverride: Dialogue dialogue } => dialogue,
            _ => null
        };
    }

    public static bool IsShop(Dialogue dialogue) => dialogue.bg is BGShop or BGShopEmpty;

    public static bool IsShared(Dialogue dialogue)
    {
        return CoOpSession.IsActive
            && ClientManager.Instance.IsConnected
            && CurrentDialogue(MG.inst.g) == dialogue
            && !IsShop(dialogue);
    }

    [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.InvokeChoice))]
    [HarmonyPrefix]
    public static bool InvokeChoice_Prefix(Dialogue __instance, G g, Choice choice, out double? __state)
    {
        __state = choice.chance;
        if (applying is { } pick)
        {
            if (choice.chance is not null)
            {
                choice.chance = pick.ChanceHit ? ForcedChanceHit : -1.0;
            }
            return true;
        }

        if (!IsShared(__instance))
        {
            return true;
        }

        string script = __instance.ctx.script ?? "";
        int line = __instance.ctx.idx;
        int index = IndexOf(__instance.shout?.GetChoices(g), choice);
        if (index < 0 || CoOpSession.PendingPicks.Exists(p => p.Script == script && p.Line == line))
        {
            return false;
        }

        byte local = ClientManager.Instance.PlayerIndex;
        if (CoOpSession.ChoiceVotes is not { } tally || tally.Script != script || tally.Line != line)
        {
            tally = new ChoiceTally(script, line, new int?[NetConstants.MaxPlayers]);
            CoOpSession.ChoiceVotes = tally;
        }
        tally.Votes[local] = index;

        var writer = ClientManager.Instance.Begin(PacketType.ChoiceVote);
        writer.Put(script);
        writer.Put(line);
        writer.Put(index);
        ClientManager.Instance.Send(writer);
        return false;
    }

    [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.InvokeChoice))]
    [HarmonyFinalizer]
    public static void InvokeChoice_Finalizer(Dialogue __instance, Choice choice, double? __state)
    {
        choice.chance = __state;
        if (applying is not { } pick)
        {
            return;
        }

        if (pick.Owner != ClientManager.Instance.PlayerIndex)
        {
            __instance.actionQueue.RemoveAll(action => action is AArtifactOffering);
        }

        if (pick.Jump.Length == 0)
        {
            return;
        }

        for (int i = __instance.actionQueue.Count - 1; i >= 0; i--)
        {
            if (__instance.actionQueue[i] is AJumpScript jump)
            {
                jump.script = pick.Jump;
                break;
            }
        }
    }

    [HarmonyPatch(typeof(Dialogue), nameof(Dialogue.Render))]
    [HarmonyPostfix]
    public static void Render_Postfix(Dialogue __instance, G g)
    {
        if (!IsShared(__instance) || CoOpSession.ChoiceVotes is not { } tally || !tally.Matches(__instance))
        {
            return;
        }

        var choices = __instance.shout?.GetChoices(g);
        int voted = 0;
        double y = 16;
        for (int i = 0; i < tally.Votes.Length; i++)
        {
            if (tally.Votes[i] is not { } vote)
            {
                continue;
            }

            voted++;
            string label = choices is not null && vote < choices.Count ? choices[vote].label : $"#{vote + 1}";
            var line = ModEntry.Instance.Localizations.Localize(["dialogue", "voteLine"], new { Name = CrewRoster.NameOf(i), Choice = label });
            Draw.Text(line, G.screenSize.x / 2.0, y, DB.pinch, CrewOverlay.ColorOf(i), align: TAlign.Center, maxWidth: 300, outline: Colors.black);
            y += 10;
        }

        var status = ModEntry.Instance.Localizations.Localize(["dialogue", "voting"], new { Votes = voted, Players = CoOpSession.PlayerCount });
        Draw.Text(status, G.screenSize.x / 2.0, 4, DB.pinch, Colors.textMain, align: TAlign.Center, outline: Colors.black);
    }

    public static void ReceiveVotes(NetPacketReader reader)
    {
        var tally = new ChoiceTally(reader.GetString(), reader.GetInt(), new int?[NetConstants.MaxPlayers]);
        for (int i = reader.GetByte(); i > 0; i--)
        {
            int player = reader.GetByte();
            int vote = reader.GetInt();
            if (player < tally.Votes.Length)
            {
                tally.Votes[player] = vote;
            }
        }
        CoOpSession.ChoiceVotes = tally;
    }

    public static void Decide(G g, byte owner, string script, int line, int choiceIndex)
    {
        bool chanceHit = false;
        string jump = "";
        if (CurrentDialogue(g) is { } dialogue
            && dialogue.ctx.script == script
            && dialogue.ctx.idx == line
            && dialogue.shout?.GetChoices(g) is { } choices
            && choiceIndex < choices.Count)
        {
            var choice = choices[choiceIndex];
            chanceHit = choice.chance is { } chance && Random.Shared.NextDouble() < chance;
            string? key = chanceHit ? choice.keyChance : choice.key;
            jump = key is null ? "" : DB.story.QuickLookup(g.state, key) ?? "";
        }

        var writer = ClientManager.Instance.Begin(PacketType.ChoicePick);
        writer.Put(owner);
        writer.Put(script);
        writer.Put(line);
        writer.Put(choiceIndex);
        writer.Put(chanceHit);
        writer.Put(jump);
        ClientManager.Instance.Send(writer);
    }

    public static void Enqueue(ChoicePick pick)
    {
        var pending = CoOpSession.PendingPicks;
        if (pending.Count >= MaxPendingPicks)
        {
            pending.RemoveAt(0);
        }
        pending.Add(pick);
    }

    public static void ApplyPendingChoice(G g)
    {
        var pending = CoOpSession.PendingPicks;
        if (pending.Count == 0 || CurrentDialogue(g) is not { } dialogue)
        {
            return;
        }

        if (dialogue.shout?.GetChoices(g) is not { } choices)
        {
            return;
        }

        int match = pending.FindIndex(p => p.Script == dialogue.ctx.script && p.Line == dialogue.ctx.idx);
        if (match < 0)
        {
            return;
        }

        var pick = pending[match];
        pending.RemoveRange(0, match + 1);
        CoOpSession.ChoiceVotes = null;
        DialogueAdvanceSync.Forget(pick.Script);
        if (pick.Choice >= choices.Count)
        {
            return;
        }

        applying = pick;
        try
        {
            dialogue.InvokeChoice(g, choices[pick.Choice]);
        }
        finally
        {
            applying = null;
        }
    }

    private static int IndexOf(List<Choice>? choices, Choice choice)
    {
        if (choices is null)
        {
            return -1;
        }

        int index = choices.IndexOf(choice);
        return index >= 0 ? index : choices.FindIndex(c => c.key == choice.key && c.label == choice.label);
    }
}
