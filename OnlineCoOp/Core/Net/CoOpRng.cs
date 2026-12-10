namespace Teuria.OnlineCoOp;

public readonly record struct SharedRngs(Rand Actions, Rand Ai);

public static class CoOpRng
{
    private const int SeedPrime = 486187739;

    private static Rand localActions = new();
    private static Rand localAi = new();

    public static void Reset(uint runSeed, byte playerIndex)
    {
        uint seed = Rand.MakeSeed(SeedPrime, "local", (int)runSeed, playerIndex + 1);
        localActions = new Rand(seed);
        localAi = new Rand(seed ^ 0x9E3779B9u);
    }

    public static SharedRngs Isolate(State state)
    {
        var shared = new SharedRngs(state.rngActions, state.rngAi);
        state.rngActions = localActions;
        state.rngAi = localAi;
        return shared;
    }

    public static void Restore(State state, SharedRngs shared)
    {
        state.rngActions = shared.Actions;
        state.rngAi = shared.Ai;
    }

    public static void ReseedForCombat(State state)
    {
        var location = state.map.currentLocation;
        uint seed = Rand.MakeSeed(SeedPrime, state.map.GetType().Name, (int)state.seed, (int)location.x, (int)location.y);
        state.rngActions = new Rand(seed);
        state.rngAi = new Rand(seed ^ 0x85EBCA6Bu);
    }
}
