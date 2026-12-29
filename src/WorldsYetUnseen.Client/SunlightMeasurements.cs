using System.Globalization;
using System.Reflection;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>GPU time of the scripted WP15 sunlight route, read from the unmodified pinned renderer.</summary>
/// <remarks>The renderer drains one frame before it records the next, so the route submits one extra frame at the end.</remarks>
internal sealed class SunlightMeasurements
{
    private const int Capacity = 2048;
    private static SunlightMeasurements? _current;
    private readonly Lock _gate = new();
    private readonly Sample[] _samples = new Sample[Capacity];
    private D3D12Renderer? _renderer;
    private double _frame;
    private ulong _frameSequence;
    private int _count;
    private long _lost;

    internal static bool Enabled => Environment.GetEnvironmentVariable("WYU_WP15_PROBE") == "measure";

    internal static void Attach(D3D12Renderer renderer)
    {
        if (!Enabled)
            return;
        if (SkyMeasurements.Enabled)
            throw new InvalidOperationException("Sunlight and sky measurements need separate runs.");
        var assembly = typeof(D3D12Renderer).Assembly;
        var hooksType = assembly.GetType("Groundwork.Rendering.D3D12.GpuRetirementTestHooks") ?? throw Mismatch();
        var gpuType = assembly.GetType("Groundwork.Rendering.D3D12.GpuDevice") ?? throw Mismatch();
        var field = typeof(D3D12Renderer).GetField("_retirementHooks",
            BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        if (field is null || field.FieldType != hooksType || field.GetValue(renderer) is not null ||
            hooksType.GetConstructors() is not [var constructor])
            throw Mismatch();

        var parameters = constructor.GetParameters();
        if (parameters.Any(parameter => !parameter.HasDefaultValue || parameter.DefaultValue is not null))
            throw Mismatch();
        var arguments = new object?[parameters.Length];
        var observer = new SunlightMeasurements { _renderer = renderer };
        Action<object> initialize = EnableTiming;
        Bind("AfterDeviceInitialize", Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(gpuType), initialize.Method));
        Bind("AfterSkyTimingRetired", (Action<ulong, ulong, double, double, bool>)observer.FrameRetired);
        Bind("AfterSkyPrepassTimingRetired", (Action<ulong, ulong, double, double, double>)observer.PassesRetired);
        field.SetValue(renderer, constructor.Invoke(arguments));
        _current = observer;

        void Bind(string name, Delegate callback)
        {
            var index = Array.FindIndex(parameters, parameter => parameter.Name == name);
            if (index < 0 || parameters[index].ParameterType != callback.GetType())
                throw Mismatch();
            arguments[index] = callback;
        }
    }

    /// <summary>Prints the retained rows after the renderer has settled, outside all measured frames.</summary>
    internal static void Flush(D3D12Renderer renderer)
    {
        if (_current is not { } observer || !ReferenceEquals(observer._renderer, renderer))
            return;
        _current = null;
        lock (observer._gate)
        {
            if (observer._lost != 0)
                throw new InvalidOperationException($"The sunlight measurement lost {observer._lost} frames.");
            foreach (var sample in observer._samples.AsSpan(0, observer._count))
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"WP15 GPU {sample.Sequence},{sample.Frame:F6},{sample.Near:F6},{sample.Far:F6},{sample.Terrain:F6}"));
        }
    }

    private static void EnableTiming(object device) =>
        (device.GetType().GetMethod("EnableSkyTimingForTests", BindingFlags.NonPublic | BindingFlags.Instance, Type.EmptyTypes)
            ?? throw Mismatch()).Invoke(device, null);

    private void FrameRetired(ulong sequence, ulong fence, double frameMicroseconds, double skyMicroseconds, bool hasSky)
    {
        lock (_gate)
            (_frameSequence, _frame) = (sequence, frameMicroseconds / 1000);
    }

    private void PassesRetired(ulong sequence, ulong fence, double terrain, double near, double far)
    {
        lock (_gate)
        {
            if (_frameSequence != sequence || _count == Capacity)
                _lost++;
            else
                _samples[_count++] = new(sequence, _frame, near / 1000, far / 1000, terrain / 1000);
        }
    }

    private static InvalidOperationException Mismatch() =>
        new("The sunlight measurement does not match the pinned Groundwork renderer.");

    private readonly record struct Sample(ulong Sequence, double Frame, double Near, double Far, double Terrain);
}
