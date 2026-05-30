using System.Reflection;
using CutebaltCore;
using Nanoray.PluginManager;
using Nickel;

namespace Teuria.StarcourseDock;

internal sealed class AsteroidAirlock : Artifact, IRegisterable
{
    public int count = 5;

    public static void Register(IPluginPackage<IModManifest> package, IModHelper helper)
    {
        helper.Content.Artifacts.RegisterArtifact(
            "AsteroidAirlock",
            new()
            {
                ArtifactType = MethodBase.GetCurrentMethod()!.DeclaringType!,
                Meta = new()
                {
                    owner = Deck.colorless,
                    pools = [ArtifactPool.Common]
                },
                Sprite = Sprites.artifacts_AsteroidAirlock.Sprite,
                Name = Localization.ship_Io_artifact_AsteroidAirlock_name(),
                Description = Localization.ship_Io_artifact_AsteroidAirlock_description(),
            }
        );
    }

    public override void OnCombatStart(State state, Combat combat)
    {
        count = 5;
    }

    public override Spr GetSprite()
    {
        if (count > 0)
        {
            return Sprites.artifacts_AsteroidAirlock.Sprite;
        }

        return Sprites.artifacts_AsteroidAirlockInactive.Sprite;
    }

    public override int? GetDisplayNumber(State s) => count;

    public override List<Tooltip> GetExtraTooltips()
    {
        return [
            new TTGlossary("midrow.asteroid"),
            new GlossaryTooltip($"{ModEntry.Instance.Package.Manifest.UniqueName}::IoDebrisForDebrisAirlock")
            {
                Title = Localization.Str_ship_Io_midrow_IoDebris_name(),
                TitleColor = Colors.midrow,
                Description = Localization.Str_ship_Io_midrow_IoDebris_description(),
                Icon = Sprites.icons_ioDebris.Sprite
            },
            new TTCard() { card = new Release() }
        ];
    }
}

