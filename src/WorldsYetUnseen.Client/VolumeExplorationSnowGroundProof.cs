using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Controlled top maps isolate sea/lake admission from climate and the existing construction cases.
    private void VerifySnowGroundWaterExclusion()
    {
        var radius = Descriptor.RadiusMeters;
        var high = new PlanetVector(0, radius + 64, 0);
        Span<PlanetLake> near = stackalloc PlanetLake[1];
        Check(planet.FindLakes(high, WindowLakeMeters, near) == 0, "The high dry control unexpectedly lies beside a lake.");
        var shelter = new RainShelter();
        var plane = new SnowGroundPlane(new(0, 1, 0), radius + 64);
        Check(Clear(high, shelter, ref plane), "High dry terrain was excluded from snow whitening.");

        var beach = new PlanetVector(0, radius + .7, 0);
        shelter = new();
        plane = new(new(0, 1, 0), radius + .7);
        Check(!Clear(beach, shelter, ref plane), "The sea-level safety margin admitted whitening over water.");

        Span<PlanetLake> lakes = stackalloc PlanetLake[32];
        var count = planet.FindLakes(planet.PredictSpawn()!.Value, 12_000, lakes);
        Check(count > 0, "The fixed seed has no lake for the exclusion regression.");
        var lake = lakes[0];
        var axis = new PlanetVector(lake.X, lake.Y, lake.Z);
        var east = Unit(new(axis.Y, -axis.X, 0));
        var lakeFoot = Scale(axis, radius + lake.LevelCells + 64);
        shelter = new();
        plane = new(axis, radius + lake.LevelCells + 64);
        Check(!Clear(lakeFoot, shelter, ref plane), "A dry-height map over a real lake admitted whitening.");

        // Keep the old 120 m offset anchor while climbing towards the maximum supported map height.
        var anchor = Add(lakeFoot, Scale(east, 120));
        shelter = new();
        _ = Clear(anchor, shelter, ref plane);
        var originalUp = shelter.Up;
        var elevated = Scale(axis, radius + lake.LevelCells + 256);
        Check(!Clear(elevated, shelter, ref plane) && shelter.Up == originalUp,
            "The offset/climbed shelter lost lake exclusion before its normal reanchor distance.");
        var reanchor = Add(elevated, Scale(east, -40));
        Check(!Clear(reanchor, shelter, ref plane) && shelter.Up != originalUp,
            "The map lost lake exclusion after a genuine shelter reanchor.");

        bool Clear(PlanetVector foot, RainShelter map, ref SnowGroundPlane probe)
        {
            _ = map.Update(foot, 1, RainShelter.Columns, ref probe);
            var eye = map.Locate(foot) ?? throw new InvalidOperationException("The top-map fixture has no local frame.");
            Span<float> tops = stackalloc float[RainShelter.Columns];
            var (x, y) = map.ReadTops(tops);
            return SnowGroundWaterClear(foot, eye, map, x, y, tops);
        }
    }

    internal static async Task<string> VerifySnowGroundDepositAsync(WorldSafetyPorts world, ushort material, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, ReferenceWorld.SummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true,
            volumeAurora: new(FreeTestWorld: true, PreviewClouds: true, PreviewCloudLayers: true, PreviewRain: true));
        using var terrain = exploration.CreateTerrain(restore: false);
        var candidates = new PlanetDeposit[32];
        // The spawn's nearest 32 mixed deposits have no qualifying coal. This fixed seed42 coal site is dry and buried;
        // query its real catalogue locally rather than increasing the candidate bound or relaxing the safety conditions.
        var search = material == CavePlanet.Coal
            ? Scale(new(.3513597345805663, .9011750243707574, -.253830479583991), planet.Descriptor.RadiusMeters)
            : planet.PredictSpawn()!.Value;
        var found = planet.FindDeposits(search, material == CavePlanet.Coal ? 64 : 1500, candidates);
        PlanetDeposit? selected = null;
        var foot = default(PlanetVector);
        foreach (var deposit in candidates.Take(found).Where(deposit => deposit.Material == material && deposit.DepthCells >= 6)
            .OrderByDescending(deposit => deposit.DepthCells))
        {
            var axis = new PlanetVector(deposit.X, deposit.Y, deposit.Z);
            var position = Scale(axis, planet.Descriptor.RadiusMeters + planet.GroundHeight(Scale(axis, planet.Descriptor.RadiusMeters)) + .3);
            var lake = new PlanetLake[1];
            if (Length(position) <= planet.Descriptor.RadiusMeters + 12 ||
                planet.FindLakes(position, WindowLakeMeters + RainShelter.Width, lake) != 0) continue;
            (selected, foot) = (deposit, position);
            break;
        }
        var source = selected ?? throw new InvalidOperationException($"No bounded buried {material} fixture with dry surroundings.");
        var begin = await exploration.PublishScanTerrainAsync(terrain, foot, token).ConfigureAwait(false);
        var initial = exploration._published;
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The buried deposit has no resident mesh."))
            Check(SnowGroundKeepsDepositsBare(lease), "The buried-deposit baseline already has exposed mineral triangles.");
        PreparePicture();
        Check(exploration._snowGroundDepositsClear && exploration._snowGroundDepositView == initial && Picture() is { GroundSnow: 1 },
            "The buried-deposit control did not establish an eligible cached publication.");

        var middle = Scale(Unit(foot), Length(foot) - .3 - source.DepthCells);
        var center = planet.Descriptor.SampleAt(middle).Vertex;
        (var changed, begin) = await exploration.EditWithoutRendererAsync(terrain, begin, foot, center, VolumeBrushOperation.Remove, token)
            .ConfigureAwait(false);
        Check(changed && exploration._published != initial, "The bounded hole did not publish new terrain.");
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The opened deposit has no resident mesh."))
        {
            var visible = false;
            foreach (var mesh in lease.Meshes)
                foreach (var triangle in mesh.Triangles)
                    visible |= triangle.A.Material == material || triangle.B.Material == material || triangle.C.Material == material;
            Check(visible && !SnowGroundKeepsDepositsBare(lease), "The edited resident geometry did not expose the requested mineral.");
        }
        PreparePicture();
        Check(!exploration._snowGroundDepositsClear && exploration._snowGroundDepositView == exploration._published &&
            Picture() is { GroundSnow: 0, Snow: 1 }, "An exposed mineral or stale publication kept whitening enabled.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        terrain.Stop();
        exploration.UpdateRainShelter(terrain, foot);
        Check(!exploration._snowGroundDepositsClear && exploration._snowGroundDepositView == default && Picture() is { GroundSnow: 0 },
            "An unavailable lease retained cached approval to whiten terrain.");
        Check(terrain.Statistics is { Readers: 0, Generations: 0 } settled && settled.Used == default,
            "The snow mineral regression retained terrain resources.");
        return $"resident material {material}: buried baseline whitens; exposed triangles and unavailable leases suppress whitening without suppressing flakes.";

        void PreparePicture()
        {
            // Deliberately request full falling snow: the material safety gate must still win, regardless of climate.
            exploration._rainFall = .8f;
            exploration._rainSnow = 1;
            exploration._rainTick = exploration._environmentTick;
            for (var pass = 0; pass < 90; pass++) exploration.UpdateRainShelter(terrain, foot);
        }

        Groundwork.Rendering.RenderRain? Picture() =>
            exploration.Camera(terrain.View, foot, planet.StartHeading(foot), (exploration._environmentTick, 0)).Rain;
    }

    private readonly record struct SnowGroundPlane(PlanetVector Up, double Height) : IRainProbe
    {
        public RainColumn Probe(PlanetVector top, PlanetVector bottom, out double distance)
        {
            distance = Dot(top, Up) - Height;
            return distance >= 0 && distance <= Length(Subtract(bottom, top)) ? RainColumn.Covered : RainColumn.Open;
        }
    }
}
