using System;

static class Program
{
    static void Main()
    {
        SettingsChecks.Run();
        AssetQueueChecks.Run();
        ParallelChecks.Run();
        RuntimeChecks.Run();
        PerkChecks.Run();
        Console.WriteLine($"PASS settings, parallel factory, runtime and perk checks. offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}; no Unity binding, old API replacement or game FPS claim.");
    }
}
static class Verify
{
    internal static int Count;
    internal static void That(bool condition, string message)
    { Count++; if (!condition) throw new Exception(message); }
    internal static void Throws<T>(Action action) where T : Exception
    { try { action(); } catch (T) { Count++; return; } throw new Exception("Expected " + typeof(T).Name); }
}
