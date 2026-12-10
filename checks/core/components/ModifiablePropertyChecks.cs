using System;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Components;

internal static class ModifiablePropertyChecks
{
    internal static void Run()
    {
        int reductions = 0, changes = 0;
        var stat = new ModifiableProperty<int>(1, (total, digit) => { reductions++; return checked(total * 10 + digit); });
        stat.Changed += (previous, current) => { Check(stat.Value == current && previous != current, "notify after commit"); changes++; };
        IWritableBaseProperty<int> writable = stat;
        IModifiableProperty<int> view = writable;
        var first = new object();
        var second = new object();
        view.SetModifier(first, 2);
        view.SetModifier(second, 3);
        view.SetModifier(first, 4);
        writable.SetBase(2);
        Check(view.Value == 243 && changes == 4, "replace one source in place and change base under active contributions");
        Expect<OverflowException>(() => view.SetModifier(first, int.MaxValue));
        Expect<OverflowException>(() => writable.SetBase(int.MaxValue));
        view.RemoveModifier(new object());
        Check(writable.BaseValue == 2 && view.Value == 243 && changes == 4, "failed writes preserve sources, base and result");
        int calls = reductions;
        const int reads = 100_000, expected = 243;
        int sum = ReadRepeatedly(view, reads);
        Check(sum == expected * reads, $"Cached reads: expected sum {expected * reads}, observed {sum}.");
        Check(reductions == calls, $"Cached reads: expected 0 reducer calls, observed {reductions - calls}.");
        view.RemoveModifier(second);
        Check(view.Value == 24, "prior rejected replacement left the original source intact");
        view.RemoveModifier(first);
        writable.SetBase(2);
        Check(view.Value == 2 && changes == 6, "last removal returns to base, unchanged result is silent");
    }

    internal static void MeasureReads()
    {
        int reductions = 0;
        var property = new ModifiableProperty<int>(2, (total, digit) => { reductions++; return checked(total * 10 + digit); });
        property.SetModifier(new object(), 4);
        property.SetModifier(new object(), 3);
        const int reads = 100_000, expected = 243;
        for (int i = 0; i < 8; i++) _ = ReadRepeatedly(property, reads);
        _ = GC.GetAllocatedBytesForCurrentThread();
        int calls = reductions;
        long start = GC.GetAllocatedBytesForCurrentThread();
        int sum = ReadRepeatedly(property, reads);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(sum == expected * reads, $"Performance probe: expected sum {expected * reads}, observed {sum}.");
        Check(reductions == calls, $"Performance probe: expected 0 reducer calls, observed {reductions - calls}.");
        Check(bytes == 0, $"Performance probe: expected 0 allocated bytes, observed {bytes}.");
        Console.WriteLine($"Cached modifier reads: {reads} reads, {reductions - calls} reducer calls, {bytes} B; {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ReadRepeatedly(IModifiableProperty<int> property, int count)
    {
        int sum = 0;
        for (int i = 0; i < count; i++) sum += property.Value;
        return sum;
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action operation) where T : Exception
    {
        try { operation(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
}
