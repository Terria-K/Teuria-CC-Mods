namespace Teuria.OnlineCoOp;

public interface ILobbyBackend
{
    bool IsAvailable { get; }
    bool IsFake { get; }
    ulong LocalId { get; }
    string LocalName { get; }

    event Action<ulong>? SessionRequested;
    event Action<ulong, string?>? Invited;
    event Action<ulong, ulong>? MemberLeft;
    event Action? LobbyDataChanged;

    void Hook();
    void Tick();

    Task<ulong?> CreateLobby(int maxMembers);
    Task<ulong?> JoinLobby(ulong lobby);
    void LeaveLobby(ulong lobby);
    void SetLobbyData(ulong lobby, string key, string value);
    string GetLobbyData(ulong lobby, string key);
    void SetVisibility(ulong lobby, bool friendsOnly);
    void SetJoinable(ulong lobby, bool joinable);
    ulong OwnerOf(ulong lobby);
    int MemberCount(ulong lobby);
    bool IsMember(ulong lobby, ulong user);
    void RequestLobbyData(ulong lobby);
    Task<List<ulong>> FindLobbies(string key, string value, int max);
    IEnumerable<(ulong Lobby, string Friend)> FriendLobbies();
    void OpenInviteOverlay(ulong lobby);

    void AcceptSession(ulong user);
    bool ReadPacket(byte[] buffer, out int size, out ulong from);
    void SendPacket(ulong to, byte[] data, int size);
}
