using System.Numerics;
using Groundwork.Voxels;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>CPU-only startup scope and existing appearance descriptors; no renderer or resource admission.</summary>
internal static class VolumeTreeMaterialProof
{
    internal static void VerifyOptions()
    {
        VerifyLighting();
        Require(!VolumeAuroraOptions.Parse([]).PreviewTreeCutouts, "Tree cutouts changed ordinary defaults.");
        var combined = VolumeAuroraOptions.Parse(["--preview-tree-cutouts", "--preview-clouds", "--preview-night"]);
        Require(combined.PreviewTreeCutouts && combined.PreviewClouds && combined.PreviewNight &&
            combined == VolumeAuroraOptions.Parse(["--preview-night", "--preview-clouds", "--preview-tree-cutouts"]),
            "Tree startup options depend on ordering.");
        Require(VolumeTreeMaterialPreview.IsRequested(["--volume-aurora", "--preview-tree-cutouts"]) &&
            VolumeTreeMaterialPreview.IsRequested(["--volume-aurora", "--preview-clouds", "--preview-tree-cutouts"]),
            "Explicit world-preview scope was not recognized.");
        foreach (var args in new[] { Array.Empty<string>(), new[] { "--volume-aurora" },
            new[] { "--preview-tree-cutouts" }, new[] { "--spatial-audio-preview", "proof-root", "--preview-tree-cutouts" },
            new[] { "--tree-cutout-preview", "--preview-tree-cutouts" }, new[] { "--volume-aurora", "--preview-tree-cutouts", "--unknown" },
            new[] { "--volume-aurora", "--preview-tree-cutouts", "--preview-tree-cutouts" },
            new[] { "--volume-aurora", "--preview-tree-cutouts", "1" },
            new[] { "--volume-aurora", "--preview-tree-cutouts", "--continue" } })
            Require(!VolumeTreeMaterialPreview.IsRequested(args), "Malformed or unrelated launch gained tree preview scope.");
        bool duplicateRejected = false;
        try { VolumeAuroraOptions.Parse(["--preview-tree-cutouts", "--preview-tree-cutouts"]); }
        catch (ArgumentException) { duplicateRejected = true; }
        Require(duplicateRejected, "Duplicate tree selector accepted.");
        var label = VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.ReadyRasterSky, true, combined);
        Require(label.Contains("tree cutouts requested", StringComparison.Ordinal) &&
            label.Contains("certified sky tiles", StringComparison.Ordinal), "Tree request obscured actual optical status.");
    }

    // The existing cutout proof owns these already-loaded objects. Do not recook or allocate another appearance.
    internal static void VerifyAppearance(OrbitTerrainMaterials appearance, D3D12PropAsset tree)
    {
        VerifyOptions();
        Require(TreeUvMaterials.Enabled && TreeCutoutMaterials.Enabled && PropUvMaterials.Enabled,
            "Existing static material selectors must be complete.");
        Require(appearance.Targets.Length == 12 && appearance.PropPalette is { } palette && palette.Entries.Length == 2,
            "World preview requires the existing twelve-target immutable appearance.");
        var entry = appearance.PropPalette!.Entries[1];
        Require(tree.Model.Model == TreeUvMaterials.ModelKey && tree.Model.Material == TreeUvMaterials.MaterialKey &&
            tree.Model.Radius == 4.5f && tree.AlphaMaskRequired && !tree.Transparent &&
            tree.NearAttributes is not null && tree.FarAttributes is not null,
            "World tree descriptors weakened alpha, geometry or LOD requirements.");
        Require(entry.MaterialId == TreeUvMaterials.MaterialKey && entry.AlphaMaskCutoff == TreeCutoutMaterials.Cutoff &&
            entry.Descriptor.Textures.BaseColor is not null, "Missing existing native alpha material binding.");
        for (int index = 0; index < 3; index++)
        {
            var target = appearance.Targets[9 + index];
            Require(target.Slot.IsProp && target.Slot.PropMaterial == TreeUvMaterials.MaterialKey && target.Sequence == 1 &&
                target.Reference.AssetId == TreeAtlas.Maps[index].AssetId,
                "Tree targets do not belong to the existing shared immutable appearance.");
        }
        Require(!appearance.Targets[0].Slot.IsProp && appearance.Targets[0].Slot.Material == (ushort)ReferenceTerrainMaterial.Basalt &&
            !appearance.Targets[3].Slot.IsProp && appearance.Targets[3].Slot.Material == (ushort)ReferenceTerrainMaterial.OchreStone,
            "Far Horizon canonical terrain material IDs differ from the existing palette.");
    }

    private static void VerifyLighting()
    {
        var eye = new PlanetVector(0, 4100, 0);
        var sky = ReferenceSky.Create(eye, Vector3.UnitZ, Vector3.UnitY, 1, 42, 9000, 0, 0);
        var weather = new ReferenceWeather(new ReferencePlanet(Guid.Parse("375652e9-4c73-4cda-9cab-e0174766ee62"), 42));
        var camera = new VolumeCamera(default, eye, Vector3.UnitZ, Vector3.UnitY, 1, .08f, 150,
            weather.Evaluate(eye, 9000).Tint, new(.2f)) { Sky = sky };
        VolumeAuroraOptions?[] inactive = [null, new(), new(PreviewClouds: true), new(PreviewActivity: 1)];
        foreach (var options in inactive)
            Require(VolumeTreeMaterialPreview.ApplyLighting(camera, 9000, 0, options) == camera,
                "Tree lighting changed ordinary, cloud-only or Aurora-only cameras.");
        var tree = new VolumeAuroraOptions(PreviewTreeCutouts: true);
        var day = VolumeTreeMaterialPreview.ApplyLighting(camera, 9000, 0, tree);
        // Use the canonical sky direction even when the supplied tick points the other way.
        Require(VolumeTreeMaterialPreview.ApplyLighting(camera, 27000, 0, tree) == day,
            "Tree lighting ignored the canonical sky sun direction.");
        var nightCamera = camera with { Tint = weather.Evaluate(eye, 27000).Tint,
            Sky = sky with { SunDirection = -Vector3.UnitY } };
        var night = VolumeTreeMaterialPreview.ApplyLighting(nightCamera, 9000, 0, tree);
        Require(day.Sunlight is { } daylight && night.Sunlight is { } dark &&
            daylight.Direction == sky.SunDirection && dark.Direction == -Vector3.UnitY &&
            daylight.Direct.LengthSquared() > 0 && dark.Direct == Vector3.Zero &&
            daylight.Ambient.LengthSquared() > 0 && dark.Ambient.LengthSquared() > 0 &&
            daylight.Direct.LengthSquared() + daylight.Ambient.LengthSquared() > dark.Ambient.LengthSquared(),
            "Tree preview PBR did not receive bounded day/night direct and ambient lighting.");
        Require(day.Sky == camera.Sky && night.Sky == nightCamera.Sky && day.Position == camera.Position &&
            day.View == camera.View && day.Fog == camera.Fog && day.Tint == Vector4.One,
            "Tree lighting changed sky, canonical camera, publication or fog inputs.");
        Require(day == ReferenceSunlight.Apply(camera, 9000, 0), "Tree preview forked the existing lighting implementation.");
        Require(ReferenceSunlight.Apply(camera, 9000, 0, propShadows: true) == day with { PropShadows = true } &&
            ReferenceSunlight.Apply(nightCamera, 9000, 0, propShadows: true) == night, "Prop shadows must follow direct sunlight and change no other input.");
        Require(day.PropSunlight == ReferenceSunlight.Props && night.PropSunlight == ReferenceSunlight.Props,
            "Plants and rocks must follow the sun by day and stay in the ambient light at night.");
        Require(day.TerrainGrain == ReferenceSunlight.Grain && night.TerrainGrain == ReferenceSunlight.Grain,
            "The ground must keep its fine structure by day and night.");
        Require(ReferenceSunlight.Apply(camera, 9000, 0, groundRadiusMeters: 8192) ==
            day with { TerrainCliffRadiusMeters = ReferenceSunlight.Cliffs ? 8192 : 0 }, "Rock walls must need the ground radius and change no other input.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
