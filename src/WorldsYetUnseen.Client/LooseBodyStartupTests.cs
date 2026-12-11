using System.Numerics;
using Groundwork.Persistence;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal static class LooseBodyStartupTests
{
    private static readonly LooseSphereState Body = new(new(0,0,18), Quaternion.Identity, default, default);
    private static readonly LooseSphereSettings Settings = new(0.18,0.85,0.1);
    internal static void Run()
    {
        FreshStartupAndRejectedMembership();
        FullRestoreAndImmediateSave();
        Console.WriteLine("Loose body startup proof passed: committed bootstrap before pause/save; queued membership bounded across restore, rejection, retry and reset.");
    }
    private static void FreshStartupAndRejectedMembership()
    {
        using var host = new LooseBodyProofHost();
        var demo = new LooseBodyDemoState(host.Fleet);
        for (int i = 0; i < 3; i++) Check(demo.TryAdd(Body,Settings), "Initial drop");
        Check(!demo.Ready && demo.CommittedCount == 0 && demo.IntendedCount == 3, "Provisional start reported ready");
        Check(!host.Advance(reject:true) && !demo.Ready, "Rejected bootstrap enabled controls/save");
        Check(demo.IntendedCount == 3 && demo.HasPendingChanges, "Rejected bootstrap forgot queued membership");
        Check(host.Advance(), "Bootstrap retry"); demo.Adopted();
        Check(demo.Ready && demo.CommittedCount == 3 && !demo.HasPendingChanges, "Bootstrap did not establish committed state");
        PauseAndSave(host,demo,3);
        for (int i = 3; i < LooseBodyCheckpoint.MaximumBodies; i++) Check(demo.TryAdd(Body,Settings), "Queued drop");
        Check(!demo.TryAdd(Body,Settings) && demo.IntendedCount == 32 && demo.CommittedCount == 3, "Queued capacity ignored");
        Check(!demo.TryReset(), "Reset discarded pending drops");
        host.RevokeCoverage();
        Check(!host.Advance() && demo.IntendedCount == 32 && !demo.TryAdd(Body,Settings), "Canceled read lost queued capacity");
        Check(SaveCount(demo.CaptureCommitted()) == 3, "Canceled read changed saved membership");
        host.RestoreCoverage();
        Check(!host.Advance(reject:true), "Rejected full candidate accepted");
        Check(demo.IntendedCount == 32 && !demo.TryAdd(Body,Settings), "Rejected commands lost capacity reservation");
        Check(SaveCount(demo.CaptureCommitted()) == 3, "Save serialized rejected candidate");
        Check(host.Advance(), "Full candidate retry"); demo.Adopted();
        Check(demo.CommittedCount == 32, "Full adoption overflowed snapshot capacity");
        Check(demo.TryReset(), "Committed reset");
        for(int i=0;i<3;i++) Check(demo.TryAdd(Body,Settings), "Reset drop");
        Check(!host.Advance(reject:true), "Rejected reset accepted");
        Check(demo.IntendedCount == 3 && !demo.TryReset(), "Rejected reset lost pending membership");
        Check(SaveCount(demo.CaptureCommitted()) == 32, "Rejected reset changed saved membership");
        Check(host.Advance(), "Reset retry"); demo.Adopted();
        Check(demo.CommittedCount == 3 && demo.IntendedCount == 3, "Reset retry changed admitted membership");
    }
    private static void FullRestoreAndImmediateSave()
    {
        using var host = new LooseBodyProofHost();
        var demo = new LooseBodyDemoState(host.Fleet);
        var saved = new LooseBodySnapshot[LooseBodyCheckpoint.MaximumBodies];
        for(int i=0;i<saved.Length;i++) saved[i] = new(new(i,17),Body,Settings,0,false,VolumeQueryStatus.Clear);
        Check(demo.TryRestore(saved), "Full restore queue");
        Check(!demo.Ready && demo.CommittedCount == 0 && demo.IntendedCount == 32 && !demo.TryAdd(Body,Settings), "Full pending restore allowed 33rd drop");
        Check(!host.Advance(reject:true) && !demo.Ready && !demo.TryAdd(Body,Settings), "Rejected restore released capacity or save gate");
        Check(host.Advance(), "Restore retry"); demo.Adopted();
        Check(demo.CommittedCount == 32 && !demo.TryAdd(Body,Settings), "Adopted full restore allowed overflow");
        PauseAndSave(host,demo,32);
        for(int i=0;i<saved.Length;i++) Check(demo.Snapshots[i].Id == saved[i].Id, "Restore changed stable ID");
    }
    private static void PauseAndSave(LooseBodyProofHost host, LooseBodyDemoState demo, int expected)
    {
        // F5, F10 and session-menu Save share this exact registered production capture callback.
        Func<byte[]> capture = demo.CaptureCommitted;
        var before = capture();
        Check(!host.Advance(paused:true), "Immediate pause advanced physics");
        var f5 = capture(); var f10 = capture(); var menu = capture();
        Check(before.AsSpan().SequenceEqual(f5) && f5.AsSpan().SequenceEqual(f10) && f10.AsSpan().SequenceEqual(menu) &&
            SaveCount(menu) == expected, "Immediate paused save changed or omitted committed membership");
    }
    private static int SaveCount(byte[] bytes)
    {
        Check(LooseBodyCheckpoint.Read(bytes,out var bodies) == SaveGameValidation.Valid && bodies is not null,"Captured checkpoint invalid");
        return bodies!.Length;
    }
    private static void Check(bool success,string message) => LooseBodyProofHost.Check(success,message);
}
