using System;
using System.Threading;

namespace ProbablyOverhaul.Gameplay;

internal static class GameplayRandom
{
    private static int seed = Environment.TickCount;
    [ThreadStatic] private static Random random;
    internal static Random Current => random ??= new Random(Interlocked.Increment(ref seed));
}
