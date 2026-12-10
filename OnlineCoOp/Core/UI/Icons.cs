namespace Teuria.OnlineCoOp;

public static class Icons
{
    public static readonly Spr? EndTurn = Find("icons_endTurn");
    public static readonly Spr? StartCombat = Find("icons_startCombat");
    public static readonly Spr? Outgoing = Find("icons_outgoing");
    public static readonly Spr? Incoming = Find("icons_incoming");
    public static readonly Spr? SearchCard = Find("icons_searchCard");
    public static readonly Spr? Talk = Find("icons_talk");

    private static Spr? Find(string name) => Enum.TryParse<Spr>(name, out var sprite) ? sprite : null;

    public static void Draw(Spr? icon, double x, double y, Color? color = null)
    {
        if (icon is not null)
        {
            global::Draw.Sprite(icon, x, y, color: color);
        }
    }
}
