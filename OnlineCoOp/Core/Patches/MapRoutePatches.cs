using System.Text;
using daisyowl.text;
using FSPRO;
using HarmonyLib;
using Microsoft.Extensions.Logging;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class MapRoutePatches
{
    private static readonly StringBuilder label = new();

    private static bool IsVoting => CoOpSession.IsActive && ClientManager.Instance.IsConnected;

    [HarmonyPatch(typeof(MapRoute), nameof(MapRoute.OnClickDestination))]
    [HarmonyPrefix]
    public static bool OnClickDestination_Prefix(G g, Vec key, bool force)
    {
        if (force || !IsVoting || g.state.route is not MapRoute || !g.state.map.CanGoHere(key))
        {
            return true;
        }

        Audio.Play(Event.Click);
        CoOpSession.MapVotes[ClientManager.Instance.PlayerIndex] = key;

        var writer = ClientManager.Instance.Begin(PacketType.MapVote);
        writer.Put((int)key.x);
        writer.Put((int)key.y);
        ClientManager.Instance.Send(writer);
        return false;
    }

    [HarmonyPatch(typeof(MapRoute), nameof(MapRoute.RenderBehindCockpit))]
    [HarmonyPostfix]
    public static void RenderBehindCockpit_Postfix(MapRoute __instance, G g)
    {
        if (!IsVoting || g.state.route != __instance)
        {
            return;
        }

        var map = g.state.map;
        var bounds = Rect.FromPoints(map.markers.Keys.Select(map.GetMarkerPos));
        var origin = new Vec(20, G.screenSize.y / 2.0 - (bounds.y + bounds.y2) / 2.0);
        var votes = CoOpSession.MapVotes;

        int voted = 0;
        for (int i = 0; i < votes.Length; i++)
        {
            if (votes[i] is not { } node)
            {
                continue;
            }

            voted++;
            if (IndexOfFirstVoteFor(node) != i)
            {
                continue;
            }

            label.Clear();
            for (int j = i; j < votes.Length; j++)
            {
                if (votes[j] == node)
                {
                    label.Append(label.Length == 0 ? "" : ", ").Append(ShortName(j));
                }
            }

            var pos = origin + map.GetMarkerPos(node);
            var color = label.Length > 0 && votes.Count(v => v == node) == 1 ? CoOpSession.ColorOf(i) : Colors.textBold;
            Draw.Text(label.ToString(), pos.x, pos.y - 22, DB.pinch, color, align: TAlign.Center, outline: Colors.black);
        }

        bool tied = voted >= CoOpSession.PlayerCount && IsTied(votes);
        var status = ModEntry.Instance.Localizations.Localize(
            ["map", tied ? "tied" : "voting"],
            new { Votes = voted, Players = CoOpSession.PlayerCount }
        );
        Draw.Text(status, G.screenSize.x / 2.0, 4.0, DB.pinch, tied ? Colors.downside : Colors.textMain, align: TAlign.Center, outline: Colors.black);
    }

    public static void ApplyPendingTravel(State state)
    {
        if (CoOpSession.PendingTravel is not { } key || state.route is not MapRoute)
        {
            return;
        }

        CoOpSession.PendingTravel = null;
        CoOpSession.PendingPicks.Clear();
        var map = state.map;
        if (!map.markers.ContainsKey(key))
        {
            ModEntry.Instance.Logger.LogError("Crew voted for map node {key} which does not exist locally", key);
            return;
        }

        Audio.Play(Event.Click);
        state.ChangeRoute(() => map.MakeRoute(state, key));
    }

    private static string ShortName(int player)
    {
        var name = CrewRoster.NameOf(player);
        return name.Length <= 8 ? name : string.Concat(name.AsSpan(0, 7), "..");
    }

    private static bool IsTied(Vec?[] votes)
    {
        int best = 0;
        int leaders = 0;
        for (int i = 0; i < votes.Length; i++)
        {
            if (votes[i] is not { } node || IndexOfFirstVoteFor(node) != i)
            {
                continue;
            }

            int count = votes.Count(v => v == node);
            if (count > best)
            {
                best = count;
                leaders = 1;
            }
            else if (count == best)
            {
                leaders++;
            }
        }
        return leaders > 1;
    }

    private static int IndexOfFirstVoteFor(Vec node)
    {
        var votes = CoOpSession.MapVotes;
        for (int i = 0; i < votes.Length; i++)
        {
            if (votes[i] == node)
            {
                return i;
            }
        }
        return -1;
    }
}
