using System.Text;
using daisyowl.text;
using FSPRO;
using Microsoft.Xna.Framework.Input;
using Teuria.OnlineCoOp.TheClient;
using Teuria.OnlineCoOp.TheServer;

namespace Teuria.OnlineCoOp;

public sealed class CoOpLobby : Route, OnMouseDown, OnInputPhase
{
    private enum Field
    {
        None,
        Name,
        Address,
        Password,
        Chat
    }

    private static readonly UK NameFieldUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK AddressFieldUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK HostUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK JoinUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK StartUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK LeaveUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK BackUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK CopyUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK PortraitUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK ChatFieldUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK ReadyUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK ShareUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK EyeUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK PasswordFieldUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK TabUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK LobbyRowUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK RefreshUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK VisibilityUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();
    private static readonly UK InviteUK = ModEntry.Instance.Helper.Utilities.ObtainEnumCase<UK>();

    private const int MaxSharedAddresses = 4;
    private const int MaxAddressLength = 64;
    private const double PanelY = 31;
    private const double PanelHeight = 142;
    private const double LeftX = 36;
    private const double LeftWidth = 188;
    private const double RightX = 248;
    private const double RightWidth = 196;
    private const double FieldHeight = 17;
    private const double EyeWidth = 17;
    private const double EyeHeight = 18;
    private const double SlotHeight = 35;
    private const double SlotGap = 2;
    private const double ButtonsY = 177;
    private const double ChatX = LeftX;
    private const double ChatY = 200;
    private const double ChatWidth = RightX + RightWidth - LeftX;
    private const double ChatHeight = 66;
    private const double ChatInputHeight = 11;
    private const double ConnectButtonsY = PanelY + 116;
    private const double LobbyRowHeight = 15;
    private const double LobbyRefreshInterval = 20;
    private const double ButtonWidth = 61;
    private const double ButtonGap = 3;
    private const double BackButtonWidth = 126;

    private static readonly StringBuilder address = new(DefaultAddress());
    private static readonly StringBuilder name = new(CrewRoster.Settings.Name);
    private static readonly StringBuilder line = new();
    private static readonly StringBuilder chatDraft = new();
    private static readonly StringBuilder password = new();
    private static List<HostAddress> shareAddresses = [];

    private readonly Dictionary<Deck, Character> portraits = [];
    private Field editing;
    private string? error;
    private double copiedTimer;
    private int copiedShare = -1;
    private double lastLobbyRefresh = double.NegativeInfinity;

    public override bool GetShowCockpit() => false;

    public override bool CanBeDeadHere() => true;

    public override void Render(G g)
    {
        copiedTimer = Math.Max(0, copiedTimer - g.dt);
        UpdateTyping();

        g.Push(rect: new Rect(), onInputPhase: this);
        Draw.Fill(Colors.black);
        Draw.Text(Text("title"), G.screenSize.x / 2.0, 5, DB.stapler, Colors.textMain, align: TAlign.Center);

        Panel(LeftX, PanelY, LeftWidth, PanelHeight);
        Panel(RightX, PanelY, RightWidth, PanelHeight);

        TextField(g, NameFieldUK, Text("name"), name, Field.Name, LeftX + 10, PanelY + 6);

        AcceptPendingInvite();
        switch (ClientManager.Instance.Status)
        {
            case ConnectionStatus.Disconnected when SteamLobby.IsBusy:
                CenterNote(Text(SteamLobby.State == SteamLobbyState.Creating ? "creatingSteam" : "joiningSteam"));
                break;
            case ConnectionStatus.Disconnected:
                RenderConnect(g);
                break;
            case ConnectionStatus.Connecting:
                CenterNote(SteamLobby.IsActive ? Text("connectingSteam") : Text("connecting", new { Address = Shown(address.ToString()) }));
                break;
            case ConnectionStatus.Connected:
                RenderSession(g);
                break;
        }

        if (ShowsLobbyList)
        {
            RenderLobbyList(g);
        }
        else
        {
            RenderRoster(g);
        }
        RenderButtons(g);
        RenderChat(g);
        g.Pop();
    }

    public static bool IsOpen(G g) => g.state.route is NewRunOptions { subRoute: CoOpLobby };

    private static bool ShowsLobbyList =>
        CrewRoster.Settings.UseSteam && ClientManager.Instance.Status == ConnectionStatus.Disconnected && !SteamLobby.IsBusy;

    private static void CenterNote(string text)
    {
        Draw.Text(text, LeftX + LeftWidth / 2, PanelY + 70, DB.pinch, Colors.textMain, align: TAlign.Center, maxWidth: LeftWidth - 16);
    }

    private void AcceptPendingInvite()
    {
        if (SteamLobby.PendingInvite is not { } invite || ClientManager.Instance.Status != ConnectionStatus.Disconnected || SteamLobby.IsActive)
        {
            return;
        }

        StopEditing();
        CrewRoster.Settings.UseSteam = true;
        SteamLobby.Join(invite, password.ToString());
    }

    private void RenderChat(G g)
    {
        Panel(ChatX, ChatY, ChatWidth, ChatHeight);
        double inputY = ChatY + ChatHeight - ChatInputHeight - 2;
        double textX = ChatX + 6;
        double maxWidth = ChatWidth - 16;

        var lines = CrewChat.Lines;
        double bottom = inputY - 2;
        double top = ChatY + 3;
        int first = lines.Count;
        double height = 0;
        while (first > 0)
        {
            double lineHeight = Draw.Text(ChatLineText(lines[first - 1]), 0, 0, DB.pinch, maxWidth: maxWidth, dontDraw: true).h + 1;
            if (bottom - height - lineHeight < top)
            {
                break;
            }
            height += lineHeight;
            first--;
        }

        double y = bottom - height;
        for (int i = first; i < lines.Count; i++)
        {
            var entry = lines[i];
            var color = entry.IsNotice ? Colors.textFaint : CrewAssignment.ColorOf(entry.Sender);
            Draw.Rect(ChatX + 2, y + 1, 2, 5, color);
            y += Draw.Text(ChatLineText(entry), textX, y, DB.pinch, color, maxWidth: maxWidth).h + 1;
        }

        bool connected = ClientManager.Instance.IsConnected;
        var box = g.Push(ChatFieldUK, new Rect(ChatX + 3, inputY, ChatWidth - 6, ChatInputHeight), onMouseDown: connected ? this : null);
        var rect = box.rect;
        bool active = editing == Field.Chat;
        Draw.Rect(rect.x, rect.y, rect.w, rect.h, active ? Colors.black : Colors.black.fadeAlpha(0.6));
        Draw.Rect(rect.x, rect.y, 2, rect.h, connected ? CrewAssignment.ColorOf(ClientManager.Instance.PlayerIndex) : Colors.textFaint);

        if (!connected)
        {
            Draw.Text(ModEntry.Instance.Localizations.Localize(["chat", "lobbyOffline"]), rect.x + 5, rect.y + 2, DB.pinch, Colors.textFaint.fadeAlpha(0.7));
        }
        else if (chatDraft.Length == 0 && !active)
        {
            Draw.Text(ModEntry.Instance.Localizations.Localize(["chat", "lobbyPlaceholder"]), rect.x + 5, rect.y + 2, DB.pinch, Colors.textFaint.fadeAlpha(box.IsHover() ? 1.0 : 0.6));
        }
        else
        {
            line.Clear().Append(chatDraft);
            if (active && g.time % 1.0 < 0.5)
            {
                line.Append('_');
            }
            Draw.Text(line.ToString(), rect.x + 5, rect.y + 2, DB.pinch, Colors.textMain);
        }
        g.Pop();
    }

    private string ChatLineText(ChatLine entry)
    {
        if (entry.IsNotice)
        {
            return entry.Text;
        }
        return string.Concat(CrewRoster.NameOf(entry.Sender), ": ", entry.Text);
    }

    private void UpdateTyping()
    {
        TextInput.SetCapturing(this, editing != Field.None);
        if (editing != Field.None && Input.ctrl && Input.GetKeyDown(Keys.V))
        {
            Paste(editing);
        }

        if (editing == Field.Chat && !ClientManager.Instance.IsConnected)
        {
            StopEditing();
        }

        if (editing == Field.None)
        {
            if (ClientManager.Instance.IsConnected && Input.GetKeyDown(Keys.Enter))
            {
                StartEditing(Field.Chat);
            }
            return;
        }

        bool submitted = editing switch
        {
            Field.Name => TextInput.Apply(this, name, CrewRoster.MaxNameLength, CrewRoster.IsAllowedChar),
            Field.Address => TextInput.Apply(this, address, MaxAddressLength, IsAddressChar),
            Field.Password => TextInput.Apply(this, password, NetConstants.MaxPasswordLength, IsPasswordChar),
            Field.Chat => TextInput.Apply(this, chatDraft, CrewChat.MaxMessageLength, CrewChat.IsAllowedChar),
            _ => false
        };

        if (!submitted)
        {
            return;
        }

        if (editing == Field.Chat)
        {
            if (chatDraft.Length == 0)
            {
                StopEditing();
                return;
            }

            CrewChat.Send(chatDraft.ToString());
            chatDraft.Clear();
            return;
        }

        var submittedField = editing;
        StopEditing();
        if (submittedField == Field.Address && ClientManager.Instance.Status == ConnectionStatus.Disconnected)
        {
            Join();
        }
    }

    private void RenderConnect(G g)
    {
        if ((error ?? SteamLobby.Error ?? ClientManager.Instance.LastError) is { } message)
        {
            Draw.Text(message, G.screenSize.x / 2.0, 22, DB.pinch, Colors.redd, align: TAlign.Center, maxWidth: 300);
        }
        else if (editing is Field.Address or Field.Password)
        {
            Draw.Text(Text("pasteHint"), G.screenSize.x / 2.0, 22, DB.pinch, Colors.textFaint, align: TAlign.Center);
        }

        bool steam = CrewRoster.Settings.UseSteam;
        Tab(g, 0, Text("tabLan"), !steam);
        Tab(g, 1, Text(SteamLobby.IsFake ? "tabFakeSteam" : "tabSteam"), steam);

        double x = LeftX + 10;
        double y = PanelY + 54;
        double narrowWidth = LeftWidth - 23 - EyeWidth;
        double eyeX = LeftX + LeftWidth - 10 - EyeWidth;
        if (!steam)
        {
            TextField(g, AddressFieldUK, Text("address"), address, Field.Address, x, y, narrowWidth);
            EyeButton(g, eyeX, y + 8);
            TextField(g, PasswordFieldUK, Text("password"), password, Field.Password, x, y + 30, narrowWidth);
            Button(g, new Vec(LeftX + 22, ConnectButtonsY), HostUK, Text("host"));
            Button(g, new Vec(LeftX + LeftWidth - 81, ConnectButtonsY), JoinUK, Text("join"));
            return;
        }

        if (!SteamLobby.IsAvailable)
        {
            Draw.Text(ModEntry.Instance.Localizations.Localize(["lobby", "errors", "steamUnavailable"]), LeftX + LeftWidth / 2, y + 20, DB.pinch, Colors.textFaint, align: TAlign.Center, maxWidth: LeftWidth - 16);
            return;
        }

        TextField(g, PasswordFieldUK, Text("password"), password, Field.Password, x, y, narrowWidth);
        EyeButton(g, eyeX, y + 8);

        double rowY = y + 32;
        var box = g.Push(VisibilityUK, new Rect(x - 2, rowY - 2, LeftWidth - 16, 11), onMouseDown: this);
        if (box.IsHover())
        {
            Draw.Rect(x - 2, rowY - 2, LeftWidth - 16, 11, Colors.textFaint.fadeAlpha(0.15));
        }
        Draw.Text(Text("visibility"), x, rowY, DB.pinch, Colors.textFaint);
        Draw.Text(Text(CrewRoster.Settings.SteamFriendsOnly ? "visibilityFriends" : "visibilityPublic"), x + LeftWidth - 22, rowY, DB.pinch,
            box.IsHover() ? Colors.textBold : Colors.textMain, align: TAlign.Right);
        g.Pop();

        Button(g, new Vec(LeftX + 22, ConnectButtonsY), HostUK, Text("host"));
        Button(g, new Vec(LeftX + LeftWidth - 81, ConnectButtonsY), RefreshUK, Text("refresh"), inactive: SteamLobby.IsRefreshing);
    }

    private void Tab(G g, int index, string label, bool active)
    {
        double width = (LeftWidth - 20) / 2;
        double x = LeftX + 10 + index * width;
        double y = PanelY + 38;
        var box = g.Push(new UIKey(TabUK, index), new Rect(x, y, width, 12), onMouseDown: this);
        var color = active ? Colors.textBold : box.IsHover() ? Colors.textMain : Colors.textFaint;
        Draw.Rect(x, y, width, 12, active ? Colors.buttonBoxNormal.fadeAlpha(0.35) : Colors.black);
        Draw.Rect(x, y + 11, width, 1, active ? Colors.textBold : Colors.buttonBoxNormal.fadeAlpha(0.5));
        Draw.Text(label, x + width / 2, y + 3, DB.pinch, color, align: TAlign.Center);
        g.Pop();
    }

    private void RenderLobbyList(G g)
    {
        double x = RightX + 8;
        double y = PanelY + 6;
        double width = RightWidth - 16;
        Draw.Text(Text("steamLobbies"), x, y, DB.thicket, Colors.textMain);
        y += 14;

        if (!SteamLobby.IsAvailable)
        {
            return;
        }

        if (g.time - lastLobbyRefresh > LobbyRefreshInterval)
        {
            lastLobbyRefresh = g.time;
            SteamLobby.Refresh();
        }

        var lobbies = SteamLobby.Lobbies;
        if (lobbies.Count == 0)
        {
            Draw.Text(Text(SteamLobby.IsRefreshing ? "searching" : "noLobbies"), x + width / 2, y + 40, DB.pinch, Colors.textFaint, align: TAlign.Center, maxWidth: width - 8);
            return;
        }

        int rows = Math.Min(lobbies.Count, (int)((PanelY + PanelHeight - y - 4) / LobbyRowHeight));
        for (int i = 0; i < rows; i++)
        {
            var entry = lobbies[i];
            double rowY = y + i * LobbyRowHeight;
            bool full = entry.Members >= NetConstants.MaxPlayers;
            var box = g.Push(new UIKey(LobbyRowUK, i), new Rect(x, rowY, width, LobbyRowHeight - 1), onMouseDown: full ? null : this);
            bool hover = !full && box.IsHover();
            var accent = entry.IsFriend ? Colors.cheevoGold : Colors.textFaint;
            Draw.Rect(x, rowY, width, LobbyRowHeight - 1, hover ? accent.fadeAlpha(0.2) : accent.fadeAlpha(0.07));
            Draw.Rect(x, rowY, 2, LobbyRowHeight - 1, accent);

            double textX = x + 6;
            if (entry.IsFriend)
            {
                textX = Tag(Text("friendTag"), textX, rowY + 2, Colors.cheevoGold);
            }
            Draw.Text(entry.Host, textX, rowY + 4, DB.pinch, full ? Colors.textFaint : hover ? Colors.textBold : Colors.textMain, maxWidth: width - (textX - x) - 44);

            double right = x + width - 4;
            Draw.Text(Text("lobbyMembers", new { Count = entry.Members, Max = NetConstants.MaxPlayers }), right, rowY + 4, DB.pinch, full ? Colors.redd : Colors.textFaint, align: TAlign.Right);
            if (entry.Locked)
            {
                Icons.Draw(Icons.Lock, right - 34, rowY, full ? Colors.textFaint : Colors.white);
            }
            g.Pop();
        }
    }

    private void RenderSession(G g)
    {
        var client = ClientManager.Instance;
        double x = LeftX + 10;
        double y = PanelY + 42;
        bool steamHost = client.IsHost && SteamLobby.IsActive;
        var status = !client.IsHost ? Text("joined", new { Name = CrewRoster.NameOf(client.PlayerIndex) })
            : steamHost ? Text("hostingSteam")
            : Text("hosting", new { Port = ServerManager.Instance.Port });
        Icons.Draw(client.IsHost ? Icons.Outgoing : Icons.Incoming, x, y - 2);
        double statusWidth = Draw.Text(status, x + 12, y, DB.pinch, Colors.textBold).w;
        if (client.IsHost && password.Length > 0)
        {
            Icons.Draw(Icons.Lock, x + 14 + statusWidth, y - 4);
        }
        y += 13;

        y = RenderRunConfig(x, y);

        if (!client.IsHost)
        {
            var hint = CrewRoster.IsReady(client.PlayerIndex) ? "waitingForHost" : "readyHint";
            Draw.Text(Text(hint), x, y + 2, DB.pinch, Colors.textFaint, maxWidth: LeftWidth - 20);
            return;
        }

        int shownAddresses = MaxSharedAddresses;
        if (steamHost)
        {
            RenderSteamShare(g, x, y);
            y += 11;
            shownAddresses--;
        }
        else if (SteamLobby.Error is { } steamError)
        {
            Draw.Text(steamError, x, y, DB.pinch, Colors.redd, maxWidth: LeftWidth - 20);
            y += 11;
            shownAddresses--;
        }

        if (shareAddresses.Count == 0)
        {
            if (!steamHost)
            {
                Draw.Text(Text("noShareAddress"), x, y, DB.pinch, Colors.textFaint, maxWidth: LeftWidth - 20);
            }
            return;
        }

        int port = ServerManager.Instance.Port;
        double rowWidth = LeftWidth - 23 - EyeWidth;
        EyeButton(g, x + rowWidth + 3, y - 4);
        for (int i = 0; i < Math.Min(shownAddresses, shareAddresses.Count); i++)
        {
            var share = shareAddresses[i];
            var box = g.Push(new UIKey(ShareUK, i), new Rect(x - 2, y - 2, rowWidth + 2, 10), onMouseDown: this);
            bool hover = box.IsHover();
            if (hover)
            {
                Draw.Rect(x - 2, y - 2, rowWidth + 2, 10, Colors.textFaint.fadeAlpha(0.15));
            }

            var label = share.Kind switch
            {
                AddressKind.Tailscale => "shareTailscale",
                AddressKind.Vpn => "shareVpn",
                _ => "shareLan"
            };
            bool copied = copiedTimer > 0 && copiedShare == i;
            Draw.Text(Text(label), x, y, DB.pinch, Colors.textFaint);
            Draw.Text(copied ? Text("copied") : Shown($"{share.Address}:{port}"), x + rowWidth - 2, y, DB.pinch,
                copied ? Colors.healthBarHealth : hover ? Colors.textBold : share.OutboundOnly ? Colors.textFaint : Colors.textMain,
                align: TAlign.Right);
            g.Pop();
            y += 11;
        }
    }

    private void RenderSteamShare(G g, double x, double y)
    {
        double rowWidth = LeftWidth - 20;
        bool ready = SteamLobby.State == SteamLobbyState.Hosting;
        var box = g.Push(InviteUK, new Rect(x - 2, y - 2, rowWidth + 2, 10), onMouseDown: ready ? this : null);
        bool hover = ready && box.IsHover();
        if (hover)
        {
            Draw.Rect(x - 2, y - 2, rowWidth + 2, 10, Colors.textFaint.fadeAlpha(0.15));
        }

        var visibility = CrewRoster.Settings.SteamFriendsOnly ? "steamFriends" : "steamPublic";
        Draw.Text(Text(ready ? visibility : "creatingSteam"), x, y, DB.pinch, Colors.textFaint);
        if (ready)
        {
            Draw.Text(Text("inviteFriends"), x + rowWidth - 2, y, DB.pinch, hover ? Colors.textBold : Colors.textMain, align: TAlign.Right);
        }
        g.Pop();
    }

    private static double RenderRunConfig(double x, double y)
    {
        double right = x + LeftWidth - 20;
        if (!CrewAssignment.IsKnown)
        {
            Draw.Text(Text("configUnknown"), x, y, DB.pinch, Colors.textFaint);
            return y + 12;
        }

        Draw.Text(Text("ship"), x, y, DB.pinch, Colors.textFaint);
        var ship = CrewAssignment.Ship.Length == 0 ? "?" : Ship.GetName(CrewAssignment.Ship);
        Draw.Text(ship, right, y, DB.pinch, Colors.textBold, align: TAlign.Right);
        y += 10;

        var difficulty = NewRunOptions.difficulties.ElementAtOrDefault(CrewAssignment.Difficulty) ?? NewRunOptions.difficulties[0];
        Draw.Text(Text("difficulty"), x, y, DB.pinch, Colors.textFaint);
        Draw.Text(Loc.T(difficulty.locKey), right, y, DB.pinch, difficulty.color, align: TAlign.Right);
        return y + 13;
    }

    private void RenderRoster(G g)
    {
        var client = ClientManager.Instance;
        double x = RightX + 8;
        double y = PanelY + 6;
        int count = client.IsConnected ? Math.Max(1, client.LobbyPlayerCount) : 0;
        Draw.Text(Text("crew", new { Count = count, Max = NetConstants.MaxPlayers }), x, y, DB.thicket, Colors.textMain);
        y += 14;

        for (int i = 0; i < NetConstants.MaxPlayers; i++)
        {
            double slotY = y + i * (SlotHeight + SlotGap);
            bool present = client.IsConnected && CrewRoster.IsPresent(i);
            var color = CrewAssignment.ColorOf(i);
            Draw.Rect(x, slotY, RightWidth - 16, SlotHeight, present ? color.fadeAlpha(0.12) : Colors.black);
            Draw.Rect(x, slotY, 2, SlotHeight, present ? color : Colors.textFaint.fadeAlpha(0.3));

            if (!present)
            {
                Draw.Text(Text("emptySlot"), x + 8, slotY + 15, DB.pinch, Colors.textFaint.fadeAlpha(0.6));
                continue;
            }

            Draw.Text(CrewRoster.NameOf(i), x + 8, slotY + 6, DB.pinch, color);
            if (i == NetConstants.HostIndex)
            {
                Tag(Text("hostTag"), x + 8, slotY + 18, Colors.cheevoGold);
            }
            else
            {
                bool isReady = CrewRoster.IsReady(i);
                Tag(Text(isReady ? "readyTag" : "notReadyTag"), x + 8, slotY + 18, isReady ? Colors.healthBarHealth : Colors.textFaint);
            }

            RenderPortraits(g, CrewAssignment.DecksOf(i), x + RightWidth - 18, slotY + 1, client.IsHost);
        }

        if (client.IsHost && CrewAssignment.PresentPlayers.Count > 1)
        {
            Draw.Text(Text("reassignHint"), RightX + RightWidth / 2, PanelY + PanelHeight - 11, DB.pinch, Colors.textFaint, align: TAlign.Center);
        }
    }

    private void RenderPortraits(G g, List<Deck> decks, double right, double y, bool clickable)
    {
        const int PortraitWidth = 35;
        for (int i = 0; i < decks.Count; i++)
        {
            var deck = decks[i];
            if (!portraits.TryGetValue(deck, out var character))
            {
                character = new Character { type = deck.Key(), deckType = deck };
                portraits[deck] = character;
            }
            int px = (int)(right - (decks.Count - i) * (PortraitWidth + 1));
            if (clickable)
            {
                character.Render(g, px, (int)y, mini: true, showDialogue: false, onMouseDown: this, overrideKey: new UIKey(PortraitUK, (int)deck));
            }
            else
            {
                character.Render(g, px, (int)y, mini: true, showDialogue: false);
            }
        }
    }

    private void RenderButtons(G g)
    {
        var client = ClientManager.Instance;
        double cx = G.screenSize.x / 2.0;
        const double Y = ButtonsY;

        if (client.IsHost)
        {
            var runConfig = g.state.runConfig;
            bool configValid = runConfig.IsValid(g);
            bool enoughPlayers = client.LobbyPlayerCount >= 2;
            bool everyoneCrewed = CrewAssignment.EveryoneHasCrew();
            string? blocker = !configValid ? "needCrew"
                : !enoughPlayers ? "needPlayers"
                : !everyoneCrewed ? "needAssignment"
                : !CrewRoster.EveryoneReady() ? "needReady"
                : null;
            if (blocker is not null)
            {
                Draw.Text(Text(blocker), cx, 22, DB.pinch, Colors.textFaint, align: TAlign.Center, maxWidth: 300);
            }

            bool canStart = blocker is null;
            var startColor = canStart ? Colors.buttonNewRunShiny : Colors.buttonInactive;
            double x = RowStart(cx, 3);
            SharedArt.ButtonText(g, new Vec(x, Y), StartUK, Text("start"), startColor, startColor, inactive: !canStart, onMouseDown: this);
            x += ButtonWidth + ButtonGap;
            Button(g, new Vec(x, Y), LeaveUK, Text("leave"));
            x += ButtonWidth + ButtonGap;
            if (SteamLobby.IsActive)
            {
                Button(g, new Vec(x, Y), InviteUK, Text("invite"), inactive: SteamLobby.State != SteamLobbyState.Hosting);
            }
            else
            {
                Button(g, new Vec(x, Y), CopyUK, Text(copiedTimer > 0 && copiedShare == 0 ? "copied" : "copy"), inactive: shareAddresses.Count == 0);
            }
            BackButton(g, x + ButtonWidth + ButtonGap, Y);
            return;
        }

        if (client.IsConnected)
        {
            double x = RowStart(cx, 2);
            bool isReady = CrewRoster.IsReady(client.PlayerIndex);
            var readyColor = isReady ? Colors.buttonBoxNormal : Colors.buttonNewRunShiny;
            SharedArt.ButtonText(g, new Vec(x, Y), ReadyUK, Text(isReady ? "unready" : "ready"), readyColor, readyColor, onMouseDown: this);
            x += ButtonWidth + ButtonGap;
            Button(g, new Vec(x, Y), LeaveUK, Text("leave"));
            BackButton(g, x + ButtonWidth + ButtonGap, Y);
            return;
        }

        if (client.Status != ConnectionStatus.Disconnected || SteamLobby.IsBusy)
        {
            double x = RowStart(cx, 1);
            Button(g, new Vec(x, Y), LeaveUK, Text("cancel"));
            BackButton(g, x + ButtonWidth + ButtonGap, Y);
            return;
        }

        BackButton(g, RowStart(cx, 0), Y);
    }

    private static double RowStart(double cx, int regularButtons) =>
        Math.Round(cx - (regularButtons * (ButtonWidth + ButtonGap) + BackButtonWidth) / 2);

    private void BackButton(G g, double x, double y)
    {
        WideButton.Render(g, new Vec(x, y), BackUK, Text("back"), BackButtonWidth, this);
    }

    private void TextField(G g, UK key, string label, StringBuilder text, Field field, double x, double y, double width = LeftWidth - 20)
    {
        Draw.Text(label, x, y, DB.pinch, Colors.textFaint);
        var box = g.Push(key, new Rect(x, y + 9, width, FieldHeight), onMouseDown: this);
        var rect = box.rect;
        bool active = editing == field;
        var border = active ? Colors.textBold : box.IsHover() ? Colors.textMain : Colors.buttonBoxNormal;
        Draw.Rect(rect.x - 1, rect.y - 1, rect.w + 2, rect.h + 2, border);
        Draw.Rect(rect.x, rect.y, rect.w, rect.h, Colors.black);

        line.Clear();
        if (field == Field.Password && !CrewRoster.Settings.ShowAddresses)
        {
            line.Append('*', text.Length);
        }
        else if (field == Field.Address && !active)
        {
            line.Append(Shown(text.ToString()));
        }
        else
        {
            line.Append(text);
        }
        if (active && g.time % 1.0 < 0.5)
        {
            line.Append('_');
        }

        if (line.Length == 0 && field is Field.Name or Field.Password)
        {
            Draw.Text(Text(field == Field.Name ? "namePlaceholder" : "passwordPlaceholder"), rect.x + 4, rect.y + 5, DB.pinch, Colors.textFaint.fadeAlpha(0.6));
        }
        else
        {
            Draw.Text(line.ToString(), rect.x + 4, rect.y + 5, DB.pinch, Colors.textMain);
        }
        g.Pop();
    }

    private static void Panel(double x, double y, double width, double height)
    {
        Draw.Rect(x - 1, y - 1, width + 2, height + 2, Colors.buttonBoxNormal.fadeAlpha(0.5));
        Draw.Rect(x, y, width, height, new Color(0.04, 0.05, 0.09));
    }

    private static double Tag(string text, double x, double y, Color color)
    {
        double width = Draw.Text(text, 0, 0, DB.pinch, dontDraw: true).w + 6;
        Draw.Rect(x, y, width, 9, color.fadeAlpha(0.25));
        Draw.Text(text, x + 3, y + 1, DB.pinch, color);
        return x + width + 3;
    }

    public void OnMouseDown(G g, Box b)
    {
        if (b.key == NameFieldUK)
        {
            StartEditing(Field.Name);
            return;
        }

        if (b.key == AddressFieldUK)
        {
            StartEditing(Field.Address);
            return;
        }

        if (b.key == ChatFieldUK)
        {
            StartEditing(Field.Chat);
            return;
        }

        if (b.key == PasswordFieldUK)
        {
            StartEditing(Field.Password);
            return;
        }

        if (b.key is { } key && key.k == PortraitUK)
        {
            if (ClientManager.Instance.IsHost)
            {
                Audio.Play(Event.Click);
                CrewAssignment.Cycle((Deck)key.v);
            }
            return;
        }

        StopEditing();
        Audio.Play(Event.Click);

        if (b.key == HostUK)
        {
            Host();
        }
        else if (b.key == JoinUK)
        {
            Join();
        }
        else if (b.key == StartUK)
        {
            StartRun(g);
        }
        else if (b.key == ReadyUK)
        {
            CrewRoster.SendReady(!CrewRoster.IsReady(ClientManager.Instance.PlayerIndex));
        }
        else if (b.key == LeaveUK)
        {
            Leave();
        }
        else if (b.key == BackUK)
        {
            Close(g);
        }
        else if (b.key == EyeUK)
        {
            CrewRoster.Settings.ShowAddresses = !CrewRoster.Settings.ShowAddresses;
            CrewRoster.SaveSettings();
        }
        else if (b.key == CopyUK)
        {
            CopyShare(0);
        }
        else if (b.key == InviteUK)
        {
            SteamLobby.InviteFriends();
        }
        else if (b.key == RefreshUK)
        {
            lastLobbyRefresh = g.time;
            SteamLobby.Refresh();
        }
        else if (b.key == VisibilityUK)
        {
            CrewRoster.Settings.SteamFriendsOnly = !CrewRoster.Settings.SteamFriendsOnly;
            CrewRoster.SaveSettings();
        }
        else if (b.key is { } tabKey && tabKey.k == TabUK)
        {
            CrewRoster.Settings.UseSteam = tabKey.v == 1;
            CrewRoster.SaveSettings();
            error = null;
            SteamLobby.ClearError();
        }
        else if (b.key is { } rowKey && rowKey.k == LobbyRowUK && rowKey.v < SteamLobby.Lobbies.Count)
        {
            error = null;
            SteamLobby.Join(SteamLobby.Lobbies[rowKey.v].Id, password.ToString());
        }
        else if (b.key is { } shareKey && shareKey.k == ShareUK)
        {
            CopyShare(shareKey.v);
        }
    }

    public void OnInputPhase(G g, Box b)
    {
        if (!Input.GetGpDown(Btn.B) && !Input.GetKeyDown(Keys.Escape))
        {
            return;
        }

        if (editing != Field.None)
        {
            StopEditing();
        }
        else
        {
            Close(g);
        }
    }

    private void StartEditing(Field field)
    {
        if (editing == Field.Name && field != Field.Name)
        {
            CommitName();
        }
        editing = field;
        error = null;
    }

    private void StopEditing()
    {
        if (editing == Field.Name)
        {
            CommitName();
        }
        else if (editing == Field.Address)
        {
            CrewRoster.Settings.Address = address.ToString();
            CrewRoster.SaveSettings();
        }

        editing = Field.None;
        TextInput.SetCapturing(this, false);
    }

    private static void CommitName()
    {
        var sanitized = CrewRoster.Sanitize(name.ToString());
        name.Clear().Append(sanitized);
        if (sanitized == CrewRoster.Settings.Name)
        {
            return;
        }

        CrewRoster.Settings.Name = sanitized;
        CrewRoster.SaveSettings();
        CrewRoster.SendLocalName();
    }

    private void Host()
    {
        bool steam = CrewRoster.Settings.UseSteam;
        int port = NetConstants.DefaultPort;
        if (!steam && !TryParseAddress(out _, out port))
        {
            return;
        }

        error = null;
        SteamLobby.ClearError();
        string roomPassword = password.ToString();
        if (!ServerManager.Instance.Start(port, roomPassword) && !(steam && ServerManager.Instance.Start(0, roomPassword)))
        {
            error = Text("hostFailed", new { Port = port });
            return;
        }

        port = ServerManager.Instance.Port;
        shareAddresses = HostAddresses.Find();
        ClientManager.Instance.Connect("127.0.0.1", port, roomPassword);
        if (steam)
        {
            SteamLobby.Host(port, CrewRoster.Sanitize(name.ToString()), roomPassword.Length > 0, CrewRoster.Settings.SteamFriendsOnly);
        }
    }

    private void Join()
    {
        if (TryParseAddress(out string host, out int port))
        {
            CrewRoster.Settings.Address = address.ToString();
            CrewRoster.SaveSettings();
            ClientManager.Instance.Connect(host, port, password.ToString());
        }
    }

    private static void StartRun(G g)
    {
        var client = ClientManager.Instance;
        var runConfig = g.state.runConfig;
        if (!client.IsHost || client.LobbyPlayerCount < 2 || !runConfig.IsValid(g))
        {
            return;
        }

        CrewAssignment.UpdateAsHost(g.state);
        if (!CrewAssignment.EveryoneHasCrew() || !CrewRoster.EveryoneReady())
        {
            return;
        }

        var writer = client.Begin(PacketType.StartRun);
        writer.Put((uint)Mutil.NextRandInt());
        CrewAssignment.Write(writer);
        HostProgress.Write(writer, g.state);
        client.Send(writer);
    }

    private void EyeButton(G g, double x, double y)
    {
        var box = g.Push(EyeUK, new Rect(x, y, EyeWidth, EyeHeight), onMouseDown: this);
        bool shown = CrewRoster.Settings.ShowAddresses;
        bool pressed = box.IsHover() && Input.mouseLeft;
        var sprite = shown
            ? pressed ? Icons.EyeOpenPressed : Icons.EyeOpen
            : pressed ? Icons.EyeClosedPressed : Icons.EyeClosed;
        Icons.Draw(sprite, box.rect.x, box.rect.y, box.IsHover() ? Colors.white : Colors.white.fadeAlpha(0.8));
        g.Pop();
    }

    private static string Shown(string text)
    {
        if (CrewRoster.Settings.ShowAddresses)
        {
            return text;
        }

        int portStart = text.LastIndexOf(':');
        var masked = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            masked.Append(portStart >= 0 && i >= portStart || c == '.' ? c : '*');
        }
        return masked.ToString();
    }

    private void CopyShare(int index)
    {
        if (index < shareAddresses.Count && Clipboard.Set($"{shareAddresses[index].Address}:{ServerManager.Instance.Port}"))
        {
            copiedShare = index;
            copiedTimer = 1.5;
        }
    }

    private static void Leave()
    {
        ServerManager.Instance.Stop();
        ClientManager.Instance.Disconnect();
    }

    private void Close(G g)
    {
        StopEditing();
        if (ClientManager.Instance.Status == ConnectionStatus.Connecting || SteamLobby.IsBusy)
        {
            Leave();
        }
        g.CloseRoute(this);
    }

    private bool TryParseAddress(out string host, out int port)
    {
        error = null;
        var text = address.ToString().Trim();
        int colon = text.LastIndexOf(':');
        host = colon < 0 ? text : text[..colon];
        port = NetConstants.DefaultPort;

        if (host.Length == 0 || (colon >= 0 && (!int.TryParse(text[(colon + 1)..], out port) || port is <= 0 or > ushort.MaxValue)))
        {
            error = Text("invalidAddress");
            return false;
        }

        return true;
    }

    private static void Paste(Field field)
    {
        if (Clipboard.Get() is not { } pasted)
        {
            return;
        }

        var (target, max, accept) = field switch
        {
            Field.Name => (name, CrewRoster.MaxNameLength, (Func<char, bool>)CrewRoster.IsAllowedChar),
            Field.Chat => (chatDraft, CrewChat.MaxMessageLength, CrewChat.IsAllowedChar),
            Field.Password => (password, NetConstants.MaxPasswordLength, IsPasswordChar),
            _ => (address, MaxAddressLength, IsAddressChar)
        };

        if (field == Field.Address)
        {
            target.Clear();
        }

        foreach (char c in pasted.AsSpan().Trim())
        {
            if (target.Length < max && accept(c))
            {
                target.Append(c);
            }
        }
    }

    private static string DefaultAddress()
    {
        var saved = CrewRoster.Settings.Address;
        return saved.Length > 0 ? saved : $"127.0.0.1:{NetConstants.DefaultPort}";
    }

    private static bool IsAddressChar(char c) => char.IsLetterOrDigit(c) || c is '.' or ':' or '-';

    private static bool IsPasswordChar(char c) => c is > ' ' and < (char)127;

    private void Button(G g, Vec position, UK key, string text, bool inactive = false)
    {
        SharedArt.ButtonText(g, position, key, text, inactive: inactive, onMouseDown: this);
    }

    private static string Text(string key, object? tokens = null)
    {
        return ModEntry.Instance.Localizations.Localize(["lobby", key], tokens);
    }
}
