using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
long[] idle = new long[24], positive = new long[24], concurrent = new long[128];
// Whether the collector paused, or started a collection, inside each concurrent window.
bool[] concurrentPaused = new bool[128], concurrentStarted = new bool[128];
for (int i = 0; i < idle.Length; i++) idle[i] = EmptyWindow();
for (int i = 0; i < positive.Length; i++) positive[i] = AllocatingWindow();
int ready = 0;
var worker = new Thread(() =>
{
    var retained = new byte[8][];
    for (int i = 0; i < 80; i++)
    {
        retained[i % retained.Length] = new byte[1024 * 1024];
        Volatile.Write(ref ready, 1);
        GC.Collect(2, GCCollectionMode.Forced, blocking: false, compacting: false);
        Thread.Sleep(2);
    }
    GC.KeepAlive(retained);
});
worker.Start();
while (Volatile.Read(ref ready) == 0) Thread.SpinWait(32);
for (int i = 0; i < concurrent.Length; i++)
{
    var anchor = MakeAnchor();
    int collections = GC.CollectionCount(0);
    var paused = GC.GetTotalPauseDuration();
    concurrent[i] = EmptyWindow();
    concurrentPaused[i] = GC.GetTotalPauseDuration() != paused;
    concurrentStarted[i] = GC.CollectionCount(0) != collections;
    GC.KeepAlive(anchor);
}
worker.Join();
Console.WriteLine(JsonSerializer.Serialize(new { runtime = Environment.Version.ToString(), architecture = RuntimeInformation.ProcessArchitecture.ToString(), serverGC = System.Runtime.GCSettings.IsServerGC, idle, positive, concurrent, concurrentPaused, concurrentStarted }));
[MethodImpl(MethodImplOptions.NoInlining)]
static long EmptyWindow()
{
    var initial = GC.GetAllocatedBytesForCurrentThread();
    Thread.SpinWait(64000);
    return GC.GetAllocatedBytesForCurrentThread() - initial;
}
[MethodImpl(MethodImplOptions.NoInlining)]
static object MakeAnchor() => new byte[53];
[MethodImpl(MethodImplOptions.NoInlining)]
static long AllocatingWindow()
{
    var initial = GC.GetAllocatedBytesForCurrentThread();
    var anchor = MakeAnchor();
    var delta = GC.GetAllocatedBytesForCurrentThread() - initial;
    GC.KeepAlive(anchor);
    return delta;
}
