using LiteNetLib;
using LiteNetLib.Utils;

namespace Teuria.OnlineCoOp.TheServer;

public sealed class VoteBox<T>(bool breakTies = true) where T : struct
{
    private readonly T?[] votes = new T?[NetConstants.MaxPlayers];
    private readonly Dictionary<T, int> tally = [];
    private readonly List<T> leaders = [];

    public void Cast(int slot, T vote) => votes[slot] = vote;

    public void Remove(int slot) => votes[slot] = null;

    public void Clear() => Array.Clear(votes);

    public bool TryResolve(NetPeer?[] slots, out T winner) => TryResolve(slots, out winner, out _);

    public bool TryResolve(NetPeer?[] slots, out T winner, out int firstVoter)
    {
        winner = default;
        firstVoter = -1;
        int players = 0;
        int cast = 0;
        tally.Clear();
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] is null)
            {
                continue;
            }

            players++;
            if (votes[i] is { } vote)
            {
                cast++;
                tally[vote] = tally.GetValueOrDefault(vote) + 1;
            }
        }

        if (cast == 0 || cast < players)
        {
            return false;
        }

        int best = 0;
        foreach (var count in tally.Values)
        {
            best = Math.Max(best, count);
        }

        leaders.Clear();
        foreach (var (option, count) in tally)
        {
            if (count == best)
            {
                leaders.Add(option);
            }
        }

        if (leaders.Count > 1 && !breakTies)
        {
            return false;
        }

        winner = leaders[Random.Shared.Next(leaders.Count)];
        for (int i = 0; i < votes.Length && firstVoter < 0; i++)
        {
            if (slots[i] is not null && EqualityComparer<T?>.Default.Equals(votes[i], winner))
            {
                firstVoter = i;
            }
        }
        Clear();
        return true;
    }

    public void Write(NetDataWriter writer, NetPeer?[] slots, Action<NetDataWriter, T> writeVote)
    {
        int countPosition = writer.Length;
        writer.Put((byte)0);

        byte count = 0;
        for (int i = 0; i < votes.Length; i++)
        {
            if (slots[i] is not null && votes[i] is { } vote)
            {
                writer.Put((byte)i);
                writeVote(writer, vote);
                count++;
            }
        }

        writer.Data[countPosition] = count;
    }
}
