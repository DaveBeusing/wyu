using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifyClosedTerrainFeedback()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var cases = VolumeExploration.ClosedTerrainCases;
        foreach (var name in cases)
            Check(RunEditProofWorld(world => VolumeExploration.VerifyClosedTerrainCase(world, name, cancel.Token)) == name,
                $"Closed terrain case {name} did not finish.");
        Console.WriteLine($"PASS: real coordinator closed at {string.Join(", ", cases)}; terminal notice without retry, unchanged root and inventory, no committed receipt.");
    }
}

internal sealed partial class VolumeExploration
{
    internal static readonly string[] ClosedTerrainCases = ["aim", "seal", "generation"];

    internal static async Task<string> VerifyClosedTerrainCase(WorldSafetyPorts world, string name, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        using var terrain = exploration.CreateTerrain(restore: false);
        await exploration.VerifyClosedTerrainAsync(terrain, planet, name, token).ConfigureAwait(false);
        Check(terrain.Statistics is { Stopped: true, Readers: 0, Generations: 0 } settled && settled.Used == default,
            "Closed terrain retained readers, generations or charges.");
        return name;
    }

    private async Task VerifyClosedTerrainAsync(VolumeStreamingCoordinator terrain, ReferencePlanet source, string name,
        CancellationToken token)
    {
        var position = source.FindSpawnCandidates().First();
        var state = new PlanetWalkState(position, East, default);
        var selection = SelectTerrain(position, East);
        Check(terrain.View.Frame.TryRebase(position, out var frame), "Closed terrain fixture frame refused.");
        var view = terrain.ChangeView(frame, 1);
        Check(terrain.ConfirmMask(view), "Closed terrain fixture mask refused.");
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1, MeshBytes,
            Charge(selection), Field, out var baseline) == VolumeAdmission.Accepted && baseline is not null,
            "Closed terrain fixture baseline refused.");
        using (var work = baseline!)
        {
            Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "Closed terrain fixture baseline failed.");
            _ = await PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
        }
        // The published BeginTick stays open for the edit's own tick, as in the exploration loop.
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));

        TerrainEditAim target = default;
        foreach (var pitch in new[] { -0.25f, -0.4f, -0.55f, -0.8f })
        {
            _pitch = pitch;
            target = AimTerrainEdit(terrain, state, VolumeBrushOperation.Remove);
            if (target.Status == TerrainEditAimStatus.Target)
                break;
        }
        Check(target.Status == TerrainEditAimStatus.Target, "Closed terrain fixture found no real edit target.");
        Check(!HoldClosedTerrain(terrain), "Open terrain was held as closed.");

        using var audio = _audio = new GameplayAudioRuntime(openDevice: false);
        var root = _ports.Committed.Read().Root;
        var published = _published;
        var inventory = ReadInventory();
        Check(inventory is not null, "Closed terrain fixture has no inventory.");
        ulong editTick;
        if (name == "generation")
        {
            editTick = await CloseDuringGenerationAsync(terrain, state, target, token).ConfigureAwait(false);
        }
        else
        {
            if (name == "aim")
            {
                terrain.Stop();
                var closed = AimTerrainEdit(terrain, state, VolumeBrushOperation.Remove);
                Check(closed.Status == TerrainEditAimStatus.Closed && TerrainAimNotice(closed) == TerrainClosedNotice,
                    $"A closed coordinator was reported as {closed.Status}.");
            }
            else
                _editStageForProof = stage => { if (stage == TerrainEditStage.Sealed) terrain.Stop(); };
            _notices.Clear();
            editTick = _tick + 1;
            // No renderer exists here: reaching a frame or a recovery load would fail this proof.
            var outcome = await ApplyTerrainEditAsync(terrain, null!, state, target, VolumeBrushOperation.Remove, null, token)
                .ConfigureAwait(false);
            Check(outcome == TerrainPublicationOutcome.Closed && CurrentNotice == TerrainClosedNotice,
                $"Closed edit reported {outcome}: {CurrentNotice}");
        }

        Check(!TerrainClosedNotice.Contains("try again", StringComparison.Ordinal) &&
            !TerrainClosedNotice.Contains("retry", StringComparison.Ordinal) &&
            !TerrainClosedNotice.Contains("Wait", StringComparison.Ordinal), "The terminal notice offers a retry.");
        Check(ReferenceEquals(root, _ports.Committed.Read().Root) && published == _published &&
            ReferenceEquals(inventory, ReadInventory()), "A closed edit changed committed terrain or inventory.");
        var known = terrain.TryReadEdit(editTick, 1, out var status, out var receipt);
        Check(known == (name != "aim") && receipt is null && (!known || status == VolumeEditStatus.Rejected),
            $"A closed edit kept receipt state {status}.");

        Check(audio.PendingActions == 0, "A closed edit was heard.");

        // An open panel must not trap the player behind the terminal notice.
        _constructionOpen = _testMenu = true;
        _buildRefund = default(BuildCommand);
        _buildQuestion = BuildStrip.AskOverload("");
        _pack.Open();
        _notices.Clear();
        Check(HoldClosedTerrain(terrain) && CurrentNotice == TerrainClosedNotice &&
            !_pack.IsOpen && !_constructionOpen && !_testMenu && _buildRefund is null && _buildQuestion is null, "Closed terrain did not hold on its terminal notice.");

        Check(terrain.TryReserveCheckpoint(_tick) is null, "Closed terrain reserved a checkpoint.");
        foreach (var sessionMenu in new[] { false, true })
        {
            var completion = new ManualSaveCompletion(new(VolumeSlotStatus.Busy), Settling: false, TerrainClosed: true);
            Check(ManualSaveNotice(completion, "F5", sessionMenu) == TerrainClosedSaveNotice && !completion.CanLeave,
                "A save on closed terrain offered a retry or claimed success.");
        }
    }

    // LoadAsync needs a native renderer from the mask onward. This drives the same admission,
    // worker and settlement around it with the coordinator closed while the work is admitted.
    private async Task<ulong> CloseDuringGenerationAsync(VolumeStreamingCoordinator terrain, PlanetWalkState state,
        TerrainEditAim target, CancellationToken token)
    {
        var begin = await BeginAsync(token).ConfigureAwait(false);
        // BeginTick reports only a reopened movement gate, which is already open here.
        terrain.BeginTick(begin);
        var center = target.Center;
        var edit = new VolumeBrushIntent(begin.Tick, 1, target.Revision, new(center.X - 1, center.Y - 1, center.Z - 1),
            new(center.X + 1, center.Y + 1, center.Z + 1), VolumeBrushOperation.Remove, 0);
        Check(terrain.SealEditTick(begin.Tick, Descriptor, [edit]) == VolumeAdmission.Accepted, "Closed terrain fixture seal refused.");
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        var view = terrain.ChangeView(_published.View.Frame, _published.View.RendererEpoch);
        Check(terrain.ConfirmMask(view), "Closed terrain fixture edit mask refused.");
        var (work, admission) = await AdmitTerrainAsync(terrain, new(VolumeWorkClass.FirstEdit, view, target.Revision,
            target.Revision + 1, SelectTerrain(state.Position, East, edit), edit),
            System.Diagnostics.Stopwatch.GetTimestamp(), token).ConfigureAwait(false);
        Check(admission == VolumeAdmission.Accepted && work is not null, "Closed terrain fixture edit admission refused.");
        using (work!)
        {
            terrain.Stop();
            Check(!await ExecuteTerrainAsync(work!, token).ConfigureAwait(false), "Closed terrain completed edit generation.");
        }
        var outcome = SettleRejectedEdit(terrain, edit, TerrainPublicationOutcome.WorkRejected);
        Check(outcome == TerrainPublicationOutcome.Closed &&
            TerrainEditNotice(outcome, _published.TerrainRevision, 0, CaveOre) == TerrainClosedNotice,
            $"Closure during generation settled as {outcome}.");
        return begin.Tick;
    }
}
