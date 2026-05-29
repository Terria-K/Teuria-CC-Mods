using FSPRO;

namespace Teuria.StarcourseDock;

public sealed class AMidrowSplit : CardAction
{

    public enum Outcome
    {
        BothDie,
        LaunchedWins,
        ExistingWins 
    }

    public int worldX;
    public int offset;
    public required StuffBase thing;
    public bool wasPlayer;

    public override void Begin(G g, State s, Combat c)
    {
        if (wasPlayer)
        {
            foreach (var a in s.EnumerateAllArtifacts())
            {
                a.OnPlayerSpawnSomething(s, c, thing);
            }
        }

        int spawnX = worldX + offset;
        thing.xLerped = worldX;
        thing.x = spawnX;

        bool launchedThingDies = false;
        bool existingThingDies = false;

        if (c.stuff.TryGetValue(spawnX, out var exist))
        {
            Outcome outcome = GetCollisionOutcome(thing, exist);
            launchedThingDies = outcome == Outcome.BothDie || outcome == Outcome.ExistingWins;
            existingThingDies = outcome == Outcome.BothDie || outcome == Outcome.LaunchedWins;
            exist.bubbleShield = thing.bubbleShield = false;
        }
        else
        {
            if (c.leftWall is {} && spawnX < c.leftWall ||
                c.rightWall is {} && spawnX > c.rightWall)
            {
                launchedThingDies = true;
            }
        }

        if (exist is not null)
        {
            if (existingThingDies)
            {
                c.DestroyDroneAt(s, spawnX, wasPlayer);
            }
            else if (exist.Invincible())
            {
                c.QueueImmediate(exist.GetActionsOnBonkedWhileInvincible(s, c, wasPlayer, thing));
            }
        }

        if (!launchedThingDies && !existingThingDies)
        {
            Audio.Play(Event.Drones_MissileLaunch, true);
        }

        if (launchedThingDies || existingThingDies)
        {
            Audio.Play(Event.Hits_DroneCollision, true);
        }

        thing.xLerped = worldX;
        thing.x = spawnX;

        if (exist is not null && launchedThingDies && !existingThingDies)
        {
            c.stuff[spawnX] = thing;
            c.DestroyDroneAt(s, spawnX, wasPlayer);
            c.stuff[spawnX] = exist;
            return;
        }

        c.stuff[spawnX] = thing;
        if (launchedThingDies)
        {
            c.DestroyDroneAt(s, spawnX, wasPlayer);
        }
    }

    private static Outcome GetCollisionOutcome(StuffBase movingThing, StuffBase existingThing)
    {
        if (movingThing.Invincible())
        {
            return Outcome.LaunchedWins;
        }
        if (existingThing.Invincible())
        {
            return Outcome.ExistingWins;
        }
        if (movingThing.bubbleShield != existingThing.bubbleShield)
        {
            return movingThing.bubbleShield ? Outcome.LaunchedWins : Outcome.ExistingWins;
        }

        return Outcome.BothDie;
    }
}