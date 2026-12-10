using Microsoft.Extensions.Logging;
using Teuria.OnlineCoOp.TheClient;

namespace Teuria.OnlineCoOp;

public static class ArtifactSync
{
    private static int suppressDepth;

    private static bool ShouldBroadcast =>
        suppressDepth == 0 && CoOpSession.IsActive && ClientManager.Instance.IsConnected;

    public static void Suppress() => suppressDepth++;

    public static void Release() => suppressDepth = Math.Max(0, suppressDepth - 1);

    public static void Gained(Artifact artifact)
    {
        if (!ShouldBroadcast)
        {
            return;
        }

        var writer = ClientManager.Instance.Begin(PacketType.ArtifactGained);
        writer.Put(NetCodec.Encode(artifact));
        ClientManager.Instance.Send(writer);
    }

    public static void Lost(string artifactKey)
    {
        if (!ShouldBroadcast)
        {
            return;
        }

        var writer = ClientManager.Instance.Begin(PacketType.ArtifactLost);
        writer.Put(artifactKey);
        ClientManager.Instance.Send(writer);
    }

    public static void SortForDeterminism(State state)
    {
        state.artifacts.Sort(CompareByKey);
        foreach (var character in state.characters)
        {
            character.artifacts.Sort(CompareByKey);
        }
    }

    private static int CompareByKey(Artifact a, Artifact b) => string.CompareOrdinal(a.Key(), b.Key());

    public static void ApplyGained(State state, ReadOnlySpan<byte> payload)
    {
        if (!CoOpSession.IsActive || NetCodec.Decode<Artifact>(payload) is not { } artifact)
        {
            return;
        }

        var type = artifact.GetType();
        foreach (var owned in state.EnumerateAllArtifacts())
        {
            if (owned.GetType() == type)
            {
                return;
            }
        }

        ModEntry.Instance.Logger.LogInformation("Crewmate gained artifact {artifact}", artifact.Key());
        artifact.animation = null;
        Suppress();
        try
        {
            state.SendArtifactToChar(artifact);
        }
        finally
        {
            Release();
        }
    }

    public static void ApplyLost(State state, string artifactKey)
    {
        if (!CoOpSession.IsActive)
        {
            return;
        }

        Suppress();
        try
        {
            ALoseArtifact.DoRemoveArtifact(state, artifactKey);
        }
        finally
        {
            Release();
        }
    }
}
