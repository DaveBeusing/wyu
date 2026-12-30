using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class WorldInspectionProof
{
    internal static int Run(string? outputDirectory = null)
    {
        try
        {
            var output = outputDirectory is null ? Path.Combine(Path.GetTempPath(), "wyu-inspector-proof-" + Guid.NewGuid().ToString("N")) : Path.GetFullPath(outputDirectory);
            if (output.Length < 3 || !char.IsAsciiLetter(output[0]) || output[1] != ':' ||
                output[2] is not ('\\' or '/') || output.IndexOfAny(['%', '!', '"', '\r', '\n']) >= 0 ||
                Directory.Exists(output) || File.Exists(output))
                throw new ArgumentException("Inspector proof output must be a fresh local directory.");
            var canonical = VerifyPublishedAndRebase();
            VerifyReadStates();
            VerifyCanonical(canonical);
            VerifyConsoleFocus();
            VerifyAssets(canonical);
            VerifyExport(output, canonical);
            VerifyNamespace(output, WorldInspection.Serialize(canonical, "fixed-point"));
            WorldInspectionNamespaceProof.Verify(output, WorldInspection.Serialize(canonical, "fixed-point"));
            WorldInspectionExport.WriteBytes(output, "canonical-fixture.json", WorldInspection.Serialize(canonical, "fixed-point"));
            Console.WriteLine("PASS: world inspector committed reads, rebase, missing/stale/held/terminal, canonical export and bounded metadata.");
            Console.WriteLine($"Canonical fixture SHA256 {WorldInspection.Hash(WorldInspection.Serialize(canonical, "fixed-point"))}");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static WorldInspectionSnapshot VerifyPublishedAndRebase()
    {
        using var host = new LooseBodyProofHost();
        var first = ReadUnchanged(host, new(0, 0, 16));
        Check(first is { State: WorldInspectionState.Ready, Material: 1, Stride: 1, TerrainRevision: 1 }, "Actual published surface not projected.");
        var bytes = WorldInspection.Serialize(first, "fixed-point");
        Check(host.Terrain.View.Frame.TryRebase(new(32, 0, 16), out var frame), "Rebase fixture not admitted.");
        host.RebaseInspection(frame);
        var rebased = ReadUnchanged(host, new(0, 0, 16));
        Check(rebased.TerrainRevision == first.TerrainRevision && WorldInspection.Serialize(rebased, "fixed-point").AsSpan().SequenceEqual(bytes),
            "Canonical point/revision changed after actual presentation rebase.");
        host.ReplaceTerrain(16, material: 2);
        var replaced = ReadUnchanged(host, new(0, 0, 16));
        Check(replaced.Material == 2 && replaced.TerrainRevision == 2, "Inspector substituted procedural material for published replacement material.");
        return first;
    }

    private static void VerifyReadStates()
    {
        using var host = new LooseBodyProofHost();
        var point = new PlanetVector(0, 0, 16);
        var info = ((VolumeWorldRoot)host.World.Publication.Committed.Read().Root).Terrain;
        using (var lease = host.Terrain.TryRead() ?? throw new InvalidOperationException("Missing fixture lease."))
        {
            var invalid = WorldInspection.Capture(LooseBodyProofHost.InspectionDescriptor, "fixture", new(double.NaN, 0, 16), null, lease, info, WorldInspectionAssets.Unavailable);
            Check(invalid.State == WorldInspectionState.InvalidPoint, "Nonfinite point accepted.");
            var stale = WorldInspection.Capture(LooseBodyProofHost.InspectionDescriptor, "fixture", point, null, lease,
                info with { Generation = info.Generation + 1 }, WorldInspectionAssets.Unavailable);
            Check(stale is { State: WorldInspectionState.PublicationChanged, Material: null }, "Stale lease projected material.");
            var budget = WorldInspection.Capture(LooseBodyProofHost.InspectionDescriptor, "fixture", point, null, lease, info,
                WorldInspectionAssets.Unavailable, limits: new VolumeQueryLimits(1));
            Check(budget is { State: WorldInspectionState.BudgetHeld, Material: null }, "Budget exhaustion looked like empty or valid terrain.");
            var absent = WorldInspection.Capture(LooseBodyProofHost.InspectionDescriptor, "fixture", new(128, 0, 0), null, lease, info, WorldInspectionAssets.Unavailable);
            Check(absent is { State: WorldInspectionState.CoverageUnavailable, Material: null }, "Missing coverage invented material.");
            Check(host.Terrain.Statistics.Readers == host.InspectionOwnedReaders + 1, "Pure capture changed the caller-owned lease count.");
        }
        Check(host.Terrain.Statistics.Readers == host.InspectionOwnedReaders, "Caller-owned inspection lease did not release.");
        using (var pending = host.BeginInspectionPending())
        {
            var held = ReadUnchanged(host, point);
            Check(held is { State: WorldInspectionState.CoverageUnavailable, Material: null }, "Pending held view was reported ready.");
        }
        host.Terrain.Stop();
        var stopped = ReadUnchanged(host, point);
        Check(stopped is { State: WorldInspectionState.CoverageUnavailable, Material: null }, "Terminal view was reported ready.");
    }

    private static WorldInspectionSnapshot ReadUnchanged(LooseBodyProofHost host, PlanetVector point)
    {
        var before = host.World.Publication.Committed.Read();
        var root = (VolumeWorldRoot)before.Root;
        var samples = host.SourceSamples;
        var snapshot = WorldInspection.ReadCurrent(host.Terrain, host.World.Publication, LooseBodyProofHost.InspectionDescriptor,
            "fixture", point, null, root.Terrain, WorldInspectionAssets.Unavailable);
        var after = host.World.Publication.Committed.Read();
        Check(ReferenceEquals(before.Root, after.Root) && before.Stamp == after.Stamp, "Inspection mutated committed world data/tick.");
        Check(samples == host.SourceSamples, "Inspection issued extra density/material source requests.");
        while (host.Terrain.TryReadEvent(out var entry))
            Check(entry.Kind is not (VolumeEventKind.Admitted or VolumeEventKind.WorkReady), "Inspection admitted or executed terrain work.");
        Check(host.Terrain.Statistics.Readers == host.InspectionOwnedReaders, "Inspection changed reader ownership beyond the retained fixture frame.");
        return snapshot;
    }

    private static void VerifyCanonical(WorldInspectionSnapshot snapshot)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var first = WorldInspection.Serialize(snapshot, "fixed-point");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Check(first.AsSpan().SequenceEqual(WorldInspection.Serialize(snapshot, "fixed-point")), "Culture changed canonical fixture.");
            var negativeZero = snapshot with { RequestedPoint = new(-0.0, 0, 16) };
            Check(first.AsSpan().SequenceEqual(WorldInspection.Serialize(negativeZero, "fixed-point")), "Signed zero changed canonical fixture.");
            Check(!System.Text.Encoding.UTF8.GetString(first).Contains("generation", StringComparison.OrdinalIgnoreCase), "Presentation generation entered canonical fixture.");
            Reject(() => WorldInspection.Serialize(snapshot, "../escape"));
            Reject(() => WorldInspection.Serialize(snapshot with { RequestedPoint = new(double.PositiveInfinity, 0, 0) }, "fixed-point"));
            Reject(() => WorldInspection.Serialize(snapshot with { Profile = new string('x', 100_000) }, "fixed-point"));
            var planet = new ReferencePlanet(snapshot.World.WorldId, snapshot.World.Seed);
            var biomes = new ReferenceBiomes(planet);
            var canonicalPoint = new PlanetVector(0, ReferencePlanet.RadiusMeters, 0);
            Check(biomes.Evaluate(canonicalPoint) == new ReferenceBiomes(planet).Evaluate(canonicalPoint), "Canonical biome changed between readers.");
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    private static void VerifyAssets(WorldInspectionSnapshot snapshot)
    {
        var cooked = CookedStaticAsset.LoadProp("BoulderLod0", 2_500, 1.35f);
        D3D12PropAsset a = new(new(1, 1, 1.35f, 128, 18, 23), cooked.Mesh, cooked.Mesh);
        var first = WorldInspectionAssetCatalog.Read([a]);
        Check(first.State == "available" && first.Entries.Length == 1 && first.Entries[0].GeometrySha256 == cooked.GeometrySha256,
            "Already consumed manifest metadata unavailable or unbound.");
        var unrelated = RenderMesh.Create([new(0,0,0), new(1,0,0), new(0,1,0)], [0,1,2]);
        WorldInspectionAssetCatalog.Record(unrelated, new(new string('b', 64), new string('c', 64), 3, 1, false, 0));
        var after = WorldInspectionAssetCatalog.Read([a]);
        Check(WorldInspection.Serialize(snapshot with { Assets = first }, "assets").AsSpan().SequenceEqual(
            WorldInspection.Serialize(snapshot with { Assets = after }, "assets")), "Unrelated world asset polluted fixture.");
        D3D12PropAsset b = new(new(2, 1, 1.35f, 128, 18, 23), unrelated, unrelated);
        var ordered = WorldInspection.Serialize(snapshot with { Assets = WorldInspectionAssetCatalog.Read([a,b]) }, "assets");
        Check(ordered.AsSpan().SequenceEqual(WorldInspection.Serialize(snapshot with { Assets = WorldInspectionAssetCatalog.Read([b,a]) }, "assets")),
            "Binding order changed canonical asset metadata.");
        Check(WorldInspectionAssetCatalog.Read([]).State == "unavailable", "Empty world inherited prior manifest metadata.");
        Check(WorldInspectionAssetCatalog.Read(new D3D12PropAsset[17]).State == "metadata-limit", "Unbounded asset input accepted.");
    }

    private static void VerifyExport(string output, WorldInspectionSnapshot snapshot)
    {
        var profile = Path.Combine(output, "profile");
        var first = WorldInspectionExport.Write(profile, snapshot, "fixed-point");
        var second = WorldInspectionExport.Write(profile, snapshot, "fixed-point");
        Check(first == second, "Idempotent fixture export changed identity.");
        var path = Path.Combine(profile, "Reports", first.FileName);
        var expected = WorldInspection.Serialize(snapshot, "fixed-point");
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(expected), "Published bytes differ from canonical fixture.");
        Check(!Directory.EnumerateFiles(Path.Combine(profile, "Reports"), "*.tmp").Any(), "Temporary fixture leaked.");
        Reject(() => WorldInspectionExport.Write(profile, snapshot, "../../escape"));
        Reject(() => WorldInspectionExport.WriteBytes(profile, "../escape.json", expected));
        Reject(() => WorldInspectionExport.WriteBytes(profile, "large.json", new byte[WorldInspection.MaximumFixtureBytes + 1]));
        var occupied = Path.Combine(output, "occupied"); Directory.CreateDirectory(occupied);
        File.WriteAllText(Path.Combine(occupied, "fixture.json"), "original");
        Reject(() => WorldInspectionExport.WriteBytes(occupied, "fixture.json", expected));
        Check(File.ReadAllText(Path.Combine(occupied, "fixture.json")) == "original", "Export replaced an existing foreign file.");
        Reject(() => WorldInspectionExport.WriteBytes(@"\\localhost\unavailable-inspector-proof\Reports", "fixture.json", expected));
    }

    private static void VerifyConsoleFocus()
    {
        var calls = 0;
        var console = new WorldConsole([new("inspect", "inspect", "Read-only inspection", _ => { calls++; return "ok"; })], static () => KeyBindings.Standard);
        Check(console.Handle(Keys(InputControl.F3), focused: true, fits: true), "Console did not consume open.");
        console.Handle(Keys(InputControl.I, InputControl.N, InputControl.S, InputControl.P, InputControl.E, InputControl.C, InputControl.T), true, true);
        var lost = Keys(InputControl.Enter) with { Events = [new(InputEventKind.FocusCleared, InputDevice.Keyboard, InputControl.Enter, 0, 0, default, 0), .. Keys(InputControl.Enter).Events] };
        console.Handle(lost, true, true);
        Check(calls == 0, "Focus-cleared snapshot executed an inspector command.");
        console.Handle(Keys(InputControl.Enter), true, true);
        Check(calls == 1, "Fresh Enter did not execute exactly one command.");
        Check(console.Handle(Keys(InputControl.Escape), true, true) && console.View is null, "Console close leaked gameplay input.");

        static InputSnapshot Keys(params InputControl[] controls) => new(1,
            controls.Select((control, index) => new InputEvent(InputEventKind.Pressed, InputDevice.Keyboard, control,
                (ulong)index + 1, 0, default, 0)).ToImmutableArray(), controls.ToImmutableArray(), null, false);
    }

    private static void VerifyNamespace(string output, byte[] bytes)
    {
        var target = Path.Combine(output, "junction-target"); Directory.CreateDirectory(target);
        var sentinel = Path.Combine(target, "sentinel.txt"); File.WriteAllText(sentinel, "retained");
        var link = Path.Combine(output, "junction-alias");
        Link("/J", link, target);
        Reject(() => WorldInspectionExport.WriteBytes(Path.Combine(link, "Reports"), "fixture.json", bytes));
        Check(File.ReadAllText(sentinel) == "retained" && !Directory.Exists(Path.Combine(target, "Reports")), "Export traversed a junction.");
        var hardRoot = Path.Combine(output, "hardlink"); Directory.CreateDirectory(hardRoot);
        var original = Path.Combine(hardRoot, "original.json"); File.WriteAllText(original, "retained");
        Link("/H", Path.Combine(hardRoot, "fixture.json"), original);
        Reject(() => WorldInspectionExport.WriteBytes(hardRoot, "fixture.json", bytes));
        Check(File.ReadAllText(original) == "retained", "Export modified a hard-linked file.");

        static void Link(string kind, string link, string target)
        {
            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                Arguments = $"/d /c mklink {kind} \"{link}\" \"{target}\"",
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using var child = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Link fixture did not start.");
            var stdout = child.StandardOutput.ReadToEnd(); var stderr = child.StandardError.ReadToEnd();
            child.WaitForExit();
            Check(child.ExitCode == 0, $"Link fixture unavailable: {stdout} {stderr}");
        }
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException) { return; }
        throw new InvalidOperationException("Malformed/unsafe inspection input was accepted.");
    }
    private static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
}
