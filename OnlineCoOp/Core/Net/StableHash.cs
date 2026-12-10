namespace Teuria.OnlineCoOp;

public struct StableHash
{
    private const uint Offset = 2166136261;
    private const uint Prime = 16777619;

    public uint Value { get; private set; }

    public static StableHash Create() => new() { Value = Offset };

    public void Add(int value)
    {
        uint v = Value;
        for (int shift = 0; shift < 32; shift += 8)
        {
            v = (v ^ (byte)(value >> shift)) * Prime;
        }
        Value = v;
    }

    public void Add(uint value) => Add(unchecked((int)value));

    public void Add(bool value) => Add(value ? 1 : 0);

    public void Add(string? value)
    {
        if (value is null)
        {
            Add(-1);
            return;
        }

        Add(value.Length);
        foreach (char c in value)
        {
            Add(c);
        }
    }
}
