namespace PaddockMaster.Core;

public sealed class SeededRandom
{
    private ulong _state;

    public SeededRandom(int seed)
        : this(unchecked((uint)seed)) { }

    public SeededRandom(uint seed)
    {
        _state = seed;
    }

    public ulong State => _state;

    public SeededRandom(ulong state)
    {
        _state = state;
    }

    public int NextInt(int minimumInclusive, int maximumExclusive)
    {
        if (minimumInclusive >= maximumExclusive)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumExclusive),
                "Maximum must be greater than minimum.");
        }

        ulong range = (ulong)(maximumExclusive - minimumInclusive);
        NextUInt64();
        return minimumInclusive + (int)(NextUInt64() % range);
    }

    private ulong NextUInt64()
    {
        _state += 0x9E3779B97F4A7C15UL;
        ulong value = _state;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }

    public Guid NextGuid()
    {
        ulong first = NextUInt64();
        ulong second = NextUInt64();
        byte[] bytes = new byte[16];
        for (int index = 0; index < 8; index++)
        {
            bytes[index] = (byte)(first >> (index * 8));
            bytes[index + 8] = (byte)(second >> (index * 8));
        }
        return new Guid(bytes);
    }

    public void AdvanceState(ulong state)
    {
        _state = state;
    }
}
