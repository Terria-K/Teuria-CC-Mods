using Steamworks;
using Steamworks.Data;

namespace Teuria.OnlineCoOp;

public sealed class SteamBackend : ILobbyBackend
{
    private const int TunnelChannel = 7;

    public bool IsAvailable
    {
        get
        {
            try
            {
                return SteamClient.IsValid && SteamClient.IsLoggedOn;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public bool IsFake => false;
    public ulong LocalId => SteamClient.SteamId;
    public string LocalName => SteamClient.Name;

    public event Action<ulong>? SessionRequested;
    public event Action<ulong, string?>? Invited;
    public event Action<ulong, ulong>? MemberLeft;
    public event Action? LobbyDataChanged;

    public void Hook()
    {
        SteamNetworking.OnP2PSessionRequest += id => SessionRequested?.Invoke(id);
        SteamFriends.OnGameLobbyJoinRequested += (lobby, friend) => Invited?.Invoke(lobby.Id, new Friend(friend).Name);
        SteamMatchmaking.OnLobbyMemberLeave += (lobby, member) => MemberLeft?.Invoke(lobby.Id, member.Id);
        SteamMatchmaking.OnLobbyMemberDisconnected += (lobby, member) => MemberLeft?.Invoke(lobby.Id, member.Id);
        SteamMatchmaking.OnLobbyDataChanged += _ => LobbyDataChanged?.Invoke();

        var args = Environment.GetCommandLineArgs();
        int launchLobby = Array.IndexOf(args, "+connect_lobby");
        if (launchLobby >= 0 && launchLobby + 1 < args.Length && ulong.TryParse(args[launchLobby + 1], out ulong id))
        {
            Invited?.Invoke(id, null);
        }
    }

    public void Tick()
    {
    }

    public async Task<ulong?> CreateLobby(int maxMembers) => (await SteamMatchmaking.CreateLobbyAsync(maxMembers))?.Id.Value;

    public async Task<ulong?> JoinLobby(ulong lobby) => (await SteamMatchmaking.JoinLobbyAsync(lobby))?.Id.Value;

    public void LeaveLobby(ulong lobby) => new Lobby(lobby).Leave();

    public void SetLobbyData(ulong lobby, string key, string value) => new Lobby(lobby).SetData(key, value);

    public string GetLobbyData(ulong lobby, string key) => new Lobby(lobby).GetData(key);

    public void SetVisibility(ulong lobby, bool friendsOnly)
    {
        var l = new Lobby(lobby);
        if (friendsOnly)
        {
            l.SetFriendsOnly();
        }
        else
        {
            l.SetPublic();
        }
    }

    public void SetJoinable(ulong lobby, bool joinable) => new Lobby(lobby).SetJoinable(joinable);

    public ulong OwnerOf(ulong lobby) => new Lobby(lobby).Owner.Id;

    public int MemberCount(ulong lobby) => new Lobby(lobby).MemberCount;

    public bool IsMember(ulong lobby, ulong user)
    {
        foreach (var member in new Lobby(lobby).Members)
        {
            if (member.Id == user)
            {
                return true;
            }
        }
        return false;
    }

    public void RequestLobbyData(ulong lobby) => new Lobby(lobby).Refresh();

    public async Task<List<ulong>> FindLobbies(string key, string value, int max)
    {
        var results = await SteamMatchmaking.LobbyList
            .FilterDistanceWorldwide()
            .WithKeyValue(key, value)
            .WithMaxResults(max)
            .RequestAsync();
        return results?.Select(lobby => lobby.Id.Value).ToList() ?? [];
    }

    public IEnumerable<(ulong Lobby, string Friend)> FriendLobbies()
    {
        foreach (var friend in SteamFriends.GetFriends())
        {
            if (friend.IsPlayingThisGame && friend.GameInfo?.Lobby is { } lobby)
            {
                yield return (lobby.Id, friend.Name);
            }
        }
    }

    public void OpenInviteOverlay(ulong lobby) => SteamFriends.OpenGameInviteOverlay(lobby);

    public void AcceptSession(ulong user) => SteamNetworking.AcceptP2PSessionWithUser(user);

    public bool ReadPacket(byte[] buffer, out int size, out ulong from)
    {
        uint read = 0;
        SteamId sender = default;
        bool got = SteamNetworking.IsP2PPacketAvailable(TunnelChannel)
            && SteamNetworking.ReadP2PPacket(buffer, ref read, ref sender, TunnelChannel);
        size = (int)read;
        from = sender;
        return got;
    }

    public void SendPacket(ulong to, byte[] data, int size) =>
        SteamNetworking.SendP2PPacket(to, data, size, TunnelChannel, P2PSend.Unreliable);
}
