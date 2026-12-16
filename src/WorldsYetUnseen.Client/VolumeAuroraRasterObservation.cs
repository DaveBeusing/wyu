using System.Globalization;
using System.Numerics;
using System.Text;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

internal static partial class VolumeAuroraProfile
{
    // Decoder limits for this fixed scalar schema, not a generic output quota.
    internal const int RasterObservationMaximumTokens = 256;
    internal const int RasterObservationMaximumLineBytes = 16 * 1024;

    internal static string FormatRasterObservation(in D3D12VolumeOpticalRasterObservation observation)
    {
        if (!observation.Available) return "rasterDetails=unavailable";
        var text = new StringBuilder(4096);
        text.Append("rasterDetails=available");
        RasterField(text, "rasterHasPropEnvelope", observation.HasPropEnvelope ? 1 : 0);
        RasterCounts(text, "rasterFirst", observation.FirstCounts);
        RasterCounts(text, "rasterFinal", observation.FinalCounts);
        RasterField(text, "rasterFirstAccepted", observation.FirstAccepted);
        RasterField(text, "rasterFinalAccepted", observation.FinalAccepted);
        RasterField(text, "rasterTerrainOuterRadius", observation.TerrainOuterRadius);
        RasterField(text, "rasterFinalOuterRadius", observation.FinalOuterRadius);
        RasterField(text, "rasterPropOuterRadius", observation.PropOuterRadius);
        RasterPoint(text, "rasterFirstVertexMinimum", observation.FirstVertexMinimum);
        RasterPoint(text, "rasterFirstVertexMaximum", observation.FirstVertexMaximum);
        RasterField(text, "rasterFirstNearClipError", observation.FirstNearClipError);
        RasterField(text, "rasterFirstFarClipError", observation.FirstFarClipError);
        RasterField(text, "rasterFirstNearClearanceRadiusMeters", observation.FirstNearClearanceRadiusMeters);
        RasterMatrix(text, "rasterView", observation.View);
        RasterMatrix(text, "rasterProjection", observation.Projection);
        RasterPoint(text, "rasterSceneOrigin", observation.SceneOrigin);
        RasterPoint(text, "rasterFineMinimum", observation.FineMinimum);
        RasterPoint(text, "rasterFineMaximum", observation.FineMaximum);
        RasterPoint(text, "rasterVertexMinimum", observation.VertexMinimum);
        RasterPoint(text, "rasterVertexMaximum", observation.VertexMaximum);
        RasterField(text, "rasterWidth", observation.Width);
        RasterField(text, "rasterHeight", observation.Height);
        RasterField(text, "rasterNormalizationRadius", observation.NormalizationRadius);
        RasterPoint(text, "rasterActualEyeMinimum", observation.ActualEyeMinimum);
        RasterPoint(text, "rasterActualEyeMaximum", observation.ActualEyeMaximum);
        RasterField(text, "rasterSupportNormalX", observation.SupportNormalX);
        RasterField(text, "rasterSupportNormalY", observation.SupportNormalY);
        RasterField(text, "rasterSupportNormalZ", observation.SupportNormalZ);
        RasterField(text, "rasterSupportLength", observation.SupportLength);
        RasterField(text, "rasterSupportMinimum", observation.SupportMinimum);
        RasterField(text, "rasterSupportMaximum", observation.SupportMaximum);
        RasterField(text, "rasterEyeSupportMinimum", observation.EyeSupportMinimum);
        RasterField(text, "rasterEyeSupportMaximum", observation.EyeSupportMaximum);
        RasterField(text, "rasterNearMinimum", observation.NearMinimum);
        RasterField(text, "rasterNearMaximum", observation.NearMaximum);
        RasterField(text, "rasterFarMinimum", observation.FarMinimum);
        RasterField(text, "rasterFarMaximum", observation.FarMaximum);
        RasterField(text, "rasterNearClipError", observation.NearClipError);
        RasterField(text, "rasterFarClipError", observation.FarClipError);
        RasterVector(text, "rasterEye", observation.Eye);
        RasterVector(text, "rasterForward", observation.Forward);
        RasterVector(text, "rasterRight", observation.Right);
        RasterVector(text, "rasterUp", observation.Up);
        RasterVector(text, "rasterScreenScale", observation.ScreenScale);
        RasterVector(text, "rasterScreenBias", observation.ScreenBias);
        RasterMatrix(text, "rasterClipUniform", observation.ClipUniform);
        RasterField(text, "rasterEyeRadiusUpperBound", observation.EyeRadiusUpperBound);
        RasterField(text, "rasterNearClearanceRadiusMeters", observation.NearClearanceRadiusMeters);
        return text.ToString();
    }

    private static void RasterCounts(StringBuilder text, string prefix, D3D12VolumeOpticalRasterCounts counts)
    {
        RasterField(text, prefix + "EmptyPixelTile", counts.EmptyPixelTile);
        RasterField(text, prefix + "DirectionRejected", counts.DirectionRejected);
        RasterField(text, prefix + "RemainingNonfinite", counts.RemainingNonfinite);
        RasterField(text, prefix + "BoundRejected", counts.BoundRejected);
        RasterField(text, prefix + "FinePrefixRejected", counts.FinePrefixRejected);
        RasterField(text, prefix + "FarPrefixRejected", counts.FarPrefixRejected);
        RasterField(text, prefix + "AcceptedOutsideSupport", counts.AcceptedOutsideSupport);
        RasterField(text, prefix + "AcceptedCoveredPrefix", counts.AcceptedCoveredPrefix);
        RasterField(text, prefix + "AcceptedGlobalSphereMiss", counts.AcceptedGlobalSphereMiss);
    }

    private static void RasterMatrix(StringBuilder text, string prefix, Matrix4x4 matrix)
    {
        RasterField(text, prefix + "M11", matrix.M11); RasterField(text, prefix + "M12", matrix.M12);
        RasterField(text, prefix + "M13", matrix.M13); RasterField(text, prefix + "M14", matrix.M14);
        RasterField(text, prefix + "M21", matrix.M21); RasterField(text, prefix + "M22", matrix.M22);
        RasterField(text, prefix + "M23", matrix.M23); RasterField(text, prefix + "M24", matrix.M24);
        RasterField(text, prefix + "M31", matrix.M31); RasterField(text, prefix + "M32", matrix.M32);
        RasterField(text, prefix + "M33", matrix.M33); RasterField(text, prefix + "M34", matrix.M34);
        RasterField(text, prefix + "M41", matrix.M41); RasterField(text, prefix + "M42", matrix.M42);
        RasterField(text, prefix + "M43", matrix.M43); RasterField(text, prefix + "M44", matrix.M44);
    }

    private static void RasterPoint(StringBuilder text, string prefix, PropPoint point)
    {
        RasterField(text, prefix + "X", point.X);
        RasterField(text, prefix + "Y", point.Y);
        RasterField(text, prefix + "Z", point.Z);
    }

    private static void RasterVector(StringBuilder text, string prefix, Vector3 vector)
    {
        RasterField(text, prefix + "X", vector.X);
        RasterField(text, prefix + "Y", vector.Y);
        RasterField(text, prefix + "Z", vector.Z);
    }

    private static void RasterVector(StringBuilder text, string prefix, Vector2 vector)
    {
        RasterField(text, prefix + "X", vector.X);
        RasterField(text, prefix + "Y", vector.Y);
    }

    private static void RasterField(StringBuilder text, string key, float value) =>
        RasterField(text, key, value.ToString("R", CultureInfo.InvariantCulture));
    private static void RasterField(StringBuilder text, string key, double value) =>
        RasterField(text, key, value.ToString("R", CultureInfo.InvariantCulture));
    private static void RasterField(StringBuilder text, string key, int value) =>
        RasterField(text, key, value.ToString(CultureInfo.InvariantCulture));
    private static void RasterField(StringBuilder text, string key, long value) =>
        RasterField(text, key, value.ToString(CultureInfo.InvariantCulture));
    private static void RasterField(StringBuilder text, string key, string value) =>
        text.Append(' ').Append(key).Append('=').Append(value);
}