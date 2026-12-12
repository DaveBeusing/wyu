using System.Collections.Immutable;

namespace WorldsYetUnseen.Client;

internal enum WorldCatalogueScanStatus { Ready, MissingRoot, Unavailable }

internal sealed record WorldCataloguePage(ImmutableArray<Guid> Slots, bool HasMore,
    WorldCatalogueScanStatus Status, int ExaminedEntries);

// A cursor, not a materialized directory listing. Each page has a fixed scan and
// identity budget; selected-entry checkpoint inspection is a separate operation.
internal sealed class WorldCatalogueReader(string root) : IDisposable
{
    internal const int MaximumWorldsPerPage = 32;
    internal const int MaximumScannedEntriesPerPage = 256;
    private readonly string _requestedRoot = root;
    private string _root = root;
    private WorldCatalogueDirectory? _directory;
    private IEnumerator<string>? _entries;
    private string? _pendingEntry;
    private Guid? _retainedWorld;
    private bool _retainOnNextPage;
    private bool _started;
    private bool _finished;
    private bool _disposed;
    private WorldCatalogueScanStatus _status = WorldCatalogueScanStatus.Ready;

    internal WorldCataloguePage Refresh(Guid? retainWorld = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CloseEnumeration();
        _pendingEntry = null;
        _retainedWorld = retainWorld is { } id && id != Guid.Empty ? id : null;
        _retainOnNextPage = _retainedWorld is not null;
        _started = _finished = false;
        _status = WorldCatalogueScanStatus.Ready;
        return ReadNext();
    }

    internal WorldCataloguePage ReadNext()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_finished) return new([], false, _status, 0);
        var worlds = new List<Guid>(MaximumWorldsPerPage);
        var examined = 0;
        try
        {
            if (!_started)
            {
                _started = true;
                _directory = new WorldCatalogueDirectory(_requestedRoot);
                _root = _directory.Root;
                if (_retainedWorld is { } selected && !WorldExists(selected))
                    _retainedWorld = null;
                _entries = Directory.EnumerateFileSystemEntries(_root, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = false,
                    IgnoreInaccessible = false,
                    AttributesToSkip = 0,
                    ReturnSpecialDirectories = false,
                }).GetEnumerator();
            }
            if (_retainOnNextPage && _retainedWorld is { } retained)
            {
                worlds.Add(retained);
                _retainOnNextPage = false;
            }
            while (!_finished && examined < MaximumScannedEntriesPerPage && worlds.Count < MaximumWorldsPerPage)
            {
                string path;
                if (_pendingEntry is { } pending)
                {
                    path = pending;
                    _pendingEntry = null;
                }
                else
                {
                    if (!_entries!.MoveNext())
                    {
                        FinishEnumeration();
                        break;
                    }
                    path = _entries.Current;
                }
                examined++;
                if (TryWorld(path, out var id) && id != _retainedWorld && !worlds.Contains(id))
                    worlds.Add(id);
            }
            // Look ahead only within this page's scan budget. At an exact scan
            // boundary HasMore is conservative: the next bounded page may be empty.
            if (!_finished && _pendingEntry is null && examined < MaximumScannedEntriesPerPage)
            {
                if (_entries!.MoveNext())
                {
                    examined++;
                    _pendingEntry = _entries.Current;
                }
                else
                    FinishEnumeration();
            }
            worlds.Sort();
            return new(worlds.ToImmutableArray(), !_finished, _status, examined);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return Fail(WorldCatalogueScanStatus.MissingRoot, examined);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            return Fail(WorldCatalogueScanStatus.Unavailable, examined);
        }
    }

    private bool TryWorld(string path, out Guid id)
    {
        var name = Path.GetFileName(path).AsSpan();
        if (name.EndsWith(".wyu", StringComparison.OrdinalIgnoreCase))
            return Guid.TryParseExact(name[..^4], "N", out id) && id != Guid.Empty;
        if (!Guid.TryParseExact(name, "N", out id) || id == Guid.Empty)
            return false;
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.Directory) == 0)
                return false;
            // A present manifest is the canonical discovery entry. Directories
            // are included only as recovery entries when that manifest is absent.
            return !Exists(Path.Combine(_root, $"{id:N}.wyu"));
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return false; // The enumerated entry disappeared; refresh can find a replacement.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return true; // Keep a recognizable identity with unavailable metadata.
        }
    }

    private bool WorldExists(Guid id) =>
        Exists(Path.Combine(_root, $"{id:N}.wyu")) || Exists(Path.Combine(_root, id.ToString("N")));

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return false; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; }
    }

    private WorldCataloguePage Fail(WorldCatalogueScanStatus status, int examined)
    {
        _status = status;
        FinishEnumeration();
        return new([], false, status, examined);
    }

    private void FinishEnumeration()
    {
        _finished = true;
        CloseEnumeration();
    }

    private void CloseEnumeration()
    {
        try { _entries?.Dispose(); }
        finally
        {
            _entries = null;
            _directory?.Dispose();
            _directory = null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        CloseEnumeration();
        _disposed = true;
    }
}
