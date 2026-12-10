using Microsoft.Extensions.Logging;
using Nanoray.PluginManager;
using Nickel;
using LiteNetLib;
using Teuria.OnlineCoOp.TheClient;
using Teuria.OnlineCoOp.TheServer;

namespace Teuria.OnlineCoOp;

public sealed partial class ModEntry : SimpleMod
{
    internal readonly ILocalizationProvider<IReadOnlyList<string>> AnyLocalizations;
    internal readonly ILocaleBoundNonNullLocalizationProvider<IReadOnlyList<string>> Localizations;
    internal static ModEntry Instance { get; private set; } = null!;
    internal IHarmony Harmony { get; }
    internal Spr PlayerCardSprite { get; }
    internal Spr PlayerCardGrilleSprite { get; }
    internal Spr[] PingSprites { get; }

    internal ClientManager ClientManager { get; private set; }
    internal ServerManager ServerManager { get; private set; }

    public ModEntry(IPluginPackage<IModManifest> package, IModHelper helper, ILogger logger)
        : base(package, helper, logger)
    {
        ClientManager = new ClientManager();
        ServerManager = new ServerManager();

        NetDebug.Logger = new NetLogger(logger);

        Instance = this;
        Harmony = helper.Utilities.Harmony;

		this.AnyLocalizations = new YamlLocalizationProvider(
			tokenExtractor: new SimpleLocalizationTokenExtractor(),
			localeStreamFunction: locale => package.PackageRoot.GetRelativeFile($"i18n/{locale}.yaml").OpenRead()
		);
        this.Localizations = new MissingPlaceholderLocalizationProvider<IReadOnlyList<string>>(
			new CurrentLocaleOrEnglishLocalizationProvider<IReadOnlyList<string>>(this.AnyLocalizations)
		);

        PlayerCardSprite = helper.Content.Sprites.RegisterSprite(package.PackageRoot.GetRelativeFile("assets/player/bigcard.png")).Sprite;
        PlayerCardGrilleSprite = helper.Content.Sprites.RegisterSprite(package.PackageRoot.GetRelativeFile("assets/player/cardgriils.png")).Sprite;
        PingSprites = [.. new[] { "low", "medium", "maybehigh", "high" }
            .Select(level => helper.Content.Sprites.RegisterSprite(package.PackageRoot.GetRelativeFile($"assets/network/{level}.png")).Sprite)];

        helper.Utilities.Harmony.PatchAll(typeof(ModEntry).Assembly);
    }   
}

file sealed class NetLogger(ILogger logger) : INetLogger
{
    public void WriteNet(NetLogLevel level, string str, params object[] args)
    {
        var message = args.Length == 0 ? str : string.Format(str, args);
        switch (level)
        {
            case NetLogLevel.Error:
                logger.LogError("LiteNetLib: {message}", message);
                break;
            case NetLogLevel.Warning:
                logger.LogWarning("LiteNetLib: {message}", message);
                break;
            default:
                logger.LogDebug("LiteNetLib: {message}", message);
                break;
        }
    }
}
