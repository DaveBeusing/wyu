using System.Numerics;
using Groundwork.Persistence;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class VolumeAuroraProof
{
    internal static int Run()
    {
        try
        {
            var planet = new ReferencePlanet(new Guid("8a11e630-9070-4fc7-b38b-44131254ca04"), 42);
            var eye = new PlanetVector(16, 4100, 16);
            var options = VolumeAuroraOptions.Parse([]);
            Require(options.PreviewActivity is null && options.ContinueSlot is null && !options.PreviewNight && !options.SkyView && !options.FreeTestWorld,
                "Default Aurora launch must retain the ordinary selector and presentation.");
            ulong tick = 28 * AuroraSchedule.TicksPerDay + 27_000;
            const double fraction = .5;
            var inputSky = ReferenceSky.Create(eye, Vector3.UnitZ, Vector3.UnitY, 1, 42, tick, fraction, 0) with { Celestial = null };
            var sky = VolumeAuroraProfile.SelectBackground(inputSky, tick, fraction);
            Require(sky.Celestial == ReferenceNightSky.Create(tick, fraction) &&
                sky.Celestial is { StarRadiance: > 0, BackgroundRadiance: > 0, Catalogue: RenderCelestialCatalogue.BrightStarsJ2000V1 },
                "Aurora preview did not select the real existing nonzero catalogue/background recipe.");
            Require((sky with { Celestial = null }) == inputSky,
                "Catalogue selection changed the actual eye, sun or other sky inputs.");
            var existingBackground = sky with { Celestial = new(Quaternion.Identity, .7f, .4f) };
            Require(VolumeAuroraProfile.SelectBackground(existingBackground, tick + 9_000, .25) == existingBackground,
                "Explicit existing celestial inputs were replaced.");
            var applied = VolumeAuroraProfile.Apply(sky, 42, tick, fraction, options);
            var state = VolumeAuroraProfile.Evaluate(42, tick, fraction, sky.EyeMeters, options);
            var altitude = Vector3.Dot(Vector3.Normalize(sky.EyeMeters), ReferenceWeather.SunDirection(tick, fraction));
            Require(state == AuroraSchedule.Evaluate(42, tick, fraction, altitude), "Actual saved clock/local solar altitude changed.");
            Require(state.Phase == AuroraVisualPhase.FirstWarningNight && state.Activity > 0, "Warning-night mapping failed.");
            Require(applied.Aurora is { } aurora && aurora.SimulationTimeSeconds == state.SimulationTimeSeconds &&
                aurora.Seed == state.Seed && aurora.Activity == state.Activity && aurora.BaseAltitudeMeters == 128 &&
                aurora.ThicknessMeters == 96 && Math.Abs(aurora.MagneticToPlanet.LengthSquared() - 1) < .00001,
                "Finite immutable Aurora inputs failed.");
            Require(applied.Optical is { VolumeSky: true, ReferenceBody: false } &&
                applied.AtmosphereRadiusMeters == sky.AtmosphereRadiusMeters,
                "Playable sky must request Volume coverage, never fixed-body authority.");
            Require(VolumeAuroraProfile.Apply(sky, 42, tick, fraction, options) == applied,
                "Repeating a paused world clock changed the field.");
            Require(VolumeAuroraProfile.Apply(sky with { SunDirection = Vector3.UnitY }, 42, tick, fraction, options).Aurora == applied.Aurora,
                "Presentation lighting substituted a hazard or animation clock.");
            const ulong visualTick = 9_000;
            const double visualFraction = .25;
            var presentationBackground = VolumeAuroraProfile.SelectBackground(inputSky, visualTick, visualFraction);
            var separatedClocks = VolumeAuroraProfile.Apply(presentationBackground, 42, tick, fraction, options);
            Require(separatedClocks.Celestial == ReferenceNightSky.Create(visualTick, visualFraction) &&
                separatedClocks.Aurora == applied.Aurora && separatedClocks.EyeMeters == inputSky.EyeMeters &&
                separatedClocks.SunDirection == inputSky.SunDirection,
                "Presentation catalogue time replaced saved Aurora time or changed eye/sun inputs.");
            const string slotId = "13790000000000000000000000000001";
            var shortcuts = VolumeAuroraOptions.Parse(["--sky-view", "--continue", slotId, "--preview-activity", "0.8", "--preview-night"]);
            var reordered = VolumeAuroraOptions.Parse(["--preview-night", "--preview-activity", "0.8", "--continue", slotId, "--sky-view"]);
            Require(shortcuts == reordered && shortcuts.ContinueSlot == Guid.ParseExact(slotId, "N") &&
                shortcuts.PreviewNight && shortcuts.SkyView && shortcuts.PreviewActivity == .8f,
                "Unique startup options were not order-independent.");
            var freeOptions = VolumeAuroraOptions.Parse(["--free-test-world", "--preview-night", "--continue", slotId]);
            Require(freeOptions.FreeTestWorld && freeOptions.PreviewNight && freeOptions.ContinueSlot == Guid.ParseExact(slotId, "N") &&
                freeOptions == VolumeAuroraOptions.Parse(["--continue", slotId, "--preview-night", "--free-test-world"]),
                "Explicit Free Test World options were not retained independently of option order.");
            options.RequireHostMode(false);
            freeOptions.RequireHostMode(true);
            foreach (var mismatch in new[] { (Options: options, Actual: true), (Options: freeOptions, Actual: false) })
            {
                var rejected = false;
                try { mismatch.Options.RequireHostMode(mismatch.Actual); } catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "Aurora silently changed the requested ordinary/test world mode.");
            }
            var rootOverrideRejected = false;
            try
            {
                GameHost.RunExplorationAsync(null, false, null, CancellationToken.None,
                    saveRoot: Path.Combine(Path.GetTempPath(), "v2"), freeTestWorld: true, volumeAurora: freeOptions)
                    .GetAwaiter().GetResult();
            }
            catch (InvalidOperationException) { rootOverrideRejected = true; }
            Require(rootOverrideRejected, "Aurora accepted a root override that could reinterpret an ordinary save as test mode.");
            VerifyWorldRootIsolation(options, freeOptions);
            var nightBackground = VolumeAuroraProfile.SelectBackground(inputSky, ReferenceWeather.InitialTick + 18_000, 0);
            var nightShortcutSky = VolumeAuroraProfile.Apply(nightBackground, 42, tick, fraction, options);
            Require(nightShortcutSky.Celestial == ReferenceNightSky.Create(ReferenceWeather.InitialTick + 18_000, 0) &&
                nightShortcutSky.Aurora == applied.Aurora,
                "Night startup presentation replaced the saved actual Aurora clock.");
            var preview = VolumeAuroraOptions.Parse(["--preview-activity", "0.8"]);
            var previewSky = VolumeAuroraProfile.Apply(sky, 42, tick, fraction, preview);
            Require(previewSky.Aurora is { Activity: .8f } &&
                previewSky.Aurora.Value.SimulationTimeSeconds == applied.Aurora!.Value.SimulationTimeSeconds,
                "Explicit activity preview changed simulation time.");
            foreach (var invalid in new[] { new[] { "--preview-activity", "NaN" }, new[] { "--preview-activity", "1.1" },
                new[] { "--tick", "999" }, new[] { "--preview-activity" }, new[] { "--continue" },
                new[] { "--continue", "00000000000000000000000000000000" }, new[] { "--continue", "../world" },
                new[] { "--continue", "C:/world" }, new[] { "--continue", " " + slotId },
                new[] { "--continue", "13790000-0000-0000-0000-000000000001" },
                new[] { "--continue", slotId, "--continue", slotId }, new[] { "--preview-night", "--preview-night" },
                new[] { "--sky-view", "--sky-view" }, new[] { "--free-test-world", "--free-test-world" },
                new[] { "--free-test-world", "1" }, new[] { "--preview-activity", "0.5", "--preview-activity", "0.8" },
                new[] { "--preview-night", "1" }, new[] { "--unknown" } })
            {
                bool rejected = false;
                try { VolumeAuroraOptions.Parse(invalid); } catch (ArgumentException) { rejected = true; }
                Require(rejected, "Unsupported Aurora options were accepted.");
            }
            var ordinary = VolumeStreamingSelection.Select(planet.Descriptor, eye, new(1, 0, 0));
            var selected = VolumeAuroraProfile.Select(planet.Descriptor, eye, new(1, 0, 0), 8);
            Require(ordinary.Width == 4 && selected.Width == 4 && selected.Requests.Length == 64 &&
                selected.Requests.ToArray().All(request => request.Stride == 1) && selected.SupportCells == ordinary.SupportCells,
                "Fine coverage must be an explicit actual 64-brick selection, not fictitious support interest.");
            Require(VolumeStreamingCoordinator.RequiredCpuBytes(selected, VolumeAuroraProfile.MeshBudgetBytes) >
                VolumeStreamingCoordinator.RequiredCpuBytes(ordinary, 10 * 1024 * 1024),
                "Actual fine mesh and brick storage were not precharged.");
            VerifyCenteredFineWindow(planet);
            Require(VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.Disabled, true, options).Contains("inactive / no optical emission", StringComparison.Ordinal),
                "Normal inactive Aurora was mislabeled as fallback failure.");
            Require(VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.ReadyRasterSky, true, options).Contains("certified sky tiles", StringComparison.Ordinal) &&
                !VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.ReadyRasterSky, false, options).Contains("| certified sky tiles", StringComparison.Ordinal),
                "Ready sky tiles require actual submitted frame/fence status.");
            Require(VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.UnsupportedCoverage, true, options).Contains("legacy sky fallback", StringComparison.Ordinal) &&
                VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.LegacyFallback, true, options).Contains("legacy sky fallback", StringComparison.Ordinal),
                "Unavailable coverage was mislabeled as ready or ordinary inactivity.");
            Require(VolumeAuroraProfile.FormatStatus(null, false, options).Contains("waiting for renderer status", StringComparison.Ordinal) &&
                VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.Disabled, false, preview).Contains("Aurora activity preview", StringComparison.Ordinal),
                "Missing observations or explicit preview were not identified.");
            Require(VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.UnsupportedCoverage, true, options, "NearClipCoverageUnavailable").Contains(
                "legacy sky fallback | UnsupportedCoverage | reason=NearClipCoverageUnavailable", StringComparison.Ordinal),
                "Actual readonly fallback reason was hidden by generic availability formatting.");
            Require(!VolumeAuroraProfile.FormatStatus(null, false, options, "NearClipCoverageUnavailable").Contains("reason=", StringComparison.Ordinal),
                "Missing observations invented a concrete fallback reason.");
            VerifySavedClock(planet.Descriptor, tick, sky, options, applied);
            GameHost.VerifyAuroraStartupAdmission();
            Console.WriteLine("PASS: playable Volume Aurora actual clock/save roundtrip, schedule/preview separation, finite sky profile, production 64-brick startup admission/negative controls and 512-brick lease-accounting regression; no native window or GPU created.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Playable Volume Aurora contract failed: {error.Message}");
            return 1;
        }
    }

    private static void VerifyCenteredFineWindow(ReferencePlanet planet)
    {
        // Sanitized planning regression: the old floor-anchored upper face is
        // below this source's conservative meshing envelope at this phase.
        // Neither the interval nor the selected box grants optical authority.
        var position = new PlanetVector(19, 4122, 45);
        var heading = new PlanetVector(1, 0, 0);
        var old = VolumeStreamingSelection.Select(planet.Descriptor, position, heading).WithFineMeshes();
        var centered = VolumeAuroraProfile.Select(planet.Descriptor, position, heading, 8);
        var maximumUnits = checked(-planet.Field.GetDensityInterval(default, default).Minimum);
        var negativeCells = Math.BitIncrement(Math.ScaleB((double)checked(maximumUnits + 1), -8));
        var meshEnvelope = Math.BitIncrement((negativeCells + 8) * planet.Descriptor.CellSizeMeters);
        Require(Upper(old).Y - 1 < meshEnvelope && Upper(centered).Y - 1 > meshEnvelope,
            "Nearest-centred window did not correct the source-envelope alignment gap.");
        Require(VolumeStreamingCoordinator.RequiredCpuBytes(centered, VolumeAuroraProfile.MeshBudgetBytes) ==
            VolumeStreamingCoordinator.RequiredCpuBytes(old, VolumeAuroraProfile.MeshBudgetBytes),
            "Recentring changed the complete-window precharge or caller mesh budget.");

        foreach (var phase in new[] { -64.500001, -64.5, -48.500001, -48.5, -16.500001, -16.5,
                     15.499999, 15.5, 15.500001, 47.5, 79.5 })
        {
            var actual = new PlanetVector(phase, -phase, phase / 2);
            var window = VolumeAuroraProfile.Select(planet.Descriptor, actual, heading, 8);
            var vertex = planet.Descriptor.SampleAt(actual).Vertex;
            var low = window.Minimum.Vertex(0, 0, 0);
            var high = Upper(window);
            Require(window.Width == 4 && window.MeshCount == 8 && window.Requests.Length == 64 &&
                window.SupportCells == 8 && window.Requests.ToArray().All(request => request.Stride == 1),
                "Recentring changed the compact fine geometry or protected support halo.");
            Require(vertex.X - low.X >= 47 && high.X - vertex.X >= 47 &&
                vertex.Y - low.Y >= 47 && high.Y - vertex.Y >= 47 &&
                vertex.Z - low.Z >= 47 && high.Z - vertex.Z >= 47,
                "Nearest-centred window lost actual-player support at a signed half-cell/brick boundary.");
            // Restore/flight uses a midpoint of two protected positions with a
            // larger halo. Its prior exact window must not move at all.
            foreach (var halo in new[] { 12, 32 })
            {
                var previous = VolumeStreamingSelection.Select(planet.Descriptor, actual, heading, supportCells: halo);
                var retained = VolumeAuroraProfile.Select(planet.Descriptor, actual, heading, halo);
                Require(retained.Minimum == previous.Minimum && retained.Camera == previous.Camera &&
                    retained.SupportCells == previous.SupportCells,
                    "Larger restored-landing/flight support selection changed.");
            }
        }
        foreach (var invalid in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, double.MaxValue })
        {
            var rejected = false;
            try { VolumeAuroraProfile.Select(planet.Descriptor, new(invalid, 0, 0), heading, 8); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected, "Invalid/out-of-domain planning coordinates were accepted.");
        }

        static LatticeCoordinate Upper(VolumeStreamingSelection window) => new LatticeBrick(
            window.Minimum.X + window.Width - 1, window.Minimum.Y + window.Width - 1,
            window.Minimum.Z + window.Width - 1).Vertex(PlanetDescriptor.BrickEdge,
                PlanetDescriptor.BrickEdge, PlanetDescriptor.BrickEdge);
    }

    private static void VerifyWorldRootIsolation(VolumeAuroraOptions ordinary, VolumeAuroraOptions free)
    {
        var fixture = Path.Combine(Path.GetTempPath(), "wyu-aurora-roots-" + Guid.NewGuid().ToString("N"));
        var ordinaryRoot = Path.Combine(fixture, "ordinary", "v2");
        var freeRoot = Path.Combine(fixture, "test-worlds", "v2");
        try
        {
            var ordinarySlot = CreateCheckpoint(ordinaryRoot);
            var freeSlot = CreateCheckpoint(freeRoot);
            Require(ordinary.SelectSaveRoot(ordinaryRoot, freeRoot) == ordinaryRoot &&
                free.SelectSaveRoot(ordinaryRoot, freeRoot) == freeRoot, "Aurora root selection changed the mode namespace.");
            foreach (var pair in new[] { (Options: ordinary, Id: ordinarySlot.Id, Bytes: ordinarySlot.Bytes),
                (Options: free, Id: freeSlot.Id, Bytes: freeSlot.Bytes) })
            {
                var selectedRoot = pair.Options.SelectSaveRoot(ordinaryRoot, freeRoot);
                using var restored = VolumeWorldSlot.Open(selectedRoot, pair.Id, out var status);
                Require(status == VolumeSlotStatus.Loaded && restored is { Planet: not null, Cave: null, OrbitDemo: false } &&
                    restored.Checkpoint is { } checkpoint && InventoryCheckpoint.Read(checkpoint, out _, out _, out _, out var tick) == SaveGameValidation.Valid &&
                    tick == 12345, "Aurora Continue did not restore its compatible Far Horizon checkpoint from the selected root.");
                var wrongRoot = pair.Options.FreeTestWorld ? ordinaryRoot : freeRoot;
                using var rejected = VolumeWorldSlot.Open(wrongRoot, pair.Id, out status);
                Require(rejected is null && status == VolumeSlotStatus.Incompatible &&
                    !Directory.Exists(Path.Combine(wrongRoot, pair.Id.ToString("N"))) &&
                    File.ReadAllBytes(Path.Combine(selectedRoot, pair.Id.ToString("N"), "volume.a")).AsSpan().SequenceEqual(pair.Bytes),
                    "Aurora crossed roots, created a missing slot or modified an original during rejected Continue.");
            }
        }
        finally
        {
            // This unique proof-owned fixture has no caller-supplied path or imported entries.
            if (Directory.Exists(fixture)) Directory.Delete(fixture, recursive: true);
        }

        static (Guid Id, byte[] Bytes) CreateCheckpoint(string root)
        {
            using var slot = VolumeWorldSlot.Create(root, 42, VolumeWorldSlot.WorldProfile.Reference);
            var id = VolumeWorldSlot.List(root).Single();
            var manifest = File.ReadAllBytes(Path.Combine(root, $"{id:N}.wyu"));
            var lineage = new Guid(manifest.AsSpan(16, 16));
            var player = new PlanetWalkState(new(16, 4096, 16), new(1, 0, 0), default);
            var game = new byte[VolumeCheckpoint.MaximumGameBytes];
            var length = InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, null, player, 7, 12345, game);
            Require(length > 0, "Root-isolation checkpoint fixture did not encode its game state.");
            var checkpoint = new VolumeCheckpoint(new(id, 0, Guid.NewGuid()), lineage, slot.Planet!.Descriptor,
                10, 7, new byte[8], game.AsSpan(0, length), player: player);
            var bytes = VolumeCheckpointCodec.Encode(checkpoint);
            File.WriteAllBytes(Path.Combine(root, id.ToString("N"), "volume.a"), bytes);
            return (id, bytes);
        }
    }

    private static void VerifySavedClock(PlanetDescriptor descriptor, ulong tick, RenderSky sky,
        VolumeAuroraOptions options, RenderSky expected)
    {
        var player = new PlanetWalkState(new(16, 4096, 16), new(1, 0, 0), default);
        var game = new byte[VolumeCheckpoint.MaximumGameBytes];
        int length = InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, null, player, 7, tick, game);
        Require(length > 0, "Existing inventory/environment checkpoint write failed.");
        var slot = new Guid("b2b1dd1c-40d2-48bd-92a1-bdbeb0a6be5c");
        var lineage = new Guid("877f5dd0-902d-46ad-b46c-88a56c460bb4");
        var checkpoint = new VolumeCheckpoint(new(slot, 0, new Guid("f26c7d31-b318-4771-80bd-afc31463c793")),
            lineage, descriptor, 10, 7, new byte[8], game.AsSpan(0, length), player: player);
        var decoded = VolumeCheckpointCodec.Decode(VolumeCheckpointCodec.Encode(checkpoint), slot, lineage, descriptor);
        Require(decoded.Status == VolumeCheckpointStatus.Valid && decoded.Checkpoint is not null, "Existing checkpoint codec rejected the save.");
        Require(InventoryCheckpoint.Read(decoded.Checkpoint!, out var inventory, out _, out _, out var restoredTick) == SaveGameValidation.Valid &&
            inventory is not null && restoredTick == tick, "Aurora changed the persisted environment tick.");
        Require(VolumeAuroraProfile.Apply(sky, descriptor.Seed, restoredTick, .5, options) == expected,
            "Continue changed the scheduled Aurora field.");
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
