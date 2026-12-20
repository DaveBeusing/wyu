using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class RetainedExactSlideProof
{
    private static readonly JsonSerializerOptions RetainedJson = new() { IncludeFields=true };
    // Syntax and drive classification precede any readiness, attributes or file open.
    private static string RequireLocalPacket(string packet, Func<string, DriveType> classify)
    {
        if (string.IsNullOrEmpty(packet) || packet.Length is < 3 or > 32767 ||
            !char.IsAsciiLetter(packet[0]) || packet[1] != ':' || (packet[2] != (char)92 && packet[2] != '/') ||
            packet.AsSpan(2).Contains(':') || packet.IndexOf((char)0) >= 0 || !Path.IsPathFullyQualified(packet))
            throw new InvalidDataException("A local drive-letter absolute retained packet is required.");
        if (!OperatingSystem.IsWindows()) throw new InvalidDataException("Retained packet requires Windows local paths.");
        var root = Path.GetPathRoot(packet)!;
        if (classify(root) is DriveType.Network or DriveType.Unknown or DriveType.NoRootDirectory)
            throw new InvalidDataException("Retained packet must be on a classified local drive.");
        return Path.GetFullPath(packet);
    }

    internal static void VerifyLocalPaths()
    {
        int driveQueries = 0;
        foreach (var path in new[] { "", "relative", "C:relative", "/root", @"\\server\share", "//server/share",
            @"\\?\C:\packet", @"\\.\C:\packet", "C:/packet:stream", "C:/packet/child:stream",
            "C:/packet" + (char)0 + "suffix", "1:/packet", new string('x',32768) })
        {
            bool rejected = false;
            try { _ = RequireLocalPacket(path, _ => { driveQueries++; return DriveType.Fixed; }); }
            catch (InvalidDataException) { rejected = true; }
            if (!rejected || driveQueries != 0) throw new InvalidOperationException("Unsafe packet path reached drive or file I/O.");
        }
        if (!OperatingSystem.IsWindows()) return;
        foreach (var kind in new[] { DriveType.Network, DriveType.Unknown, DriveType.NoRootDirectory })
        {
            bool rejected = false;
            try { _ = RequireLocalPacket("C:/retained-proof-not-opened", _ => kind); }
            catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new InvalidOperationException("Non-local packet drive admitted.");
        }
        _ = RequireLocalPacket("C:/retained-proof-not-opened", _ => DriveType.Fixed);
    }

    internal static int Run(string packet)
    {
        try
        {
            VerifyLocalPaths();
            packet = RequireLocalPacket(packet, static root => new DriveInfo(root).DriveType);
            using var report = JsonDocument.Parse(Read("replay-result.json", 1048576,
                "F0DB8C88FBB36648FBF50BF440FB2795AADDE9821D0C4BE09A81369A15D8D36D"));
            var a = Read("inputs/volume.a", VolumeCheckpointCodec.MaximumBytes, "6B92665CDDFE8A770CFA42D96A16D836F60C0ADD83542D02E8B0BF84D3E05909");
            var b = Read("inputs/volume.b", VolumeCheckpointCodec.MaximumBytes, "DD4BA1070CBDBB8E978881E04B2397E993EEF5208D31463A691A6E07A8E13157");
            using var inspection = JsonDocument.Parse(Read("inputs/original-inspection-report.json",65536,"5BDCB686C417F6A84831F71367F3256E5BE51A6BC34BED980B06FD5CBDB4CC33"));
            var seed=inspection.RootElement.GetProperty("descriptor").GetProperty("Seed").GetUInt64();
            var foot=JsonSerializer.Deserialize<PlanetVector>(report.RootElement.GetProperty("originalSavedLandingFoot").GetRawText(),RetainedJson);
            var checkpoints = new List<VolumeCheckpoint>();
            ReferencePlanet? planet = null;
            foreach (var bytes in new[] { a, b })
            {
                var slot = new Guid(bytes.AsSpan(10,16));
                var lineage = new Guid(bytes.AsSpan(26,16));
                var world = new Guid(bytes.AsSpan(66,16));
                planet = new ReferencePlanet(world, seed);
                var decoded = VolumeCheckpointCodec.Decode(bytes, slot, lineage, planet.Descriptor);
                if (decoded.Status != VolumeCheckpointStatus.Valid || decoded.Checkpoint is null)
                    throw new InvalidDataException("Retained checkpoint refused by current public codec.");
                checkpoints.Add(decoded.Checkpoint);
            }
            var checkpoint = checkpoints.Single(c => c.Generation == 13);
            if (checkpoint.Tick != 90734 || checkpoint.TerrainRevision != 1 || checkpoint.Player is null ||
                report.RootElement.GetProperty("inventoryLoad").GetProperty("SpeedScale").GetDouble() != 1)
                throw new InvalidDataException("Retained generation, revision, actor or unit speed differs.");
            var player = checkpoint.Player.Value;
            var recorded = JsonSerializer.Deserialize<PlanetWalkState>(report.RootElement.GetProperty("originalPlayer").GetRawText(),RetainedJson);
            if (player != recorded) throw new InvalidDataException("Retained original actor differs.");
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(160));
            int contexts = 0;
            foreach (var context in report.RootElement.GetProperty("contexts").EnumerateArray())
            {
                GameHost.VerifyRetainedExactSlide(checkpoint, planet!, foot, context, contexts == 0, cancellation.Token);
                contexts++;
            }
            if (contexts != 4) throw new InvalidDataException("Four retained contexts required.");
            Console.WriteLine("PASS: retained generation13 ExactSlide, four unchanged selections x nine original inputs; read-only checkpoint, real Core draft publication, no native/flight/yaw/performance qualification.");
            return 0;

            byte[] Read(string relative, int maximum, string expected)
            {
                var path = Path.GetFullPath(Path.Combine(packet, relative));
                // Check ancestors before descendants; never traverse an already visible reparse ancestor.
                var chain = new Stack<FileSystemInfo>();
                for (FileSystemInfo? item = new FileInfo(path); item is not null;
                     item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
                    chain.Push(item);
                foreach (var item in chain)
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse retained input forbidden.");
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length < 202 || stream.Length > maximum) throw new InvalidDataException("Retained input length.");
                var bytes = new byte[checked((int)stream.Length)]; stream.ReadExactly(bytes);
                if (Convert.ToHexString(SHA256.HashData(bytes)) != expected) throw new InvalidDataException("Retained input hash mismatch.");
                return bytes;
            }
        }
        catch (Exception exception) { Console.Error.WriteLine(exception); return 1; }
    }
}

internal static partial class GameHost
{
    internal static void VerifyRetainedExactSlide(VolumeCheckpoint checkpoint, ReferencePlanet planet, PlanetVector foot, JsonElement context, bool commitMovement, CancellationToken token)
    {
        var clock = new AuroraAdmissionClock();
        var timeout = TimeSpan.FromSeconds(2);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota) ?? throw new InvalidOperationException("Retained runtime reservation.");
        var runtime = RuntimeSafetyAuthority.Create(clock, new(timeout,timeout,timeout), reservation);
        var settlement = ShutdownSettlement.Pending;
        try
        {
            if (!runtime.TryAllocateWorldId(out var id)) throw new InvalidOperationException("Retained runtime world.");
            var world = runtime.OpenWorld(id, WorldQuota, new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Starter), new ExplorationJobScope(), completedTick: checkpoint.Tick);
            VolumeExploration.VerifyRetainedExactSlide(world, checkpoint, planet, foot, context, commitMovement, token).GetAwaiter().GetResult();
        }
        finally
        {
            var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            clock.Advance(timeout); _ = deadline.IsExpired(clock); settlement = runtime.SettleStop();
        }
        if (settlement != ShutdownSettlement.Released) throw new InvalidOperationException("Retained runtime did not release.");
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task VerifyRetainedExactSlide(WorldSafetyPorts world, VolumeCheckpoint checkpoint,
        ReferencePlanet planet, PlanetVector foot, JsonElement context, bool commitMovement, CancellationToken token)
    {
        var player = checkpoint.Player!.Value;
        var camera = context.GetProperty("Camera");
        var support = context.GetProperty("SupportCells").GetInt32();
        var focus = new PlanetVector(camera.GetProperty("X").GetDouble(), camera.GetProperty("Y").GetDouble(), camera.GetProperty("Z").GetDouble());
        // Recreate the frozen camera/window through public planning; never substitute a smaller selection.
        var selection = VolumeStreamingSelection.Select(planet.Descriptor, focus, East, width:4, supportCells:support).WithFineMeshes();
        // Restored landing intentionally retains the neighbouring window, at the same camera.
        if (context.GetProperty("name").GetString() == "actual-restored-landing12")
        {
            selection = VolumeAuroraProfile.SelectRestoredLanding(planet.Descriptor, player.Position, foot);
        }
        var minimum = context.GetProperty("Minimum");
        Require(selection.Minimum == new LatticeBrick(minimum.GetProperty("X").GetInt64(),minimum.GetProperty("Y").GetInt64(),minimum.GetProperty("Z").GetInt64()) &&
            selection.Camera == new LatticeCoordinate((long)focus.X,(long)focus.Y,(long)focus.Z) && selection.Requests.Length == 64 &&
            selection.Requests.ToArray().All(request => request.Stride == 1), "Retained exact selection mismatch.");
        using var exploration = new VolumeExploration(world, planet, null!,null,null,null,null,volumeAurora:new()) { _tick=checkpoint.Tick };
        var unit = exploration.Charge(selection);
        var baseline=unit.Retained+unit.Retained;
        baseline=baseline with { LeaseSlots=baseline.LeaseSlots+16,CpuBytes=baseline.CpuBytes+32L*OverlayLimit };
        var limits=new VolumeStreamingLimits(baseline+unit+unit+unit+unit,baseline,unit,unit,unit,unit,12,12,256);
        using var terrain=checkpoint.RestoreTerrain(world,planet.Field,limits,OverlayLimit,static material=>material is 1 or 2);
        var frame=PlanetLocalFrame.Create(player.Position);
        if (frame.Revision <= terrain.View.Frame.Revision)
            Require(terrain.View.Frame.TryRebase(player.Position,out frame),"Retained frame rebase.");
        var view=terrain.ChangeView(frame,terrain.View.RendererEpoch);
        Require(terrain.ConfirmMask(view),"Retained mask.");
        Require(terrain.TryStage(VolumeWorkClass.Movement,selection,0,checkpoint.TerrainRevision,exploration.MeshBytes,unit,planet.Field,out var work)==VolumeAdmission.Accepted && work is not null,"Retained stage.");
        using(work)
        {
            Require(work!.Execute(token),"Retained generation.");
            _=await exploration.BeginAsync(token).ConfigureAwait(false);
            var cut=await exploration.SealAsync(BarrierKind.CommitResults,token).ConfigureAwait(false);
            var prepared=terrain.TryPreparePublication(work.Generation,cut,[]) ?? throw new InvalidOperationException("Retained prepare.");
            Require(exploration.Finish(cut,prepared).Status==BarrierStatus.Committed,"Retained publication.");
            using var registration=terrain.TryRegisterFrame(work.Generation,view,1) ?? throw new InvalidOperationException("Retained frame.");
            Require(terrain.AcknowledgeFrame(registration),"Retained frame ack."); exploration.Drain(terrain);
            var begin=await exploration.BeginAsync(token).ConfigureAwait(false); Require(terrain.BeginTick(begin),"Retained BeginTick.");
            var before=world.Publication.Committed.Read();
            using var lease=terrain.TryRead() ?? throw new InvalidOperationException("Retained lease.");
            Require(lease.Info.PlanIdentity==context.GetProperty("actualPublishedTerrain").GetProperty("PlanIdentity").GetString(),"Retained plan identity.");
            long triangles=0; foreach(var mesh in lease.Meshes) triangles+=mesh.Triangles.Length;
            Require(triangles==context.GetProperty("actualTriangleTotal").GetInt64(),"Retained triangle inventory.");
            VolumeMovementDraft? accepted=null;
            foreach(var input in context.GetProperty("queries").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                var forward=input.GetProperty("actualForward").GetDouble(); var right=input.GetProperty("actualRight").GetDouble();
                var draft=terrain.TryPlanMovement(player,forward,right,VolumeWalkingPolicy.ExactSlide,out var status,VolumeQueryLimits.Default);
                Require(VolumeQueryLimits.Default.TriangleTests==2_000_000 && VolumeQueryLimits.Default.Iterations==64,"Retained limits.");
                Require(status==VolumeQueryStatus.Clear && draft is not null,"Retained ExactSlide query refused: "+status);
                var result=draft!.Result;
                Require(result.Status is PlanetWalkStatus.Held or PlanetWalkStatus.Moved,"Retained result classification.");
                Require(Finite(result.State.Position)&&Finite(result.State.Velocity)&&Finite(result.State.Heading),"Retained finite state.");
                var p=result.State.Position; var length=Math.Sqrt(p.X*p.X+p.Y*p.Y+p.Z*p.Z);
                var radius=PlanetSurfaceWalker.BodyRadius; var height=PlanetSurfaceWalker.BodyHeight;
                PlanetVector At(double h)=>new(p.X+p.X/length*h,p.Y+p.Y/length*h,p.Z+p.Z/length*h);
                var clearance=lease.Sweep(new VolumeCapsule(At(radius),At(height-radius),radius),default,VolumeQueryLimits.Default);
                Require(clearance.Status==VolumeQueryStatus.Clear,"Retained independent public final clearance.");
                var now=world.Publication.Committed.Read();
                Require(ReferenceEquals(before.Root,now.Root)&&before.Stamp==now.Stamp,"Retained planning authority changed.");
                if(forward==0&&right==0) Require(result.Status==PlanetWalkStatus.Held,"Retained rest moved.");
                if (result.Status == PlanetWalkStatus.Moved && result.State != player) accepted ??= draft;
                Console.WriteLine(JsonSerializer.Serialize(new { context=context.GetProperty("name").GetString(),input=input.GetProperty("input").GetString(),status,result,clearance=clearance.Status,triangleAllowance=2_000_000,iterations=64 }));
            }
            cut=await exploration.SealAsync(BarrierKind.CommitResults,token).ConfigureAwait(false);
            if (!commitMovement) { Require(exploration.Finish(cut).Status==BarrierStatus.Unchanged,"Retained empty completion."); exploration.Drain(terrain); return; }
            Require(accepted is not null,"Retained real moved draft required for publication.");
            var movement=terrain.TryPrepareMovement(accepted!,cut,[]) ?? throw new InvalidOperationException("Retained movement authority.");
            Require(exploration.Finish(cut,movement).Status==BarrierStatus.Committed,"Retained actual movement commit.");
            var after=world.Publication.Committed.Read();
            Require(!ReferenceEquals(before.Root,after.Root)&&after.Root is VolumeWorldRoot root && root.Player==accepted!.Result.State && root.Terrain==accepted.Terrain,"Retained committed player/terrain.");
            exploration.Drain(terrain);
        }
        static bool Finite(PlanetVector v)=>double.IsFinite(v.X)&&double.IsFinite(v.Y)&&double.IsFinite(v.Z);
    }
}
