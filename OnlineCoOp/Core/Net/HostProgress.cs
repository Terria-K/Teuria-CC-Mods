using System.Reflection;
using HarmonyLib;
using LiteNetLib.Utils;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

[HarmonyPatch]
public static class HostProgress
{
    private const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static bool active;
    private static bool applied;
    private static int depth;
    private static int runOffset;
    private static int winOffset;
    private static bool hostSkipTutorial;
    private static bool localSkipTutorial;

    public static void Write(NetDataWriter writer, State state)
    {
        writer.Put(state.storyVars.runCount);
        writer.Put(state.storyVars.winCount);
        writer.Put(state.persistentStoryVars.skipTutorial);
    }

    public static void Begin(NetDataReader reader, State state)
    {
        int hostRuns = reader.GetInt();
        int hostWins = reader.GetInt();
        hostSkipTutorial = reader.GetBool();

        runOffset = hostRuns - state.storyVars.runCount;
        winOffset = hostWins - state.storyVars.winCount;
        active = !ClientManager.Instance.IsHost
            && (runOffset != 0 || winOffset != 0 || hostSkipTutorial != state.persistentStoryVars.skipTutorial);
    }

    public static void End() => active = false;

    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var type in AccessTools.GetTypesFromAssembly(typeof(State).Assembly))
        {
            if (type.IsSubclassOf(typeof(AI)))
            {
                if (type.GetMethod(nameof(AI.GetModifier), Declared) is { IsAbstract: false } modifier)
                {
                    yield return modifier;
                }
            }
            else if (type.IsSubclassOf(typeof(MapBase)))
            {
                if (type.GetMethod(nameof(MapBase.GetEnemyPools), Declared) is { IsAbstract: false } pools)
                {
                    yield return pools;
                }
                if (type.GetMethod(nameof(MapBase.GetSpawnConfig), Declared) is { IsAbstract: false } spawns)
                {
                    yield return spawns;
                }
            }
        }

        yield return AccessTools.DeclaredMethod(typeof(Events), nameof(Events.NewShop));
        yield return AccessTools.DeclaredMethod(typeof(StoryNode), nameof(StoryNode.Filter));
        yield return typeof(State).GetNestedTypes(Declared)
            .SelectMany(nested => nested.GetMethods(Declared))
            .First(method => method.Name.StartsWith("<PopulateRun>b__") && method.ReturnType == typeof(Route));
    }

    private static void Prefix()
    {
        if (depth++ > 0 || !active)
        {
            return;
        }

        var state = MG.inst.g.state;
        state.storyVars.runCount += runOffset;
        state.storyVars.winCount += winOffset;
        localSkipTutorial = state.persistentStoryVars.skipTutorial;
        state.persistentStoryVars.skipTutorial = hostSkipTutorial;
        applied = true;
    }

    private static void Finalizer()
    {
        if (--depth > 0 || !applied)
        {
            return;
        }

        var state = MG.inst.g.state;
        state.storyVars.runCount -= runOffset;
        state.storyVars.winCount -= winOffset;
        state.persistentStoryVars.skipTutorial = localSkipTutorial;
        applied = false;
    }
}
