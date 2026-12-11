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
            Require(options.PreviewActivity is null, "Ordinary mode must retain the saved schedule.");
            ulong tick = 28 * AuroraSchedule.TicksPerDay + 27_000;
            const double fraction = .5;
            var sky = ReferenceSky.Create(eye, Vector3.UnitZ, Vector3.UnitY, 1, 42, tick, fraction, 0);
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
            var preview = VolumeAuroraOptions.Parse(["--preview-activity", "0.8"]);
            var previewSky = VolumeAuroraProfile.Apply(sky, 42, tick, fraction, preview);
            Require(previewSky.Aurora is { Activity: .8f } &&
                previewSky.Aurora.Value.SimulationTimeSeconds == applied.Aurora!.Value.SimulationTimeSeconds,
                "Explicit activity preview changed simulation time.");
            foreach (var invalid in new[] { new[] { "--preview-activity", "NaN" }, new[] { "--preview-activity", "1.1" },
                new[] { "--tick", "999" }, new[] { "--preview-activity" } })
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
