using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Platform.Windows;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Opens the start menu in the window of the worlds. A world then needs no second window.</summary>
/// <param name="MissionFolder">The save folder of a mission.</param>
/// <param name="Notice">Why the last choice did not work, or nothing.</param>
internal sealed record StartRequest(Func<int, string> MissionFolder, string Notice)
{
    /// <summary>The chosen mission, which has a host of its own.</summary>
    internal int? Mission { get; set; }
}

/// <summary>The worlds and missions of this player.</summary>
internal sealed class StartLibrary(string root, string testRoot, bool test, Func<int, string>? missionFolder, Func<AlphaSettings> settings) : IStartLibrary, IDisposable
{
    private static readonly (string Name, string Detail)[] Missions =
    [
        ("Rescue", "Find the beacon, repair it and fly home."),
        ("Rescue: second save", "The same mission with a save of its own."),
        ("Rescue: three stone", "Starts with the stone in the pack."),
        ("Rescue: built beacon", "Starts after the building."),
        ("Rescue: ready for flight", "Starts when the rescue signal is sent."),
    ];

    private readonly WorldLibrary _worlds = new(root, test), _testWorlds = new(testRoot, test: true);

    public IWorldLibrary Worlds => _worlds;
    public IWorldLibrary TestWorlds => _testWorlds;

    public ValueList<MissionStep> Briefing => GuideMission(settings().KeyMap);

    /// <summary>The four steps of the rescue mission with the keys in use.</summary>
    internal static ValueList<MissionStep> GuideMission(KeyBindings keys) =>
    [
        new("Move", $"Move with {keys.MoveNames()}. Look and aim with the mouse."),
        new("Mine", $"Follow the objective marker. Aim at orange stone and press {keys.Name(GameKey.Dig)} to mine."),
        new("Build", $"Follow the build marker. Aim at the marked pad and press {keys.Name(GameKey.Dig)} to build and activate."),
        new("Save", "Esc opens Pause. Select Save to keep progress. Continue resumes it from this menu."),
    ];

    public LastGame? FindLast()
    {
        var mission = missionFolder is null ? null : SaveTime.OfMission(missionFolder(0));
        if (_worlds.FindNewest() is { } world && !(mission > world.Saved))
            return new(new(world.Title, SaveTime.Format(world.Saved)), world.Id);
        return mission is { } saved ? new(new(Missions[0].Name, SaveTime.Format(saved)), null) : null;
    }

    public ValueList<MissionEntry> ReadMissions() =>
    [
        .. Missions.Select((mission, index) => new MissionEntry(index.ToString(System.Globalization.CultureInfo.InvariantCulture), mission.Name, mission.Detail,
            missionFolder is not null && SaveTime.OfMission(missionFolder(index)) is { } saved ? SaveTime.Format(saved) : "")),
        new(StartPages.TestWorlds, "Test worlds", "Worlds with test actions, apart from your own."),
    ];

    public void Dispose()
    {
        _worlds.Dispose();
        _testWorlds.Dispose();
    }
}

internal static partial class GameHost
{
    /// <summary>Shows the pages before a world until the player has chosen one.</summary>
    /// <returns>The open world, or null when the player leaves or chose a mission.</returns>
    private static async Task<(VolumeWorldSlot? Slot, bool Test)> RunStartScreensAsync(WindowsHostModule window, AlphaOverlay overlay,
        StartScreens screens, MenuRenderer renderer, Func<AlphaSettings> settings, StartRequest? request, AlphaDiagnostics? diagnostics, CancellationToken token)
    {
        var started = Stopwatch.GetTimestamp();
        var drawn = overlay.Interface!;
        var events = new MenuEvents();
        var performance = new AlphaPerformance(overlay);
        MenuState? shown = null;
        VolumeWorldSlot? slot = null;
        diagnostics?.Enter("GraphicsStartup");
        try
        {
            // The files are already read while the graphics start, so Continue costs no time of its own.
            await renderer.StartAsync(token).ConfigureAwait(false);
            diagnostics?.Enter("StartMenu");
            await screens.FindLastAsync().ConfigureAwait(false);
            _ = window.Capture();
            _ = screens.Handle([]);
            var typing = false;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                drawn.Look = screens.Look ?? settings().Look;
                var page = screens.Show(drawn.Page);
                if (!ReferenceEquals(page, shown))
                {
                    // The text stays readable for scripts, and it is what the player sees if the interface cannot be drawn.
                    overlay.Mirror = MenuView.Read(page);
                    drawn.SetMenu(page);
                    drawn.Publish();
                    if (shown is null)
                        diagnostics?.Write("start-menu", FormattableString.Invariant($"ms={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0}"));
                    shown = page;
                }
                if (typing != screens.WantsText)
                    window.SetTextInput(typing = !typing);
                renderer.Draw();
                await Task.Delay(16, token).ConfigureAwait(false);

                var input = window.Capture();
                if (!typing)
                    performance.Handle(input, settings().KeyMap);
                performance.Update(null);
                switch (screens.Handle(events.Read(input), MenuEvents.IsInterrupted(input)))
                {
                    case StartAction.Exit:
                        return default;
                    case StartAction.Mission:
                        request!.Mission = screens.Mission;
                        return default;
                    case StartAction.World:
                        var library = (WorldLibrary)screens.Library;
                        slot = library.Take();
                        drawn.Look = settings().Look;
                        var loading = DescribeLoading(slot, "Starting the graphics");
                        overlay.Mirror = $"Loading {loading.World}\nSeed {loading.Seed}\n{loading.Step}";
                        drawn.SetLoading(loading);
                        drawn.SetMenu(null);
                        drawn.Publish();
                        await renderer.DrawLastAsync(token).ConfigureAwait(false);
                        return (slot, library.IsTest);
                }
            }
        }
        catch
        {
            // The caller never gets the world, so nobody else would close it.
            slot?.Dispose();
            throw;
        }
        finally
        {
            window.SetTextInput(false);
            drawn.SetMenu(null);
            try { await screens.SettleAsync().ConfigureAwait(false); }
            finally { await StopMenuRendererAsync().ConfigureAwait(false); }
        }

        async Task StopMenuRendererAsync()
        {
            try { await renderer.DisposeAsync().ConfigureAwait(false); }
            catch
            {
                slot?.Dispose();
                throw;
            }
            finally
            {
                if (renderer.HasFailed)
                    diagnostics?.MarkGraphicsFailure();
            }
        }
    }

    private static LoadingState DescribeLoading(VolumeWorldSlot slot, string step) =>
        new(WorldName.Read(slot.Root, slot.Id) ?? slot.Cave?.DisplayName ?? slot.Planet!.Name, step) { Seed = (slot.Cave?.Descriptor ?? slot.Planet!.Descriptor).Seed };
}
