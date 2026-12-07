namespace SkipMaster.Core;

//весь рандом идёт через это, чтобы в тестах подсунуть свою последовательность
public interface IRandomSource
{
    //число от 0 до maxExclusive - 1
    int Next(int maxExclusive);
}

//обычный рандом поверх System.Random
public sealed class SystemRandomSource(Random random) : IRandomSource
{
    public SystemRandomSource(int seed) : this(new Random(seed))
    {
    }

    public int Next(int maxExclusive) => random.Next(maxExclusive);
}
