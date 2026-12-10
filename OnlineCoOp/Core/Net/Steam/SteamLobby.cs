using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public enum SteamLobbyState
{
    None,
    Creating,
    Hosting,
    Joining,
    Joined
}

public readonly record struct SteamLobbyEntry(ulong Id, string Host, int Members, bool Locked, bool IsFriend);

public static class SteamLobby
{
    private const int MaxListed = 20;
    private const long PendingSessionTimeoutMs = 10000;
    private const string VersionKey = "coop";
    private const string HostKey = "host";
    private const string LockedKey = "locked";

    private static readonly ConcurrentQueue<Action> mainThread = new();
    private static readonly List<Link> links = [];
    private static readonly List<(ulong Id, long Until)> pendingSessions = [];
    private static readonly List<(ulong Lobby, string? Friend)> found = [];
    private static readonly byte[] buffer = new byte[4096];
    private static ILobbyBackend? backend;
    private static ulong lobby;
    private static (ulong Lobby, string? Friend)? pendingInvite;
    private static bool hooked;
    private static int serverPort;
    private static string joinPassword = "";

    public static SteamLobbyState State { get; private set; }
    public static string? Error { get; private set; }
    public static bool IsRefreshing { get; private set; }
    public static ulong? PendingInvite { get; private set; }
    public static List<SteamLobbyEntry> Lobbies { get; } = [];
    public static bool IsBusy => State is SteamLobbyState.Creating or SteamLobbyState.Joining;
    public static bool IsActive => State != SteamLobbyState.None;
    public static bool IsFake => Backend.IsFake;
    public static bool IsAvailable => Backend.IsAvailable;

    private static ILobbyBackend Backend => backend ??= CrewRoster.Settings.DebugFakeSteam ? new FakeSteamBackend() : new SteamBackend();

    public static void Host(int port, string hostName, bool locked, bool friendsOnly)
    {
        if (!Begin())
        {
            return;
        }

        serverPort = port;
        State = SteamLobbyState.Creating;
        Then(Backend.CreateLobby(NetConstants.MaxPlayers), created =>
        {
            if (State != SteamLobbyState.Creating)
            {
                if (created is { } stale)
                {
                    Backend.LeaveLobby(stale);
                }
                return;
            }

            if (created is not { } id)
            {
                Fail("createFailed");
                return;
            }

            lobby = id;
            Backend.SetLobbyData(id, VersionKey, NetConstants.ConnectionKey);
            Backend.SetLobbyData(id, HostKey, hostName.Length > 0 ? hostName : Backend.LocalName);
            Backend.SetLobbyData(id, LockedKey, locked ? "1" : "0");
            Backend.SetVisibility(id, friendsOnly);
            Backend.SetJoinable(id, true);
            State = SteamLobbyState.Hosting;
        });
    }

    public static void Join(ulong id, string password)
    {
        if (!Begin())
        {
            return;
        }

        PendingInvite = null;
        joinPassword = password;
        State = SteamLobbyState.Joining;
        Then(Backend.JoinLobby(id), joined =>
        {
            if (State != SteamLobbyState.Joining)
            {
                if (joined is { } stale)
                {
                    Backend.LeaveLobby(stale);
                }
                return;
            }

            if (joined is not { } entered)
            {
                Fail("joinFailed");
                return;
            }

            lobby = entered;
            if (Backend.GetLobbyData(entered, VersionKey) != NetConstants.ConnectionKey)
            {
                Fail("rejectVersion");
                return;
            }

            var link = new Link(Backend.OwnerOf(entered), NewSocket(), null);
            links.Add(link);
            State = SteamLobbyState.Joined;
            ClientManager.Instance.Connect(IPAddress.Loopback.ToString(), ((IPEndPoint)link.Socket.LocalEndPoint!).Port, joinPassword);
        });
    }

    public static void Leave()
    {
        if (State != SteamLobbyState.None)
        {
            ForwardOutgoing();
        }

        foreach (var link in links)
        {
            link.Socket.Dispose();
        }
        links.Clear();
        pendingSessions.Clear();
        if (lobby != 0)
        {
            Backend.LeaveLobby(lobby);
            lobby = 0;
        }
        State = SteamLobbyState.None;
    }

    public static void ClearError() => Error = null;

    public static void SetJoinable(bool joinable)
    {
        if (lobby != 0)
        {
            Backend.SetJoinable(lobby, joinable);
        }
    }

    public static void InviteFriends()
    {
        if (lobby != 0)
        {
            Backend.OpenInviteOverlay(lobby);
        }
    }

    public static void Refresh()
    {
        if (IsRefreshing || !IsAvailable)
        {
            return;
        }

        IsRefreshing = true;
        Then(Backend.FindLobbies(VersionKey, NetConstants.ConnectionKey, MaxListed), results =>
        {
            IsRefreshing = false;
            found.Clear();
            foreach (var (friendLobby, friend) in Backend.FriendLobbies())
            {
                Backend.RequestLobbyData(friendLobby);
                found.Add((friendLobby, friend));
            }

            foreach (var result in results ?? [])
            {
                if (!found.Exists(entry => entry.Lobby == result))
                {
                    found.Add((result, null));
                }
            }

            if (pendingInvite is { } invite && !found.Exists(entry => entry.Lobby == invite.Lobby))
            {
                found.Insert(0, invite);
            }
            RebuildList();
        });
    }

    public static void Pump()
    {
        while (mainThread.TryDequeue(out var action))
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                ModEntry.Instance.Logger.LogError(e, "Steam callback failed");
            }
        }

        if (!hooked && IsAvailable)
        {
            hooked = true;
            Hook();
        }

        if (!hooked)
        {
            return;
        }

        Backend.Tick();
        if (links.Count == 0 && State != SteamLobbyState.Hosting)
        {
            return;
        }

        RetryPendingSessions();
        ForwardIncoming();
        ForwardOutgoing();
    }

    private static bool Begin()
    {
        Leave();
        Error = null;
        if (IsAvailable)
        {
            return true;
        }

        Error = Text("steamUnavailable");
        return false;
    }

    private static void Hook()
    {
        Backend.SessionRequested += id => mainThread.Enqueue(() => OnSessionRequest(id));
        Backend.Invited += (id, friend) => mainThread.Enqueue(() => OnInvited(id, friend));
        Backend.MemberLeft += (left, member) => mainThread.Enqueue(() => OnMemberGone(left, member));
        Backend.LobbyDataChanged += () => mainThread.Enqueue(RebuildList);
        Backend.Hook();
    }

    private static void OnInvited(ulong id, string? friendName)
    {
        Backend.RequestLobbyData(id);
        pendingInvite = (id, friendName);
        PendingInvite = id;
        if (!found.Exists(entry => entry.Lobby == id))
        {
            found.Insert(0, pendingInvite.Value);
        }
        RebuildList();
    }

    private static void OnSessionRequest(ulong id)
    {
        if (State == SteamLobbyState.Joined && links.Count > 0 && links[0].Remote == id)
        {
            Backend.AcceptSession(id);
        }
        else if (State == SteamLobbyState.Hosting && !TryAcceptMember(id))
        {
            pendingSessions.Add((id, Environment.TickCount64 + PendingSessionTimeoutMs));
        }
    }

    private static void RetryPendingSessions()
    {
        for (int i = pendingSessions.Count - 1; i >= 0; i--)
        {
            var (id, until) = pendingSessions[i];
            if (TryAcceptMember(id) || Environment.TickCount64 > until)
            {
                pendingSessions.RemoveAt(i);
            }
        }
    }

    private static bool TryAcceptMember(ulong id)
    {
        if (!IsMember(id))
        {
            return false;
        }

        Backend.AcceptSession(id);
        return true;
    }

    private static bool IsMember(ulong id) => lobby != 0 && id != Backend.LocalId && Backend.IsMember(lobby, id);

    private static void OnMemberGone(ulong lobbyId, ulong member)
    {
        if (State != SteamLobbyState.Hosting || lobby != lobbyId)
        {
            return;
        }

        int index = links.FindIndex(link => link.Remote == member);
        if (index >= 0)
        {
            links[index].Socket.Dispose();
            links.RemoveAt(index);
        }
    }

    private static void ForwardIncoming()
    {
        while (Backend.ReadPacket(buffer, out int size, out ulong from))
        {
            var link = LinkFor(from);
            if (link?.Local is not { } local)
            {
                continue;
            }

            try
            {
                link.Socket.SendTo(buffer, 0, size, SocketFlags.None, local);
            }
            catch (SocketException e)
            {
                ModEntry.Instance.Logger.LogDebug("Steam tunnel send failed: {error}", e.SocketErrorCode);
            }
        }
    }

    private static void ForwardOutgoing()
    {
        foreach (var link in links)
        {
            try
            {
                while (link.Socket.Available > 0)
                {
                    EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                    int size = link.Socket.ReceiveFrom(buffer, ref sender);
                    link.Local ??= sender;
                    if (sender.Equals(link.Local))
                    {
                        Backend.SendPacket(link.Remote, buffer, size);
                    }
                }
            }
            catch (SocketException e)
            {
                ModEntry.Instance.Logger.LogDebug("Steam tunnel receive failed: {error}", e.SocketErrorCode);
            }
        }
    }

    private static Link? LinkFor(ulong remote)
    {
        foreach (var link in links)
        {
            if (link.Remote == remote)
            {
                return link;
            }
        }

        if (State != SteamLobbyState.Hosting || !IsMember(remote))
        {
            return null;
        }

        var created = new Link(remote, NewSocket(), new IPEndPoint(IPAddress.Loopback, serverPort));
        links.Add(created);
        return created;
    }

    private static Socket NewSocket()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
        if (OperatingSystem.IsWindows())
        {
            try
            {
                const int SioUdpConnReset = -1744830452;
                socket.IOControl(SioUdpConnReset, [0], null);
            }
            catch (Exception)
            {
            }
        }
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return socket;
    }

    private static void RebuildList()
    {
        Lobbies.Clear();
        foreach (var (entry, friend) in found)
        {
            string version = Backend.GetLobbyData(entry, VersionKey);
            if (version.Length > 0 && version != NetConstants.ConnectionKey)
            {
                continue;
            }

            string host = Backend.GetLobbyData(entry, HostKey);
            if (host.Length == 0)
            {
                host = friend ?? "?";
            }
            bool locked = Backend.GetLobbyData(entry, LockedKey) == "1";
            Lobbies.Add(new SteamLobbyEntry(entry, host, Backend.MemberCount(entry), locked, friend is not null));
        }
    }

    private static void Fail(string key)
    {
        Leave();
        Error = Text(key);
    }

    private static void Then<T>(Task<T> task, Action<T?> next)
    {
        task.ContinueWith(done =>
        {
            if (done.IsFaulted)
            {
                ModEntry.Instance.Logger.LogError(done.Exception, "Steam request failed");
            }
            var result = done.IsCompletedSuccessfully ? done.Result : default;
            mainThread.Enqueue(() => next(result));
        });
    }

    private static string Text(string key) => ModEntry.Instance.Localizations.Localize(["lobby", "errors", key]);

    private sealed class Link(ulong remote, Socket socket, EndPoint? local)
    {
        public ulong Remote { get; } = remote;
        public Socket Socket { get; } = socket;
        public EndPoint? Local { get; set; } = local;
    }
}
