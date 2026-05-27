using System.Reflection;
using CutebaltCore;
using Nanoray.PluginManager;
using Nickel;

namespace Teuria.StarcourseDock;

internal class TinyWormhole : Artifact, IRegisterable
{
    public static void Register(IPluginPackage<IModManifest> package, IModHelper helper)
    {
        helper.Content.Artifacts.RegisterArtifact(
            "TinyWormhole",
            new()
            {
                ArtifactType = MethodBase.GetCurrentMethod()!.DeclaringType!,
                Meta = new() { owner = Deck.colorless, pools = [ArtifactPool.Common] },
                Sprite = Sprites.artifacts_TinyWormhole.Sprite,
                Name = Localization.ship_Spica_artifact_TinyWormhole_name(),
                Description = Localization.ship_Spica_artifact_TinyWormhole_description(),
            }
        );
    }

    public override void OnReceiveArtifact(State state)
    {
        int x = state.ship.FindPartIndex(x => x.skin == SpicaShip.SpicaRightWing.UniqueName);

        if (x != -1)
        {
            state.ship.parts[x].skin = SpicaShip.SpicaRightWingWormholed.UniqueName;
        }

        x = state.ship.FindPartIndex(x => x.skin == SpicaShip.SpicaLeftWing.UniqueName);

        if (x != -1)
        {
            state.ship.parts[x].skin = SpicaShip.SpicaLeftWingWormholed.UniqueName;
        }
    }
}
