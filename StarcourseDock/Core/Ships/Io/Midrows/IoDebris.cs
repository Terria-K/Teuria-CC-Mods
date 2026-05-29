using Nickel;

namespace Teuria.StarcourseDock;

internal sealed class IoDebris : Asteroid
{
    public bool isRight;

    public override void Render(G g, Vec v)
    {
        if (isRight)
        {
            DrawWithHilight(
                g, Sprites.drones_ioDebris_right.Sprite, v + GetOffset(g, false));

            return;
        }
        DrawWithHilight(
            g, Sprites.drones_ioDebris.Sprite, v + GetOffset(g, false));
    }

    public override Spr? GetIcon()
    {
        return Sprites.icons_ioDebris.Sprite;
    }

    public override List<Tooltip> GetTooltips()
    {
        List<Tooltip> ttItems = [];

        ttItems.Add(
            new GlossaryTooltip($"{ModEntry.Instance.Package.Manifest.UniqueName}::IoDebris")
            {
                Title = Localization.Str_ship_Io_midrow_IoDebris_name(),
                TitleColor = Colors.midrow,
                Description = Localization.Str_ship_Io_midrow_IoDebris_description(),
                Icon = Sprites.icons_ioDebris.Sprite
            }
        );

        if (bubbleShield)
        {
            ttItems.Add(new TTGlossary("midrow.bubbleShield", [])); 
        }

        return ttItems;
    }
}
