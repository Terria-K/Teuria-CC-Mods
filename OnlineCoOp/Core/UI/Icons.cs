namespace Teuria.OnlineCoOp;

public static class Icons
{
    public static readonly Spr? Attack = Find("icons_attack");
    public static readonly Spr? Shield = Find("icons_shield");
    public static readonly Spr? Heal = Find("icons_heal");
    public static readonly Spr? Energy = Find("icons_energy");
    public static readonly Spr? Buff = Find("icons_overdrive");
    public static readonly Spr? Debuff = Find("icons_weak");
    public static readonly Spr? Cards = Find("icons_drawCard");
    public static readonly Spr? FinalBlow = Find("icons_x_white");
    public static readonly Spr? Hurt = Find("icons_hurt");
    public static readonly Spr? EndTurn = Find("icons_endTurn");
    public static readonly Spr? StartCombat = Find("icons_startCombat");
    public static readonly Spr? Outgoing = Find("icons_outgoing");
    public static readonly Spr? Incoming = Find("icons_incoming");
    public static readonly Spr? SearchCard = Find("icons_searchCard");
    public static readonly Spr? Talk = Find("icons_talk");
    public static readonly Spr? Drone = Find("icons_drone");
    public static readonly Spr? Mine = Find("icons_spaceMine");
    public static readonly Spr? EyeOpen = Find("buttons_eyeball_on");
    public static readonly Spr? EyeOpenPressed = Find("buttons_eyeball_on_down");
    public static readonly Spr? EyeClosed = Find("buttons_eyeball_off");
    public static readonly Spr? EyeClosedPressed = Find("buttons_eyeball_off_down");
    public static readonly Spr? Lock = Find("icons_char_lock");

    private static Spr? Find(string name) => Enum.TryParse<Spr>(name, out var sprite) ? sprite : null;

    public static void Draw(Spr? icon, double x, double y, Color? color = null)
    {
        if (icon is not null)
        {
            global::Draw.Sprite(icon, x, y, color: color);
        }
    }
}
