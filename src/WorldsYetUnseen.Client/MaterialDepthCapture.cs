using System.Buffers.Binary;
using System.Security.Cryptography;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>Three requested lighting baselines; no native callback performs IO or waits.</summary>
internal sealed class MaterialDepthCapture(D3D12NativePresentTrace presentTrace)
{
    private Pending? _pending;
    private string? _firstDepthHash;
    private int _completed;
    private long _owner;
    private long _chain;

    internal static object BuildIdentity() => new
    {
        provider = Identity(typeof(D3D12Renderer)), client = Identity(typeof(MaterialDepthCapture)),
    };

    private static object Identity(Type type)
    {
        using var file = File.OpenRead(type.Assembly.Location);
        return new { assembly = type.Assembly.FullName, sha256 = Convert.ToHexStringLower(SHA256.HashData(file)),
            informationalVersion = type.Assembly.GetCustomAttributes(false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().SingleOrDefault()?.InformationalVersion };
    }

    internal void Attach(D3D12Renderer renderer) => renderer.ConfigureMaterialPresentReadback(3,
        sequence => Volatile.Read(ref _pending)?.Sequence == sequence,
        frame =>
        {
            var pending = Volatile.Read(ref _pending);
            if (pending is null || pending.Sequence != frame.Sequence || !pending.Result.TrySetResult(frame))
                throw new InvalidOperationException("Unexpected or duplicate material depth completion.");
        });

    internal void Arm(ulong sequence)
    {
        if (sequence == 0 || _completed >= 3 || Interlocked.CompareExchange(ref _pending, new(sequence), null) is not null)
            throw new InvalidOperationException("A material depth request is already pending or its budget is exhausted.");
    }

    internal async Task<object> WriteAsync(D3D12Renderer renderer, ulong sequence, string directory,
        string name, nint capturedWindow, CancellationToken token)
    {
        var pending = Volatile.Read(ref _pending) ?? throw new InvalidOperationException("No material depth request.");
        var frame = await pending.Result.Task.WaitAsync(token).ConfigureAwait(false);
        var state = renderer.Read();
        if (pending.Sequence != sequence || frame.Sequence != sequence || state.LastPresentedSequence != sequence ||
            frame.Width != 1920 || frame.Height != 1080 || state.AppliedWidth != frame.Width || state.AppliedHeight != frame.Height ||
            frame.Color.Length != 1920 * 1080 * 4 || frame.Depth.Length != 1920 * 1080)
            throw new InvalidDataException("Material depth does not identify the exact requested 1080p Present.");
        if (frame.RendererOwner <= 0 || frame.SwapChainLifetime <= 0 || frame.TargetRevision == 0 ||
            frame.DrawFence == 0 || frame.PresentFence <= frame.DrawFence ||
            _owner != 0 && _owner != frame.RendererOwner || _chain != 0 && _chain != frame.SwapChainLifetime)
            throw new InvalidDataException("Material depth renderer/chain/fence identity changed.");
        _owner = frame.RendererOwner;
        _chain = frame.SwapChainLifetime;
        var calls = presentTrace.Read(out var dropped);
        if (dropped != 0) throw new InvalidDataException("The material Present trace overflowed.");
        var call = calls.Single(item => item.SwapChainLifetime == frame.SwapChainLifetime && item.QueueFence == frame.PresentFence);
        if (call.HResult != 0 || call.ProcessId != Environment.ProcessId || capturedWindow == 0 ||
            call.WindowHandle != (ulong)(nuint)capturedWindow ||
            call.SwapChainAddress == 0 || call.BeforeQpc <= 0 || call.AfterQpc < call.BeforeQpc)
            throw new InvalidDataException("Material depth lacks its successful native Present call.");
        var depthBytes = EncodeDepth(frame.Depth.Span, out var covered);
        var depthHash = Convert.ToHexStringLower(SHA256.HashData(depthBytes));
        if (_firstDepthHash is { } first && first != depthHash)
            throw new InvalidDataException("Lighting-only changes altered the fixed material geometry depth.");
        _firstDepthHash ??= depthHash;
        var color = Write(name + ".rgba8", frame.Color.Span);
        var depth = Write(name + ".depth.f32le", depthBytes);
        Volatile.Write(ref _pending, null);
        _completed++;
        return new { sequence, frame.Width, frame.Height, frame.RendererOwner, frame.SwapChainLifetime,
            frame.TargetRevision, frame.DrawFence, frame.PresentFence, nativePresent = call, color, depth, coveredPixels = covered,
            encoding = "top-down row-major RGBA8 output plus nonlinear device D32_FLOAT little-endian [0,1], clear/far=1",
            endpoint = "same retired native back buffer; desktop BMP is a separate observation of the held Present" };

        object Write(string file, ReadOnlySpan<byte> bytes)
        {
            using var output = File.Open(Path.Combine(directory, file), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(bytes);
            return new { file, bytes = bytes.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
        }
    }

    internal void VerifyComplete()
    {
        if (_completed != 3 || Volatile.Read(ref _pending) is not null)
            throw new InvalidOperationException("All three material depth baselines must complete.");
    }

    private static byte[] EncodeDepth(ReadOnlySpan<float> values, out int covered)
    {
        var bytes = new byte[checked(values.Length * sizeof(float))];
        covered = 0;
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            if (value is not (>= 0 and <= 1)) throw new InvalidDataException("Invalid native material depth.");
            if (value < 1) covered++;
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(index * sizeof(float)), value);
        }
        if (covered == 0) throw new InvalidDataException("Material depth contains only clear pixels.");
        return bytes;
    }

    internal static void VerifyContract()
    {
        var bytes = EncodeDepth([-0f, .25f, 1f], out var covered);
        if (bytes.Length != 12 || covered != 2 || BinaryPrimitives.ReadInt32LittleEndian(bytes) != int.MinValue ||
            BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)) != BitConverter.SingleToInt32Bits(.25f) ||
            BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8)) != BitConverter.SingleToInt32Bits(1f))
            throw new InvalidDataException("Material depth packing did not preserve float bits.");
        foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -float.Epsilon, 1.0001f, 1f })
        {
            try { _ = EncodeDepth([value], out _); }
            catch (InvalidDataException) { continue; }
            throw new InvalidDataException("Invalid or all-clear material depth was accepted.");
        }
    }

    private sealed record Pending(ulong Sequence)
    {
        internal TaskCompletionSource<D3D12MaterialFrame> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
