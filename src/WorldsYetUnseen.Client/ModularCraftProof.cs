using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Groundwork.Physics.Bepu;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class ModularCraftProof
{
    private const int Ticks = 10000;
    private static readonly JsonSerializerOptions ReportOptions = new() { WriteIndented = true };
    internal static Task<int> RunAsync(string[] args)
    {
        bool verifyOnly = false; string? output = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--modular-craft-proof") continue;
            if (args[i] == "--verify-only") { verifyOnly = true; continue; }
            if (args[i] == "--output" && i + 1 < args.Length) { output = args[++i]; continue; }
            throw new ArgumentException("Usage: --modular-craft-proof [--verify-only] [--output path]");
        }
        CraftCheckpointTests.Run();
        string directory = Path.GetDirectoryName(Path.GetFullPath(output ?? Path.Combine(Path.GetTempPath(), "wyu-modular-craft-proof", "report.json")))!;
        Directory.CreateDirectory(directory);
        var first = Replay(directory, "first", renderRebase: true, recreate: false); var second = Replay(directory, "second", renderRebase: false, recreate: true);
        Require(first.Hash == second.Hash, "Same-build craft replay mismatch");
        object? measurement = null;
        if (!verifyOnly)
        {
            var samples = new double[50000]; var caller = new long[5]; var worker = new long[5]; var pool = new long[5];
            for (int repetition = 0; repetition < 5; repetition++)
            {
                var host = new ModularCraftProofHost();
                try
                {
                for (int tick = 0; tick < 256; tick++) Advance(ref host, tick, directory, "warm", recreate: true);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int tick = 0; tick < Ticks; tick++)
                {
                    long start = Stopwatch.GetTimestamp(); Advance(ref host, tick + 256, directory, "measure", recreate: true);
                    samples[repetition * Ticks + tick] = (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency;
                    worker[repetition] += host.Last.WorkerAllocatedBytes;
                    pool[repetition] = Math.Max(pool[repetition], host.Last.PoolCapacityBytes);
                }
                caller[repetition] = GC.GetAllocatedBytesForCurrentThread() - before;
                } finally { host.Dispose(); }
            }
            string rawPath = Path.Combine(directory, "craft-samples.csv.gz");
            using (var file = File.Create(rawPath)) using (var zip = new GZipStream(file, CompressionLevel.SmallestSize)) using (var writer = new StreamWriter(zip))
            {
                writer.WriteLine("repetition,inputTick,nanoseconds");
                for (int i = 0; i < samples.Length; i++) writer.WriteLine($"{i / Ticks + 1},{i % Ticks + 256},{samples[i].ToString("R", System.Globalization.CultureInfo.InvariantCulture)}");
            }
            Array.Sort(samples);
            measurement = new { repetitions = 5, warmupTicks = 256, measuredTicksPerRepetition = Ticks,
                unit = "nanoseconds per complete serialized craft host step", p50 = samples[24999], p95 = samples[47499], p99 = samples[49499], max = samples[^1],
                callerAllocatedBytes = caller, solverWorkerAllocatedBytes = worker, solverPoolHighWaterBytes = pool,
                rawSamples = Path.GetFileName(rawPath), rawSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(rawPath))) };
        }
        using var process = Process.GetCurrentProcess(); process.Refresh();
        var report = new { schema = "wyu.modular-craft.v1", verifyOnly,
            build = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            runtime = RuntimeInformation.FrameworkDescription, os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            groundworkVersion = "0.1.0-dev.47511523128.1", groundworkSource = "915cdde64c62f0c9349320851f7fece8c27ee853",
            groundworkManifestSha256 = "910C42ACBC2F27E2B7D82A91D4BA3948990412013609090ED57A625E0ADB466C",
            first, second, measurement,
            admittedScene = new { bodies = 1, colliderChildren = 6, constraints = 0, fixedStepHz = 60,
                solverMaximumBodies = SolverAdapter.MaximumBodies, solverMaximumChildren = SolverAdapter.MaximumChildren,
                solverMaximumConstraints = SolverAdapter.MaximumConstraints, solverMaximumTerrainTriangles = SolverAdapter.MaximumTerrainTriangles,
                solverMaximumScannedTriangles = SolverAdapter.MaximumScannedTriangles, solverMaximumContacts = SolverAdapter.MaximumContacts,
                retainedPoolCeilingBytes = 16 * 1024 * 1024, hardTransientByteQuota = false },
            processPeak = new { workingSetBytes = process.PeakWorkingSet64, pagedMemoryBytes = process.PeakPagedMemorySize64 },
            quantization = new { positionMeters = 1e-4, orientation = 1e-6, momentum = 1e-4, energy = "exact integer millijoules", rounding = "ties-to-even", encoding = "little-endian int64 SHA-256" },
            scope = "Manual prescribed six-module craft, real Core root commits and dedicated solver owner; finite slab at 1m/s2 proof gravity. Native installed route uses planetary gravity separately. No flight computer or production qualification.",
            notes = "Diagnostic observations, not approved timing budgets. Caller and solver-thread allocations are separate; process peaks include terrain, runtime, JIT, both replays, measurement arrays and output processing. Edit/restoration and checkpoint operations are included in timed scenario events. Read/commit holds preserve body and charge. No incremental-physics peak or zero-allocation claim." };
        string json = JsonSerializer.Serialize(report, ReportOptions);
        if (output is not null) File.WriteAllText(Path.GetFullPath(output), json + Environment.NewLine);
        Console.WriteLine(json); return Task.FromResult(0);
    }

    private static ReplayResult Replay(string directory, string name, bool renderRebase, bool recreate)
    {
        var host = new ModularCraftProofHost(); using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
        var frame = PlanetLocalFrame.Create(host.State.Body.Anchor); int rebases = 0, accepted = 0, paused = 0, held = 0, rejected = 0;
        int maxContacts = 0, maxScanned = 0, maxSweeps = 0; long maxPool = 0;
        for (int tick = 0; tick < Ticks; tick++)
        {
            bool applied = Advance(ref host, tick, directory, name, recreate);
            maxContacts = Math.Max(maxContacts, host.Last.Contacts);
            maxScanned = Math.Max(maxScanned, host.Last.ScannedTriangles);
            maxSweeps = Math.Max(maxSweeps, host.Last.TerrainSweeps);
            maxPool = Math.Max(maxPool, host.Last.PoolCapacityBytes);
            Require(host.Last.Contacts <= SolverAdapter.MaximumContacts && host.Last.ScannedTriangles <= SolverAdapter.MaximumScannedTriangles &&
                host.Last.PoolCapacityBytes <= 16 * 1024 * 1024, "Published solver work or retained pool limit exceeded");
            if (applied) accepted++; else if (host.LastReason == "paused") paused++; else if (host.LastReason == "publication-rejected") rejected++; else held++;
            if (renderRebase && tick % 100 == 0 && tick is not (>= 3000 and < 3020) && frame.TryRebase(new(host.State.Body.Anchor.X + (tick / 100 % 2 == 0 ? 32 : -32), 0, host.State.Body.Anchor.Z), out var next)) { host.Rebase(next); frame = next; rebases++; }
            Append(hash, tick); Append(hash, applied ? 1 : 0); Append(hash, host.State.EnergyMilliJoules);
            var s = host.State.Body; Append(hash, checked((long)s.BodyId)); Append(hash, checked((long)s.Revision)); Append(hash, checked((long)s.Tick));
            Vector(hash, s.Anchor, 1e-4); Number(hash,s.Orientation.X,1e-6);Number(hash,s.Orientation.Y,1e-6);Number(hash,s.Orientation.Z,1e-6);Number(hash,s.Orientation.W,1e-6);
            Vector(hash,s.LinearMomentum,1e-4);Vector(hash,s.AngularMomentum,1e-4);
        }
        Require(accepted > 9000 && paused == 100 && held >= 40 && rejected == 10, "Replay did not exercise required states");
        Require(!renderRebase || rebases > 0, "No actual presentation rebase");
        Require(host.State.EnergyMilliJoules == ModularCraftFixture.MaximumEnergyMilliJoules - host.AcceptedDebit, "Movement/debit ledger diverged");
        return new(Convert.ToHexString(hash.GetHashAndReset()), accepted, paused, held, rejected, rebases, host.State.EnergyMilliJoules, host.AcceptedDebit, host.State.Body.Tick, recreate, maxContacts, maxScanned, maxSweeps, maxPool);
        } finally { host.Dispose(); }
    }

    private static bool Advance(ref ModularCraftProofHost host, int tick, string directory, string name, bool recreate)
    {
        if (tick == 2000) host.ReplaceTerrain(18);
        if (tick == 2020) host.ReplaceTerrain(16);
        if (tick == 3000) host.RevokeCoverage();
        if (tick == 3020) host.RestoreCoverage();
        if (tick == 5000 && recreate) host = host.SaveAndRecreate(Path.Combine(directory, name + "-world-checkpoint.bin"));
        int phase = tick % 600;
        var command = phase switch { < 30 => ModularCraftCommand.Forward, < 60 => ModularCraftCommand.Backward,
            < 80 => ModularCraftCommand.YawLeft, < 100 => ModularCraftCommand.YawRight, < 108 => ModularCraftCommand.Up, _ => ModularCraftCommand.None };
        return host.Advance(command, new(0,0,-1), paused: tick is >= 4000 and < 4100, reject: tick is >= 3600 and < 3610);
    }

    private static void Append(IncrementalHash h,long value) { Span<byte>b=stackalloc byte[8];BinaryPrimitives.WriteInt64LittleEndian(b,value);h.AppendData(b); }
    private static void Number(IncrementalHash h,double value,double quantum)=>Append(h,checked((long)Math.Round(value/quantum,MidpointRounding.ToEven)));
    private static void Vector(IncrementalHash h,PlanetVector v,double quantum) { Number(h,v.X,quantum);Number(h,v.Y,quantum);Number(h,v.Z,quantum); }
    private static void Require(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }
    private sealed record ReplayResult(string Hash,int Accepted,int Paused,int Held,int Rejected,int RenderRebases,long FinalEnergyMilliJoules,long AcceptedDebitMilliJoules,ulong AcceptedBodyTicks,bool RecreatedFromFullCheckpoint,int MaximumContacts,int MaximumScannedTriangles,int MaximumTerrainSweeps,long MaximumRetainedPoolBytes);
}
