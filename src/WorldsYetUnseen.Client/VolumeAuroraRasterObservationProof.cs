using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

internal static class VolumeAuroraRasterObservationProof
{
    internal static void Verify()
    {
        var fixture = CreateFormattingFixture(hasProps: true);
        var savedCulture = CultureInfo.CurrentCulture;
        string text;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            text = VolumeAuroraProfile.FormatRasterObservation(fixture.Observation);
            foreach (var culture in new[] { "fr-FR", "de-DE", "ar-EG" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                Require(VolumeAuroraProfile.FormatRasterObservation(fixture.Observation) == text,
                    "Raster diagnostics depend on the machine's numeric culture.");
            }
        }
        finally { CultureInfo.CurrentCulture = savedCulture; }

        VerifyFields(text, fixture.Expected);
        Require(VolumeAuroraProfile.FormatRasterObservation(default) == "rasterDetails=unavailable",
            "Unavailable raster observations invented replay operands.");
        var noProps = CreateFormattingFixture(hasProps: false);
        VerifyFields(VolumeAuroraProfile.FormatRasterObservation(noProps.Observation), noProps.Expected);
        Require(noProps.Observation.Available && !noProps.Observation.HasPropEnvelope &&
            noProps.Expected["rasterPropOuterRadius"].Equals(0d),
            "An absent prop envelope must remain distinct from an unavailable observation.");

        // All values are finite numeric scalars, fixed ASCII flags or names. A round-trip
        // float/double/integer needs no more than 24 characters, including sign/exponent.
        var scalarBound = fixture.Expected.Keys.Sum(key => key.Length + 26) - 1;
        Require(scalarBound <= VolumeAuroraProfile.RasterObservationMaximumLineBytes - 1024,
            "Raster schema exceeds its declared decoder bound with base-line reserve.");
        var fullLine = "WYU_VOLUME_AURORA_ACTUAL frame=18446744073709551615 drawFence=18446744073709551615 " +
            "presentedSequence=18446744073709551615 presentFence=18446744073709551615 " +
            "submittedFence=18446744073709551615 completedFence=18446744073709551615 " +
            "status=UnsupportedCoverage reason=NoCertifiedRasterTiles overlapModel=0 drawEpoch=UNAVAILABLE_PUBLIC_API " +
            "hostEpoch=18446744073709551615 hostGeneration=18446744073709551615 hostTerrainRevision=18446744073709551615 " +
            "overlapDetails=unavailable " + text;
        Require(fullLine.Split(' ').Length <= VolumeAuroraProfile.RasterObservationMaximumTokens &&
            Encoding.UTF8.GetByteCount(fullLine) <= VolumeAuroraProfile.RasterObservationMaximumLineBytes &&
            fullLine.All(character => character is >= ' ' and <= '~'),
            "Complete raster diagnostic line exceeds its token/UTF8 bound or is not scalar ASCII.");
    }

    private static void VerifyFields(string text, Dictionary<string, object> expected)
    {
        var fields = text.Split(' ').Select(value => value.Split('=', 2))
            .ToDictionary(value => value[0], value => value[1], StringComparer.Ordinal);
        Require(expected.Count == 138 && fields.Count == expected.Count &&
            fields.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expected.Keys),
            "Raster diagnostics omitted, duplicated or invented scalar fields.");
        foreach (var pair in expected)
        {
            var value = fields[pair.Key];
            var matches = pair.Value switch
            {
                float number => BitConverter.SingleToUInt32Bits(float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture)) ==
                    BitConverter.SingleToUInt32Bits(number),
                double number => BitConverter.DoubleToUInt64Bits(double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture)) ==
                    BitConverter.DoubleToUInt64Bits(number),
                long number => long.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture) == number,
                int number => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture) == number,
                string literal => value == literal,
                _ => false,
            };
            Require(matches, "Raster operand lost its exact scalar representation: " + pair.Key);
        }
    }

    private static (D3D12VolumeOpticalRasterObservation Observation, Dictionary<string, object> Expected)
        CreateFormattingFixture(bool hasProps)
    {
        // Fixture-only reflection constructs immutable data; it is never used by product
        // logging or admission. These serialization values deliberately include finite
        // extremes and signed zero. They are not a valid classifier or world receipt.
        var assembly = typeof(D3D12VolumeOpticalRasterObservation).Assembly;
        var traceType = assembly.GetType("Groundwork.Rendering.D3D12.D3D12VolumeOpticalRasterTrace", true)!;
        var raysType = assembly.GetType("Groundwork.Rendering.D3D12.OpticalRasterRays", true)!;
        const BindingFlags constructors = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var traceConstructor = traceType.GetConstructors(constructors).Single(candidate => candidate.GetParameters().Length == 30);
        var raysConstructor = raysType.GetConstructors(constructors).Single(candidate => candidate.GetParameters().Length == 6);
        var observationConstructor = typeof(D3D12VolumeOpticalRasterObservation).GetConstructors(constructors)
            .Single(candidate => candidate.GetParameters().Length == 4);
        var negativeZero = BitConverter.UInt32BitsToSingle(0x80000000);
        var negativeZeroDouble = BitConverter.UInt64BitsToDouble(0x8000000000000000);
        var viewValues = Enumerable.Range(1, 16).Select(value => MathF.BitIncrement(value / 17f)).ToArray();
        var projectionValues = Enumerable.Range(1, 16).Select(value => MathF.BitDecrement(-value / 19f)).ToArray();
        var clipValues = Enumerable.Range(1, 16).Select(value => MathF.BitIncrement(value / 23f)).ToArray();
        viewValues[0] = negativeZero;
        projectionValues[2] = float.Epsilon;
        clipValues[6] = float.MaxValue;
        clipValues[15] = -float.MaxValue;
        var view = Matrix(viewValues);
        var projection = Matrix(projectionValues);
        var clip = Matrix(clipValues);
        var eye = new Vector3(negativeZero, MathF.BitIncrement(.125f), -float.Epsilon);
        var forward = new Vector3(MathF.BitIncrement(1), -.25f, .5f);
        var right = new Vector3(.75f, MathF.BitDecrement(-.125f), 1.25f);
        var up = new Vector3(-1.5f, 1.75f, MathF.BitIncrement(2));
        var screenScale = new Vector2(MathF.BitIncrement(.003125f), MathF.BitDecrement(-.005555556f));
        var screenBias = new Vector2(-1, 1);
        var rays = raysConstructor.Invoke([eye, forward, right, up, screenScale, screenBias]);
        SetRay("EyeRadiusUpperBound", Math.BitIncrement(4129d));
        SetRay("NearClearanceRadiusMeters", Math.BitIncrement(.375));
        SetRay("ClipUniform", clip);
        var scene = new PropPoint(-123.25, Math.BitIncrement(4096d), negativeZeroDouble);
        var fineMinimum = new PropPoint(-64, -64, -64);
        var fineMaximum = new PropPoint(64, 64, 64);
        var firstMinimum = new PropPoint(Math.BitDecrement(-65d), -32.25, -.125);
        var firstMaximum = new PropPoint(Math.BitIncrement(65d), 32.25, .125);
        var finalMinimum = new PropPoint(Math.BitDecrement(-128d), -64.5, -.25);
        var finalMaximum = new PropPoint(Math.BitIncrement(128d), 64.5, .25);
        var actualMinimum = new PropPoint(-.01, Math.BitDecrement(.125), -double.Epsilon);
        var actualMaximum = new PropPoint(.01, Math.BitIncrement(.125), double.Epsilon);
        var firstCounts = new D3D12VolumeOpticalRasterCounts(1, 2, 3, 4, 5, 6, 7, 543) { AcceptedGlobalSphereMiss = 5 };
        var finalCounts = new D3D12VolumeOpticalRasterCounts(11, 12, 13, 14, 15, 511, 0, 0);
        var firstNearError = Math.BitIncrement(.0001);
        var firstFarError = Math.BitIncrement(.0002);
        var finalNearError = Math.BitIncrement(.0003);
        var finalFarError = double.MaxValue;
        var firstRays = raysConstructor.Invoke([eye, forward, right, up, screenScale, screenBias]);
        raysType.GetProperty("EyeRadiusUpperBound", constructors)!.SetValue(firstRays, Math.BitIncrement(4128d));
        raysType.GetProperty("NearClearanceRadiusMeters", constructors)!.SetValue(firstRays, Math.BitIncrement(.25));
        raysType.GetProperty("ClipUniform", constructors)!.SetValue(firstRays, clip);
        var first = Trace(firstCounts, 10, firstMinimum, firstMaximum, firstRays, firstNearError, firstFarError);
        var finalRadius = hasProps ? 12d : 10d;
        var final = Trace(finalCounts, finalRadius, finalMinimum, finalMaximum, rays, finalNearError, finalFarError);
        var observation = (D3D12VolumeOpticalRasterObservation)observationConstructor.Invoke([first, final, hasProps, 12d]);
        var expected = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["rasterDetails"] = "available", ["rasterHasPropEnvelope"] = hasProps ? 1 : 0,
            ["rasterFirstAccepted"] = 555, ["rasterFinalAccepted"] = 0,
            ["rasterTerrainOuterRadius"] = 10d, ["rasterFinalOuterRadius"] = finalRadius,
            ["rasterPropOuterRadius"] = hasProps ? 12d : 0d,
            ["rasterFirstNearClipError"] = firstNearError, ["rasterFirstFarClipError"] = firstFarError,
            ["rasterFirstNearClearanceRadiusMeters"] = Math.BitIncrement(.25),
            ["rasterWidth"] = 640, ["rasterHeight"] = 360, ["rasterNormalizationRadius"] = MathF.BitIncrement(64),
            ["rasterSupportNormalX"] = long.MinValue, ["rasterSupportNormalY"] = long.MaxValue,
            ["rasterSupportNormalZ"] = -1L, ["rasterSupportLength"] = 123456789012345L,
            ["rasterSupportMinimum"] = negativeZeroDouble, ["rasterSupportMaximum"] = Math.BitIncrement(8192d),
            ["rasterEyeSupportMinimum"] = Math.BitDecrement(-.5), ["rasterEyeSupportMaximum"] = Math.BitIncrement(.5),
            ["rasterNearMinimum"] = Math.BitDecrement(.08), ["rasterNearMaximum"] = Math.BitIncrement(.08),
            ["rasterFarMinimum"] = Math.BitDecrement(.5), ["rasterFarMaximum"] = Math.BitIncrement(.5),
            ["rasterNearClipError"] = finalNearError, ["rasterFarClipError"] = finalFarError,
            ["rasterEyeRadiusUpperBound"] = Math.BitIncrement(4129d),
            ["rasterNearClearanceRadiusMeters"] = Math.BitIncrement(.375),
        };
        Counts("rasterFirst", [1, 2, 3, 4, 5, 6, 7, 543, 5]);
        Counts("rasterFinal", [11, 12, 13, 14, 15, 511, 0, 0, 0]);
        MatrixFields("rasterView", viewValues); MatrixFields("rasterProjection", projectionValues);
        MatrixFields("rasterClipUniform", clipValues);
        Point("rasterFirstVertexMinimum", firstMinimum); Point("rasterFirstVertexMaximum", firstMaximum);
        Point("rasterSceneOrigin", scene); Point("rasterFineMinimum", fineMinimum); Point("rasterFineMaximum", fineMaximum);
        Point("rasterVertexMinimum", finalMinimum); Point("rasterVertexMaximum", finalMaximum);
        Point("rasterActualEyeMinimum", actualMinimum); Point("rasterActualEyeMaximum", actualMaximum);
        Vector("rasterEye", [eye.X, eye.Y, eye.Z]); Vector("rasterForward", [forward.X, forward.Y, forward.Z]);
        Vector("rasterRight", [right.X, right.Y, right.Z]); Vector("rasterUp", [up.X, up.Y, up.Z]);
        Vector("rasterScreenScale", [screenScale.X, screenScale.Y]); Vector("rasterScreenBias", [screenBias.X, screenBias.Y]);
        return (observation, expected);

        void SetRay(string property, object value) => raysType.GetProperty(property, constructors)!.SetValue(rays, value);
        object Trace(D3D12VolumeOpticalRasterCounts counts, double radius, PropPoint minimum, PropPoint maximum,
            object traceRays, double nearError, double farError) => traceConstructor.Invoke(
            [true, counts, view, projection, scene, fineMinimum, fineMaximum, minimum, maximum, radius,
                640, 360, MathF.BitIncrement(64), traceRays, actualMinimum, actualMaximum,
                long.MinValue, long.MaxValue, -1L, 123456789012345L, negativeZeroDouble, Math.BitIncrement(8192d),
                Math.BitDecrement(-.5), Math.BitIncrement(.5), Math.BitDecrement(.08), Math.BitIncrement(.08),
                Math.BitDecrement(.5), Math.BitIncrement(.5), nearError, farError]);
        void Counts(string prefix, int[] values)
        {
            string[] names = ["EmptyPixelTile", "DirectionRejected", "RemainingNonfinite", "BoundRejected",
                "FinePrefixRejected", "FarPrefixRejected", "AcceptedOutsideSupport", "AcceptedCoveredPrefix", "AcceptedGlobalSphereMiss"];
            for (var index = 0; index < names.Length; index++) expected.Add(prefix + names[index], values[index]);
        }
        void MatrixFields(string prefix, float[] values)
        {
            for (var row = 1; row <= 4; row++) for (var column = 1; column <= 4; column++)
                expected.Add(prefix + "M" + row.ToString(CultureInfo.InvariantCulture) + column.ToString(CultureInfo.InvariantCulture),
                    values[(row - 1) * 4 + column - 1]);
        }
        void Point(string prefix, PropPoint value)
        {
            expected.Add(prefix + "X", value.X); expected.Add(prefix + "Y", value.Y); expected.Add(prefix + "Z", value.Z);
        }
        void Vector(string prefix, float[] values)
        {
            string[] axes = ["X", "Y", "Z"];
            for (var index = 0; index < values.Length; index++) expected.Add(prefix + axes[index], values[index]);
        }
    }

    private static Matrix4x4 Matrix(float[] values) => new(values[0], values[1], values[2], values[3],
        values[4], values[5], values[6], values[7], values[8], values[9], values[10], values[11],
        values[12], values[13], values[14], values[15]);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}