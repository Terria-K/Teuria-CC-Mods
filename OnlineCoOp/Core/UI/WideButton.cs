namespace Teuria.OnlineCoOp;

public static class WideButton
{
    private const double Height = 25;
    private const double SourceWidth = 61;
    private const double Cap = 2;

    private static readonly Spr? Normal = Find("buttons_base_gray");
    private static readonly Spr? Hover = Find("buttons_base_gray_on");
    private static readonly Spr? Down = Find("buttons_base_gray_down");

    public static void Render(G g, Vec position, UIKey key, string text, double width, OnMouseDown onMouseDown)
    {
        var box = g.Push(key, new Rect(position.x, position.y, width, Height), onMouseDown: onMouseDown);
        var xy = box.rect.xy;
        bool hover = box.IsHover();
        bool pressed = hover && Input.mouseLeft;
        var sprite = pressed ? Down : hover ? Hover : Normal;
        var color = Colors.buttonBoxNormal;

        Draw.Sprite(sprite, xy.x, xy.y, pixelRect: new Rect(0, 0, Cap, Height), color: color);
        Draw.Sprite(sprite, xy.x + Cap, xy.y, scale: new Vec(width - Cap * 2, 1), pixelRect: new Rect(Cap, 0, 1, Height), color: color);
        Draw.Sprite(sprite, xy.x + width - Cap, xy.y, pixelRect: new Rect(SourceWidth - Cap, 0, Cap, Height), color: color);

        double textOffset = pressed ? 2 : hover ? 1 : 0;
        Draw.Text(text, xy.x + (width + 1) / 2, xy.y + Height / 2 - 4 + textOffset - 0.5, null, hover ? Colors.white : Colors.textMain, align: daisyowl.text.TAlign.Center);
        g.Pop();
    }

    private static Spr? Find(string name) => Enum.TryParse<Spr>(name, out var sprite) ? sprite : null;
}
