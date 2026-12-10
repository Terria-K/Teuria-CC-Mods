using Microsoft.Extensions.Logging;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public sealed class CoOpSettings
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public bool ShowAddresses { get; set; }
    public bool UseSteam { get; set; } = true;
    public bool SteamFriendsOnly { get; set; }
    public bool DebugFakeSteam { get; set; }
}

public static class CrewRoster
{
    public const int MaxNameLength = 16;

    private static readonly string?[] names = new string?[NetConstants.MaxPlayers];
    private static readonly bool[] ready = new bool[NetConstants.MaxPlayers];
    private static readonly string[] fallbackNames = ["P1", "P2", "P3"];
    private static CoOpSettings? settings;

    private static readonly Color[] PlayerColors =
    [
        new(0.36, 0.79, 1.0),
        new(1.0, 0.55, 0.42),
        new(0.55, 0.95, 0.5)
    ];

    public static CoOpSettings Settings => settings ??= LoadSettings();

    public static Color ColorOf(int player) => PlayerColors[player % PlayerColors.Length];

    public static string NameOf(int player)
    {
        if (player < 0 || player >= names.Length)
        {
            return "?";
        }
        return names[player] is { Length: > 0 } name ? name : fallbackNames[player];
    }

    public static bool IsPresent(int player) => player >= 0 && player < names.Length && names[player] is not null;

    public static bool IsReady(int player) => IsPresent(player) && ready[player];

    public static bool EveryoneReady()
    {
        for (int i = 0; i < names.Length; i++)
        {
            if (IsPresent(i) && !ready[i])
            {
                return false;
            }
        }
        return true;
    }

    public static void Clear()
    {
        Array.Clear(names);
        Array.Clear(ready);
    }

    public static void Set(int player, string name, bool isReady)
    {
        if (player >= 0 && player < names.Length)
        {
            names[player] = Sanitize(name);
            ready[player] = isReady;
        }
    }

    public static void SendReady(bool isReady)
    {
        var client = ClientManager.Instance;
        if (client.IsConnected && !client.IsHost)
        {
            var writer = client.Begin(PacketType.LobbyReady);
            writer.Put(isReady);
            client.Send(writer);
        }
    }

    public static bool IsAllowedChar(char c) => !char.IsControl(c) && c is not '<' and not '>';

    public static string Sanitize(string name)
    {
        var trimmed = name.AsSpan().Trim();
        if (trimmed.Length > MaxNameLength)
        {
            trimmed = trimmed[..MaxNameLength];
        }

        Span<char> buffer = stackalloc char[trimmed.Length];
        int length = 0;
        foreach (char c in trimmed)
        {
            if (IsAllowedChar(c))
            {
                buffer[length++] = c;
            }
        }
        return new string(buffer[..length]);
    }

    public static void SendLocalName()
    {
        if (ClientManager.Instance.Status != ConnectionStatus.Connected)
        {
            return;
        }

        var writer = ClientManager.Instance.Begin(PacketType.Hello);
        writer.Put(Sanitize(Settings.Name));
        ClientManager.Instance.Send(writer);
    }

    public static void SaveSettings()
    {
        try
        {
            var storage = ModEntry.Instance.Helper.Storage;
            storage.SaveJson(storage.GetMainPrivateStorageFile("json"), Settings);
        }
        catch (Exception e)
        {
            ModEntry.Instance.Logger.LogWarning(e, "Could not save co-op settings");
        }
    }

    private static CoOpSettings LoadSettings()
    {
        try
        {
            var storage = ModEntry.Instance.Helper.Storage;
            var file = storage.GetMainPrivateStorageFile("json");
            if (file.Exists && storage.TryLoadJson<CoOpSettings>(file, out var loaded))
            {
                loaded.Name = Sanitize(loaded.Name ?? "");
                loaded.Address ??= "";
                return loaded;
            }
        }
        catch (Exception e)
        {
            ModEntry.Instance.Logger.LogWarning(e, "Could not load co-op settings");
        }
        return new CoOpSettings();
    }
}
