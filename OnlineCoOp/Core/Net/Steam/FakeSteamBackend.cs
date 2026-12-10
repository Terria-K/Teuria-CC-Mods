using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Teuria.OnlineCoOp;

public sealed class FakeSteamBackend : ILobbyBackend
{
    private const int MaxUnreliableSize = 1200;
    private const long HeartbeatMs = 2000;
    private const long StaleMs = 10000;
    private const string JoinableKey = "~joinable";
    private const string MembersKey = "~members";
    private const string MaxKey = "~max";

    private static readonly byte[] JoinSignal = Encoding.ASCII.GetBytes("\0FAKESTEAM:JOIN");
    private static readonly byte[] LeaveSignal = Encoding.ASCII.GetBytes("\0FAKESTEAM:LEAVE");

    private readonly string directory = Path.Combine(Path.GetTempPath(), "OnlineCoOpFakeSteam");
    private readonly Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
    private readonly Dictionary<string, string> hosted = [];
    private readonly HashSet<ulong> members = [];
    private ulong hostedLobby;
    private long lastHeartbeat;

    public FakeSteamBackend()
    {
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        LocalId = (ulong)((IPEndPoint)socket.LocalEndPoint!).Port;
        Directory.CreateDirectory(directory);
        ModEntry.Instance.Logger.LogWarning("Fake Steam is on: lobbies live in {dir}, local id {id}", directory, LocalId);
    }

    public bool IsAvailable => true;
    public bool IsFake => true;
    public ulong LocalId { get; }
    public string LocalName => $"Fake {LocalId}";

    public event Action<ulong>? SessionRequested;
    public event Action<ulong, string?>? Invited;
    public event Action<ulong, ulong>? MemberLeft;
    public event Action? LobbyDataChanged;

    public void Hook()
    {
    }

    public void Tick()
    {
        if (hostedLobby != 0 && Environment.TickCount64 - lastHeartbeat > HeartbeatMs)
        {
            WriteHosted();
        }
    }

    public Task<ulong?> CreateLobby(int maxMembers)
    {
        hostedLobby = LocalId;
        hosted.Clear();
        members.Clear();
        hosted[MaxKey] = maxMembers.ToString();
        hosted[JoinableKey] = "1";
        WriteHosted();
        return Task.FromResult<ulong?>(hostedLobby);
    }

    public Task<ulong?> JoinLobby(ulong lobby)
    {
        var data = Read(lobby);
        bool open = data is not null
            && Get(data, JoinableKey) == "1"
            && int.TryParse(Get(data, MembersKey), out int count)
            && int.TryParse(Get(data, MaxKey), out int max)
            && count < max;
        if (!open)
        {
            return Task.FromResult<ulong?>(null);
        }

        Send(lobby, JoinSignal, JoinSignal.Length);
        return Task.FromResult<ulong?>(lobby);
    }

    public void LeaveLobby(ulong lobby)
    {
        if (lobby == hostedLobby)
        {
            hostedLobby = 0;
            members.Clear();
            TryDelete(PathOf(lobby));
            return;
        }

        Send(lobby, LeaveSignal, LeaveSignal.Length);
    }

    public void SetLobbyData(ulong lobby, string key, string value)
    {
        if (lobby == hostedLobby)
        {
            hosted[key] = value;
            WriteHosted();
        }
    }

    public string GetLobbyData(ulong lobby, string key) =>
        lobby == hostedLobby ? Get(hosted, key) : Read(lobby) is { } data ? Get(data, key) : "";

    public void SetVisibility(ulong lobby, bool friendsOnly)
    {
    }

    public void SetJoinable(ulong lobby, bool joinable) => SetLobbyData(lobby, JoinableKey, joinable ? "1" : "0");

    public ulong OwnerOf(ulong lobby) => lobby;

    public int MemberCount(ulong lobby) =>
        int.TryParse(GetLobbyData(lobby, MembersKey), out int count) ? count : 1;

    public bool IsMember(ulong lobby, ulong user) => lobby == hostedLobby && user != LocalId;

    public void RequestLobbyData(ulong lobby) => LobbyDataChanged?.Invoke();

    public Task<List<ulong>> FindLobbies(string key, string value, int max)
    {
        var found = new List<ulong>();
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var file in Directory.EnumerateFiles(directory, "*.lobby"))
        {
            if (found.Count >= max || !ulong.TryParse(Path.GetFileNameWithoutExtension(file), out ulong lobby) || lobby == hostedLobby)
            {
                continue;
            }

            if (now - new DateTimeOffset(File.GetLastWriteTimeUtc(file)).ToUnixTimeMilliseconds() > StaleMs)
            {
                TryDelete(file);
                continue;
            }

            if (Read(lobby) is { } data && Get(data, key) == value && Get(data, JoinableKey) == "1")
            {
                found.Add(lobby);
            }
        }
        return Task.FromResult(found);
    }

    public IEnumerable<(ulong Lobby, string Friend)> FriendLobbies() => [];

    public void OpenInviteOverlay(ulong lobby)
    {
        ModEntry.Instance.Logger.LogInformation("Fake Steam: invite overlay for lobby {lobby}", lobby);
    }

    public void AcceptSession(ulong user)
    {
    }

    public bool ReadPacket(byte[] buffer, out int size, out ulong from)
    {
        while (socket.Available > 0)
        {
            EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
            try
            {
                size = socket.ReceiveFrom(buffer, ref sender);
            }
            catch (SocketException)
            {
                continue;
            }

            from = (ulong)((IPEndPoint)sender).Port;
            var packet = buffer.AsSpan(0, size);
            if (packet.SequenceEqual(JoinSignal))
            {
                AddMember(from);
                continue;
            }

            if (packet.SequenceEqual(LeaveSignal))
            {
                if (members.Remove(from))
                {
                    WriteHosted();
                }
                MemberLeft?.Invoke(hostedLobby, from);
                continue;
            }

            if (hostedLobby != 0)
            {
                AddMember(from);
            }
            return true;
        }

        size = 0;
        from = 0;
        return false;
    }

    public void SendPacket(ulong to, byte[] data, int size)
    {
        if (size <= MaxUnreliableSize)
        {
            Send(to, data, size);
        }
    }

    private void AddMember(ulong user)
    {
        if (hostedLobby != 0 && members.Add(user))
        {
            SessionRequested?.Invoke(user);
            WriteHosted();
        }
    }

    private void Send(ulong to, byte[] data, int size)
    {
        try
        {
            socket.SendTo(data, 0, size, SocketFlags.None, new IPEndPoint(IPAddress.Loopback, (int)to));
        }
        catch (SocketException)
        {
        }
    }

    private void WriteHosted()
    {
        if (hostedLobby == 0)
        {
            return;
        }

        lastHeartbeat = Environment.TickCount64;
        hosted[MembersKey] = (members.Count + 1).ToString();
        string path = PathOf(hostedLobby);
        string temp = path + ".tmp";
        try
        {
            File.WriteAllLines(temp, hosted.Select(pair => $"{pair.Key}={pair.Value}"));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ModEntry.Instance.Logger.LogDebug("Fake Steam: could not write lobby: {error}", e.Message);
        }
    }

    private Dictionary<string, string>? Read(ulong lobby)
    {
        try
        {
            var data = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(PathOf(lobby)))
            {
                int split = line.IndexOf('=');
                if (split > 0)
                {
                    data[line[..split]] = line[(split + 1)..];
                }
            }
            return data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Get(Dictionary<string, string> data, string key) => data.TryGetValue(key, out var value) ? value : "";

    private string PathOf(ulong lobby) => Path.Combine(directory, $"{lobby}.lobby");

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
