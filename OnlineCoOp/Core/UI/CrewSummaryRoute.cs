using daisyowl.text;
using FSPRO;
using Microsoft.Xna.Framework.Input;

namespace Teuria.OnlineCoOp;

public sealed class CrewSummaryRoute(RunSummaryRoute summaryRoute) : Route, OnMouseDown, OnInputPhase
{
    public RunSummaryRoute Summary => summaryRoute;

    private static readonly UK DoneUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK TipUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK ShareUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();

    private const double ShareNoticeDuration = 4;

    private const double TipMaxWidth = 140;

    private const double CountUpDuration = 1.2;
    private const double CardX = 8;
    private const double CardY = 27;
    private const double CardWidth = 96;
    private const double CardHeight = 145;
    private const double CardGap = 4;
    private const double WindowX = 4;
    private const double WindowY = 16;
    private const double WindowWidth = 88;
    private const double WindowHeight = 125;
    private const double SourcesX = 310;
    private const double SourcesWidth = 162;
    private const double GivenY = 188;
    private const double GivenHeight = 48;
    private const int SourcesPerPlayer = 2;

    private static readonly (StatKind Kind, Spr? Icon)[] GivenCategories =
    [
        (StatKind.Shield, Icons.Shield),
        (StatKind.Healing, Icons.Heal),
        (StatKind.Energy, Icons.Energy),
        (StatKind.Buffs, Icons.Buff),
        (StatKind.Debuffs, Icons.Debuff)
    ];

    private static readonly (StatKind Kind, string Role)[] Roles =
    [
        (StatKind.Damage, "heavyHitter"),
        (StatKind.Shield, "protector"),
        (StatKind.Healing, "medic"),
        (StatKind.Buffs, "enabler"),
        (StatKind.Energy, "engineer"),
        (StatKind.Debuffs, "disruptor")
    ];

    private readonly RunSummary summary = summaryRoute.runSummary;
    private readonly PlayerStats[] players = CrewStats.Players;
    private readonly int[] ranking = RankByDamage(CrewStats.Players, CrewStats.Participants);
    private readonly Dictionary<Deck, Character> portraits = [];
    private double age;
    private bool leaving;
    private int tipId;
    private string? hoveredTip;
    private Rect hoveredRect;
    private bool capturing;
    private bool captureQueued;
    private string shareFile = "";
    private bool shareCopied;
    private string? shareNotice;
    private double shareNoticeTimer;

    public override bool GetShowCockpit() => false;

    public override bool GetShowCornerMenu() => false;

    public override bool CanBeDeadHere() => true;

    public override MusicState? GetMusic(G g) => Music.@void;

    public override void Render(G g)
    {
        age += g.dt;
        BGVault.DrawVaultBg(g, default, 1.0, cobaltExploded: true);
        Draw.Fill(Colors.black.fadeAlpha(0.82));

        tipId = 0;
        hoveredTip = null;
        g.Push(rect: new Rect(), onInputPhase: this);
        RenderHeader(g);
        for (int i = 0; i < ranking.Length; i++)
        {
            RenderPlayerCard(g, ranking[i], i, CardX + i * (CardWidth + CardGap));
        }
        RenderTopSources();
        RenderGiven(g);
        RenderFooter(g);
        g.Pop();
        RenderTooltip();
    }

    private void Tip(G g, Rect rect, Func<string> text)
    {
        var box = g.Push(new UIKey(TipUK, tipId++), rect);
        if (box.IsHover())
        {
            hoveredTip = text();
            hoveredRect = box.rect;
        }
        g.Pop();
    }

    private void RenderTooltip()
    {
        if (capturing || hoveredTip is not { } tip)
        {
            return;
        }

        var size = Draw.Text(tip, 0, 0, DB.pinch, maxWidth: TipMaxWidth, dontDraw: true);
        double width = size.w + 8;
        double height = size.h + 6;
        double x = hoveredRect.x2 + 4;
        if (x + width > G.screenSize.x - 2)
        {
            x = hoveredRect.x - width - 4;
        }
        double y = Math.Clamp(hoveredRect.y - 2, 2, G.screenSize.y - height - 2);

        Draw.Rect(x - 1, y - 1, width + 2, height + 2, Colors.textFaint.fadeAlpha(0.6));
        Draw.Rect(x, y, width, height, Colors.black.fadeAlpha(0.96));
        Draw.Text(tip, x + 4, y + 3, DB.pinch, Colors.textMain, maxWidth: TipMaxWidth);
    }

    private void RenderHeader(G g)
    {
        var result = summary.won ? Text("victory") : Text("defeat");
        var resultColor = summary.won ? "cheevoGold" : "downside";
        Draw.Text($"{Text("title")}  <c={resultColor}>{result}</c>", 10, 6, DB.stapler, Colors.textMain);

        double x = 472;
        x = RightStat(g, x, 11, RunSummaryRoute.SecondsToTime(summary.duration), null, "time");
        x = RightStat(g, x, 11, Format(CrewStats.Total(StatKind.Damage)), Icons.Attack, "crewDamage");
        x = RightStat(g, x, 11, summary.hullDamageTaken.ToString(), Icons.Hurt, "hullLost");
        RightStat(g, x, 11, summary.combatTurns.ToString(), Icons.EndTurn, "turns");
    }

    private double RightStat(G g, double right, double y, string value, Spr? icon, string tipKey)
    {
        var width = Draw.Text(value, 0, 0, DB.pinch, dontDraw: true).w;
        double x = right - width;
        Draw.Text(value, x, y, DB.pinch, Colors.textBold);
        if (icon is not null)
        {
            x -= 11;
            Icons.Draw(icon, x, y - 2);
        }
        Tip(g, new Rect(x, y - 2, right - x, 10), () => TipText(tipKey));
        return x - 10;
    }

    private Color ColorOf(int index)
    {
        var crew = players[index].Crew;
        return crew.Count > 0 && DB.decks.TryGetValue(crew[0], out var deck) ? deck.color : CrewRoster.ColorOf(index);
    }

    private void RenderPlayerCard(G g, int index, int rank, double x)
    {
        var stats = players[index];
        var color = ColorOf(index);
        var accent = rank == 0 ? Colors.cheevoGold : color;
        var rankColor = Color.Lerp(accent, Colors.white, 0.6);
        double y = CardY;
        double windowCenter = x + WindowX + WindowWidth / 2;

        Draw.Rect(x + WindowX, y + WindowY, WindowWidth, WindowHeight, Colors.black.fadeAlpha(0.92));
        Draw.Sprite(ModEntry.Instance.PlayerCardSprite, x - 1, y - 1, color: color);
        Draw.Sprite(ModEntry.Instance.PlayerCardGrilleSprite, x + 90, y, color: Color.Lerp(color, Colors.white, 0.5));

        Draw.Text(Fit(stats.Name, 78), x + 8, y + 4, DB.pinch, Colors.textBold, outline: Colors.black);
        BigNumbers.Render(rank + 1, x + 7, y + 18, rankColor);

        RenderCrew(g, stats.Crew, windowCenter, y + 30, WindowWidth - 2);

        string roleKey = RoleOf(index);
        var role = Text(["roles", roleKey]);
        double roleWidth = Math.Min(Draw.Text(role, 0, 0, DB.pinch, dontDraw: true).w + 8, WindowWidth);
        var roleRect = new Rect(windowCenter - roleWidth / 2, y + 58, roleWidth, 10);
        Draw.Rect(roleRect.x, roleRect.y, roleRect.w, roleRect.h, color.gain(0.35));
        Draw.Text(role, windowCenter, y + 60, DB.pinch, Colors.textBold, align: TAlign.Center);
        Tip(g, roleRect, () => TipText(["roles", roleKey]));

        int damage = CountUp(stats[StatKind.Damage]);
        Draw.Text(damage.ToString(), windowCenter, y + 69, DB.stapler, Colors.textBold, align: TAlign.Center);
        Draw.Text(Text("damageDealt"), windowCenter, y + 85, DB.pinch, Colors.textFaint, align: TAlign.Center);
        Tip(g, new Rect(x + 8, y + 68, CardWidth - 16, 24), () => TipText("damage", new
        {
            Damage = Format(stats[StatKind.Damage]),
            Midrow = Format(stats.MidrowDamage),
            Best = Format(stats.BiggestHit)
        }));

        double left = x + 8;
        double right = x + 50;
        int totalDamage = CrewStats.Total(StatKind.Damage);
        int share = totalDamage == 0 ? 0 : (int)Math.Round(100.0 * stats[StatKind.Damage] / totalDamage);
        IconValue(g, Icons.Attack, $"{share}%", left, y + 94, Colors.textMain, () => TipText("share", new { Share = share }));
        IconValue(g, Icons.Shield, Format(CountUp(stats[StatKind.Shield])), right, y + 94, Colors.textMain, () => AmountTip("shield", stats[StatKind.Shield]));

        Draw.Rect(x + WindowX + 2, y + 103, WindowWidth - 4, 1, color.fadeAlpha(0.4));

        IconValue(g, Icons.Heal, Format(stats[StatKind.Healing]), left, y + 106, Colors.textFaint, () => AmountTip("healing", stats[StatKind.Healing]));
        IconValue(g, Icons.Energy, Format(stats[StatKind.Energy]), right, y + 106, Colors.textFaint, () => AmountTip("energy", stats[StatKind.Energy]));
        IconValue(g, Icons.Buff, Format(stats[StatKind.Buffs]), left, y + 115, Colors.textFaint, () => AmountTip("buffs", stats[StatKind.Buffs]));
        IconValue(g, Icons.Debuff, Format(stats[StatKind.Debuffs]), right, y + 115, Colors.textFaint, () => AmountTip("debuffs", stats[StatKind.Debuffs]));
        IconValue(g, Icons.Drone, Format(stats.MidrowLaunched), left, y + 124, Colors.textFaint, () => TipText("launched", new { Amount = Format(stats.MidrowLaunched), Damage = Format(stats.MidrowDamage) }));
        IconValue(g, Icons.Mine, Format(stats.MidrowCleared), right, y + 124, Colors.textFaint, () => AmountTip("cleared", stats.MidrowCleared));
        IconValue(g, Icons.Cards, Format(stats.CardsPlayed), left, y + 133, Colors.textFaint, () => AmountTip("cards", stats.CardsPlayed));
        IconValue(g, Icons.FinalBlow, Format(stats.FinalBlows), right, y + 133, Colors.textFaint, () => AmountTip("finalBlows", stats.FinalBlows));
    }

    private void RenderCrew(G g, List<Deck> crew, double centerX, double y, double maxWidth)
    {
        const int PortraitWidth = 35;
        double step = crew.Count <= 1 ? 0 : Math.Min(PortraitWidth + 2, (maxWidth - PortraitWidth) / (crew.Count - 1));
        double start = centerX - (step * (crew.Count - 1) + PortraitWidth) / 2.0;
        for (int i = 0; i < crew.Count; i++)
        {
            var deck = crew[i];
            if (!portraits.TryGetValue(deck, out var character))
            {
                character = new Character { type = deck.Key(), deckType = deck };
                portraits[deck] = character;
            }
            int px = (int)(start + i * step);
            character.Render(g, px, (int)y, mini: true, showDialogue: false, showTooltips: false);
            double tipWidth = i == crew.Count - 1 ? PortraitWidth : Math.Min(PortraitWidth, step);
            Tip(g, new Rect(px, y, tipWidth, 33), () => Character.GetDisplayName(deck, g.state));
        }
    }

    private void RenderTopSources()
    {
        double x = SourcesX;
        double y = CardY;
        Icons.Draw(Icons.Attack, x, y - 2);
        Draw.Text(Text("topSources"), x + 12, y, DB.thicket, Colors.textMain);
        y += 14;

        foreach (int index in ranking)
        {
            var stats = players[index];
            var color = ColorOf(index);
            Draw.Rect(x, y, 2, 10 + SourcesPerPlayer * 14, color);
            Draw.Text(Fit(stats.Name, 90), x + 6, y + 1, DB.pinch, color);
            var hitLabel = Text("biggestHit", new { Amount = Format(stats.BiggestHit) });
            Draw.Text(hitLabel, x + SourcesWidth, y + 1, DB.pinch, Colors.textFaint, align: TAlign.Right);
            y += 11;

            var sources = stats.Sources.Values.OrderByDescending(s => s.Damage).Take(SourcesPerPlayer).ToList();
            int best = sources.Count > 0 ? sources[0].Damage : 1;
            for (int i = 0; i < SourcesPerPlayer; i++)
            {
                if (i < sources.Count)
                {
                    var source = sources[i];
                    var name = source.Name.Length == 0 ? Text("otherSource") : source.Name;
                    var deckColor = source.Name.Length > 0 && DB.decks.TryGetValue(source.Deck, out var def) ? def.color : Colors.textMain;
                    Draw.Text(Fit(name, SourcesWidth - 40), x + 6, y, DB.pinch, deckColor);
                    Draw.Text(Format(source.Damage), x + SourcesWidth, y, DB.pinch, Colors.textBold, align: TAlign.Right);
                    Bar(x + 6, y + 9, SourcesWidth - 6, (double)source.Damage / best, color);
                }
                else if (i == 0)
                {
                    Draw.Text(Text("noDamage"), x + 6, y, DB.pinch, Colors.textFaint);
                }
                y += 14;
            }
            y += 4;
        }
    }

    private void RenderGiven(G g)
    {
        Icons.Draw(Icons.Heal, 10, GivenY - 14);
        Draw.Text(Text("givenTitle"), 22, GivenY - 12, DB.thicket, Colors.textMain);

        const double BoxWidth = 90;
        const double Gap = 3;
        for (int c = 0; c < GivenCategories.Length; c++)
        {
            var (kind, icon) = GivenCategories[c];
            double x = 8 + c * (BoxWidth + Gap);
            Draw.Rect(x, GivenY, BoxWidth, GivenHeight, Colors.black.fadeAlpha(0.9));
            Draw.Rect(x, GivenY, BoxWidth, 1, Colors.textFaint.fadeAlpha(0.4));
            Icons.Draw(icon, x + 3, GivenY + 2);
            Draw.Text(Text(["given", kind.ToString()]), x + 14, GivenY + 4, DB.pinch, Colors.textBold);
            var givenKind = kind;
            Tip(g, new Rect(x, GivenY, BoxWidth, 13), () => TipText(["given", givenKind.ToString()]));

            int total = CrewStats.Total(kind);
            Draw.Text(Format(total), x + BoxWidth - 3, GivenY + 4, DB.pinch, Colors.textFaint, align: TAlign.Right);

            int best = 1;
            foreach (var player in players)
            {
                best = Math.Max(best, player[kind]);
            }

            double y = GivenY + 16;
            foreach (int index in ranking.OrderByDescending(i => players[i][kind]))
            {
                var color = ColorOf(index);
                int value = players[index][kind];
                Draw.Text(Fit(players[index].Name, 36), x + 4, y, DB.pinch, color);
                Bar(x + 42, y + 3, 26, (double)value / best, color);
                Draw.Text(Format(value), x + BoxWidth - 3, y, DB.pinch, Colors.textMain, align: TAlign.Right);
                y += 11;
            }
        }
    }

    private void RenderFooter(G g)
    {
        var footer = Text("footer", new { Seed = summary.seed, Players = ranking.Length, Ship = Ship.GetName(summary.ship) });
        Draw.Text(footer, 10, 256, DB.pinch, Colors.textFaint);
        shareNoticeTimer = Math.Max(0, shareNoticeTimer - g.dt);
        if (capturing)
        {
            if (!captureQueued)
            {
                captureQueued = true;
                SummaryShare.CaptureAfterFrame(shareFile, OnCaptured);
            }
            return;
        }

        if (shareNoticeTimer > 0 && shareNotice is not null)
        {
            Draw.Text(shareNotice, 345, 236, DB.pinch, Colors.textMain, align: TAlign.Right, outline: Colors.black);
        }
        SharedArt.ButtonText(g, new Vec(349, 244), ShareUK, Text("share"), onMouseDown: this);
        SharedArt.ButtonText(g, new Vec(413, 244), DoneUK, Text("done"), onMouseDown: this, autoFocus: true);
    }

    private void Share()
    {
        if (capturing)
        {
            return;
        }

        shareCopied = Clipboard.Set(ShareText());
        shareFile = Path.Combine(SummaryShare.Folder, $"who-carried-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        capturing = true;
        captureQueued = false;
    }

    private void OnCaptured(bool saved)
    {
        capturing = false;
        shareNoticeTimer = ShareNoticeDuration;
        string name = Path.GetFileName(shareFile);
        shareNotice = (saved, shareCopied) switch
        {
            (true, true) => Text("shareDone", new { File = name }),
            (true, false) => Text("shareSaved", new { File = name }),
            (false, true) => Text("shareCopied"),
            _ => Text("shareFailed")
        };
    }

    private string ShareText()
    {
        var text = new System.Text.StringBuilder();
        text.Append(Text("title")).Append(" - ").AppendLine(summary.won ? Text("victory") : Text("defeat"));
        for (int i = 0; i < ranking.Length; i++)
        {
            int index = ranking[i];
            text.Append(i + 1).Append(". ").Append(players[index].Name)
                .Append(" - ").Append(Text(["roles", RoleOf(index)]))
                .Append(" - ").Append(Format(players[index][StatKind.Damage])).Append(' ').AppendLine(Text("shareDamage"));
        }
        text.Append(Text("footer", new { Seed = summary.seed, Players = ranking.Length, Ship = Ship.GetName(summary.ship) }));
        return text.ToString();
    }

    private void IconValue(G g, Spr? icon, string value, double x, double y, Color color, Func<string> tip)
    {
        Icons.Draw(icon, x, y - 2);
        var width = Draw.Text(value, x + 11, y, DB.pinch, color).w;
        Tip(g, new Rect(x, y - 2, 11 + width, 10), tip);
    }

    private static string AmountTip(string key, int amount) => TipText(key, new { Amount = Format(amount) });

    private static string TipText(string key, object? tokens = null) => TipText([key], tokens);

    private static string TipText(IReadOnlyList<string> key, object? tokens = null) => Text(["tips", .. key], tokens);

    private static void Bar(double x, double y, double width, double fill, Color color)
    {
        Draw.Rect(x, y, width, 2, Colors.textFaint.fadeAlpha(0.2));
        double filled = Math.Round(width * Math.Clamp(fill, 0, 1));
        if (filled > 0)
        {
            Draw.Rect(x, y, filled, 2, color);
        }
    }

    private int CountUp(int value)
    {
        double t = Math.Clamp(age / CountUpDuration, 0, 1);
        double eased = 1 - Math.Pow(1 - t, 3);
        return (int)Math.Round(value * eased);
    }

    private string RoleOf(int index)
    {
        string role = "passenger";
        double bestShare = 0;
        foreach (var (kind, key) in Roles)
        {
            int total = CrewStats.Total(kind);
            if (total == 0)
            {
                continue;
            }

            double share = (double)players[index][kind] / total;
            if (share > bestShare + 0.0001)
            {
                bestShare = share;
                role = key;
            }
        }
        return role;
    }

    private static int[] RankByDamage(PlayerStats[] players, int[] participants)
    {
        return participants.OrderByDescending(i => players[i][StatKind.Damage]).ThenBy(i => i).ToArray();
    }

    private static string Fit(string text, double maxWidth)
    {
        if (Draw.Text(text, 0, 0, DB.pinch, dontDraw: true).w <= maxWidth)
        {
            return text;
        }

        for (int length = text.Length - 1; length > 0; length--)
        {
            var candidate = string.Concat(text.AsSpan(0, length), "..");
            if (Draw.Text(candidate, 0, 0, DB.pinch, dontDraw: true).w <= maxWidth)
            {
                return candidate;
            }
        }
        return "..";
    }

    private static string Format(int value) => value.ToString("N0");

    public void OnMouseDown(G g, Box b)
    {
        if (b.key == DoneUK)
        {
            Leave(g);
        }
        else if (b.key == ShareUK)
        {
            Audio.Play(Event.Click);
            Share();
        }
    }

    public void OnInputPhase(G g, Box b)
    {
        if (Input.GetKeyDown(Keys.Escape) || Input.GetGpDown(Btn.B))
        {
            Leave(g);
        }
    }

    private void Leave(G g)
    {
        if (leaving)
        {
            return;
        }

        leaving = true;
        Audio.Play(Event.Click);
        g.state.route = summaryRoute;
        g.CloseRoute(summaryRoute);
    }

    private static string Text(string key, object? tokens = null) => Text([key], tokens);

    private static string Text(IReadOnlyList<string> key, object? tokens = null)
    {
        return ModEntry.Instance.Localizations.Localize(["summary", .. key], tokens);
    }
}
