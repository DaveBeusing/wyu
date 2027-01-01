using System.Reflection;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// Diagnostic only. Device access stays inside the renderer's initialization and retired-fence callbacks.
internal sealed class SummitPassMeasurements
{
    internal readonly record struct Sample(ulong Sequence, ulong Fence, double WaterUs, double RainUs, double TerrainUs, double FrameUs,
        D3D12OpticalStatus OpticalStatus = D3D12OpticalStatus.Disabled);
    private const int Capacity = 512;
    private static readonly string[] TimingProperties = ["WaterMicroseconds", "RainMicroseconds", "TerrainMicroseconds", "FrameMicroseconds"];
    private readonly Lock _gate = new();
    private readonly Sample[] _samples = new Sample[Capacity];
    private readonly D3D12Renderer _owner;
    private readonly MethodInfo _enable, _read;
    private readonly PropertyInfo[] _values;
    private readonly PropertyInfo _opticalStatus;
    private object? _device;
    private int _thread, _count;
    private ulong _lastSequence, _lastFence;
    private ulong _expectedSequence;
    private D3D12OpticalStatus _expectedOpticalStatus;
    private long _unrequested;
    private Exception? _failure;

    private SummitPassMeasurements(D3D12Renderer owner, Type device)
    {
        _owner = owner;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        _enable = device.GetMethod("EnableSkyTimingForTests", flags, Type.EmptyTypes) ?? throw Mismatch();
        _read = device.GetMethod("ReadSkyTimingForTests", flags, [typeof(ulong), typeof(bool)]) ?? throw Mismatch();
        _values = TimingProperties
            .Select(name => _read.ReturnType.GetProperty(name, flags | BindingFlags.Public) ?? throw Mismatch()).ToArray();
        _opticalStatus = device.GetProperty("OpticalStatusForTests", flags) ?? throw Mismatch();
        if (_enable.ReturnType != typeof(void) || _values.Any(value => value.PropertyType != typeof(double)) ||
            _opticalStatus.PropertyType != typeof(D3D12OpticalStatus)) throw Mismatch();
    }

    internal static SummitPassMeasurements Attach(D3D12Renderer renderer)
    {
        var type = typeof(D3D12Renderer);
        var assembly = type.Assembly;
        var device = assembly.GetType("Groundwork.Rendering.D3D12.GpuDevice") ?? throw Mismatch();
        var hooks = assembly.GetType("Groundwork.Rendering.D3D12.GpuRetirementTestHooks") ?? throw Mismatch();
        var schema = hooks.GetField("SkyQualificationHookSchemaVersion", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        var field = type.GetField("_retirementHooks", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        if (schema?.GetRawConstantValue() is not int version || version != 2 || field is null || !field.IsInitOnly ||
            field.FieldType != hooks || field.GetValue(renderer) is not null) throw Mismatch();
        var constructors = hooks.GetConstructors();
        if (constructors.Length != 1) throw Mismatch();
        var parameters = constructors[0].GetParameters();
        if (parameters.Any(parameter => !parameter.HasDefaultValue || parameter.DefaultValue is not null)) throw Mismatch();
        var observer = new SummitPassMeasurements(renderer, device);
        var arguments = new object?[parameters.Length];
        Action<object> initialize = observer.Initialize;
        Bind("AfterDeviceInitialize", Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(device), initialize.Target, initialize.Method));
        Bind("AfterSkyTimingRetired", (Action<ulong, ulong, double, double, bool>)observer.Retired);
        field.SetValue(renderer, constructors[0].Invoke(arguments));
        return observer;

        void Bind(string name, Delegate callback)
        {
            var index = Array.FindIndex(parameters, parameter => parameter.Name == name);
            if (index < 0 || parameters[index].ParameterType != callback.GetType()) throw Mismatch();
            arguments[index] = callback;
        }
    }

    private void Initialize(object device)
    {
        if (_device is not null) throw Mismatch();
        _thread = Environment.CurrentManagedThreadId;
        _device = device;
        _enable.Invoke(device, null);
    }

    private void Retired(ulong sequence, ulong fence, double frame, double sky, bool hasSky)
    {
        try
        {
            if (_device is null || Environment.CurrentManagedThreadId != _thread) throw Mismatch();
            lock (_gate)
            {
                // Resize and material updates may legitimately redraw the last accepted camera sequence.
                // Only an explicitly armed submission can enter the measurement denominator.
                if (_expectedSequence == 0 || sequence != _expectedSequence) { _unrequested++; return; }
            }
            // The engine invokes this on its render thread only after the actual fence and all frame work retire.
            // Its pending entry is cleared before this callback, permitting this reentrant, same-thread read.
            var timing = _read.Invoke(_device, [sequence, true]) ?? throw Mismatch();
            var sample = new Sample(sequence, fence, Value(0), Value(1), Value(2), Value(3),
                (D3D12OpticalStatus)(_opticalStatus.GetValue(_device) ?? throw Mismatch()));
            RequireSample(sample);
            if (sample.FrameUs != frame) throw Mismatch();
            lock (_gate)
            {
                if (_count == Capacity || sequence <= _lastSequence || fence <= _lastFence || sample.OpticalStatus != _expectedOpticalStatus)
                    throw new InvalidOperationException("The requested Summit optical route fell back or changed at retirement.");
                _samples[_count++] = sample;
                (_lastSequence, _lastFence) = (sequence, fence);
                _expectedSequence = 0;
            }
            double Value(int index) => (double)(_values[index].GetValue(timing) ?? throw Mismatch());
        }
        catch (Exception error)
        {
            lock (_gate) _failure ??= error;
        }
    }

    internal void Arm(D3D12Renderer owner, ulong sequence, D3D12OpticalStatus expectedOpticalStatus)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(owner, _owner) || _expectedSequence != 0 || sequence == 0 ||
                sequence <= _lastSequence || _count == Capacity || _failure is not null ||
                expectedOpticalStatus is not (D3D12OpticalStatus.Disabled or D3D12OpticalStatus.ReadyRasterForeground)) throw Mismatch();
            _expectedSequence = sequence;
            _expectedOpticalStatus = expectedOpticalStatus;
        }
    }

    internal long UnrequestedCallbacks { get { lock (_gate) return _unrequested; } }

    internal bool TryRead(D3D12Renderer owner, ulong sequence, out Sample sample)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(owner, _owner)) throw Mismatch();
            if (_failure is not null) throw new InvalidOperationException("Summit pass observation failed closed.", _failure);
            for (var index = 0; index < _count; index++)
                if (_samples[index].Sequence == sequence) { sample = _samples[index]; return true; }
            sample = default;
            return false;
        }
    }

    internal static void RequireSample(Sample value)
    {
        if (value.Sequence == 0 || value.Fence == 0 || !double.IsFinite(value.FrameUs) || value.FrameUs <= 0 ||
            !double.IsFinite(value.WaterUs) || value.WaterUs < 0 || !double.IsFinite(value.RainUs) || value.RainUs < 0 ||
            !double.IsFinite(value.TerrainUs) || value.TerrainUs < 0 || value.WaterUs > value.FrameUs ||
            value.RainUs > value.FrameUs || value.TerrainUs > value.FrameUs ||
            value.OpticalStatus is not (D3D12OpticalStatus.Disabled or D3D12OpticalStatus.ReadyRasterForeground))
            throw new InvalidOperationException("Invalid retired Summit pass sample.");
    }

    internal static int VerifyContract()
    {
        var valid = new Sample(1, 1, 2, 3, 4, 10);
        RequireSample(valid);
        foreach (var invalid in new[] { valid with { Sequence = 0 }, valid with { Fence = 0 }, valid with { FrameUs = 0 },
            valid with { WaterUs = double.NaN }, valid with { RainUs = double.PositiveInfinity },
            valid with { TerrainUs = -1 }, valid with { WaterUs = 11 }, valid with { OpticalStatus = D3D12OpticalStatus.LegacyFallback },
            valid with { OpticalStatus = D3D12OpticalStatus.UnsupportedCoverage } })
        {
            try { RequireSample(invalid); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException("An invalid Summit pass sample was admitted.");
        }
        NativeSummitPerformance.RequirePinnedCohort();
        Console.WriteLine("PASS: retired Summit sample negative contracts and admitted engine cohort; native execution NOT RUN.");
        return 0;
    }

    private static InvalidOperationException Mismatch() => new("The pinned Summit pass diagnostic ABI/owner contract does not match.");
}
