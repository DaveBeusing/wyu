using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // The supply runs in simulation steps, but one world change a second is enough to show and save it.
    private const int PowerCommitSteps = 60;
    private int _powerSteps;
    private bool _powerShort;
    private uint _cableFrom;
    private long _nextPowerHint;
    private HudTarget? _usableTarget;

    /// <summary>Runs the steps since the last call. They stand still in menus, lists and a closed world.</summary>
    private async Task AdvancePowerAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        if (_powerSteps < PowerCommitSteps || ReadInventory() is not { } current)
            return;
        var next = slot?.ReadOnly == true ? current.Power : PowerGrid.Advance(current.Power, _powerSteps);
        if (!ReferenceEquals(next, current.Power))
        {
            // A refused commit keeps the steps for the next frame.
            if (!await CommitStateAsync(terrain, current, current with { Power = next }, token).ConfigureAwait(false))
                return;
        }
        _powerSteps = 0;
        // A device without a cable is not short of power. Its own display says that it is not connected.
        var isShort = !next.Cables.IsEmpty && PowerGrid.Read(next).Networks.Any(network => network.IsShort &&
            next.Cables.Any(cable => cable.First == network.Id));
        if (isShort && !_powerShort)
            Notice("Power shortage. Refuel a generator or build another one.", HudTopic.Power, HudSeverity.Warning);
        _powerShort = isShort;
    }

    private async Task<bool> CommitStateAsync(VolumeStreamingCoordinator terrain, CaveInventory current, CaveInventory next, CancellationToken token)
    {
        terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        if (!CommitInventoryRoot(cut, current, next, token))
            return false;
        KeepBuildPreview(current, next);
        _nextPowerHint = 0;
        return true;
    }

    /// <summary>The shown preview does not depend on the charge or on health, so it stays valid for the next state.</summary>
    private void KeepBuildPreview(CaveInventory current, CaveInventory next)
    {
        if (_buildPreview is { Command: { } command } preview && ReferenceEquals(command.Base, current) &&
            ReferenceEquals(current.Items, next.Items))
            _buildPreview = preview with { Command = command with { Base = next } };
    }

    /// <summary>U puts coal or ore into the device in view. Shift+U takes finished metal, or else the coal or ore.
    /// At a workbench U opens its recipes and Shift+U takes finished pieces. A heater or a lamp is switched on and off.</summary>
    private async Task<bool> HandlePowerAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player, InputSnapshot input,
        CancellationToken token)
    {
        if (!Keys.Pressed(input, GameKey.UseDevice))
            return false;
        if (await HandleBedAsync(terrain, player, token).ConfigureAwait(false) ||
            await HandleOutpostAsync(terrain, player, token).ConfigureAwait(false))
            return true;
        if (ReadInventory() is not { } current || AimPowerDevice(terrain, player, current) is not { } device)
        {
            Notice("Aim at a device or a bed within 4 m to use it.", HudTopic.Device, HudSeverity.Warning);
            return true;
        }
        if (slot?.ReadOnly == true)
        {
            Notice("This world is read-only.", HudTopic.Device, HudSeverity.Warning);
            return true;
        }
        var take = Keys.Held(input, GameKey.Second);
        if (device.Kind == PowerDeviceKind.Workbench && !take)
        {
            OpenWorkbench(device.Id);
            return true;
        }
        var (change, planned) = DeviceWork.Use(current.Power, current.Items, device, take);
        var (done, message) = await CommitDeviceAsync(terrain, current, change, planned, token).ConfigureAwait(false);
        Notice(message, HudTopic.Device, done ? HudSeverity.Hint : HudSeverity.Warning);
        return true;
    }

    private PowerDevice? AimPowerDevice(VolumeStreamingCoordinator terrain, PlanetWalkState player, CaveInventory current)
    {
        if (current.Power.Devices.IsEmpty)
            return null;
        using var lease = terrain.TryRead();
        return lease is not null && lease.Info == _published && !terrain.Statistics.MovementHeld &&
            current.Power.TryGetDevice(CurrentDismantleTarget(terrain, lease, current.Construction, player), out var device) ? device : null;
    }

    /// <summary>The device or bed in view with its values and keys. It is read five times a second.</summary>
    private HudTarget? FindUsableTarget(VolumeStreamingCoordinator terrain, PlanetWalkState player)
    {
        var now = Environment.TickCount64;
        if (now < _nextPowerHint)
            return _usableTarget;
        _nextPowerHint = now + 200;
        if (ReadInventory() is not { } current || AimPowerDevice(terrain, player, current) is not { } device)
            return _usableTarget = FindBedTarget(terrain, player) ?? FindOutpostTarget(terrain, player);
        var room = device.Kind == PowerDeviceKind.Heater ? DescribeRoom(device.Id) : null;
        var key = (current.Power, device.Id, Keys, room);
        return _usableTarget = _deviceMemo.TryGet(key, out var known) ? known : _deviceMemo.Set(key, DeviceTarget.Read(current.Power, device, Keys, room));
    }

    private HudMemo<(PowerState, uint, KeyBindings, string?), HudTarget> _deviceMemo;

    internal static string DescribePowerDevice(PowerState power, PowerDevice device, KeyBindings keys, string? room = null) =>
        HudText.Target(DeviceTarget.Read(power, device, keys, room));

    /// <summary>The first C marks a device, the second one lays or removes the cable between both.</summary>
    private BuildCommand? PickCable(CaveInventory current, VolumePublicationInfo terrain, BuildHit? hit, string? hold, ulong input)
    {
        if (!current.Power.TryGetDevice(_cableFrom, out _))
            _cableFrom = 0;
        if (hit is not { BlockId: > 0 } aimed || !current.Power.TryGetDevice(aimed.BlockId, out _))
            Notice(hold ?? "Aim at a generator, battery, smelter, workbench, heater, lamp or junction within 4 m.", HudTopic.Build, HudSeverity.Warning);
        else if (_cableFrom == aimed.BlockId)
        {
            _cableFrom = 0;
            Notice("Cable canceled.", HudTopic.Build);
        }
        else if (_cableFrom == 0)
            _cableFrom = aimed.BlockId;
        else
            return new(_buildSession, input, current, terrain, null, 0, false, _cableFrom, aimed.BlockId);
        return null;
    }

    private static BaseChange? PlanCable(VolumeStreamingLease lease, CaveInventory current, BuildCommand command,
        OutpostScene? outposts, out string? hold)
    {
        hold = null;
        var (from, to) = (command.CableFrom, command.CableTo);
        var laid = BaseOperations.Connect(current.Construction, current.Power, current.Items, from, to);
        if (laid.Status == ConstructionStatus.AlreadyConnected)
            return BaseOperations.Disconnect(current.Construction, current.Power, current.Items, from, to, command.AllowOverload);
        if (laid.Status != ConstructionStatus.Applied)
            return laid;
        if (!BaseOperations.TryGetCenter(current.Construction, from, out var start) || !BaseOperations.TryGetCenter(current.Construction, to, out var end))
            return null;
        if (!new ConstructionCollision(current.Construction, outposts?.Boxes()).IsFree(start, end, from, to))
        {
            hold = "Another block is in the way of the cable. Use a junction to lead it around.";
            return null;
        }
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[1];
        hold = lease.Raycast(start, end, hits).Status switch
        {
            VolumeQueryStatus.Clear => null,
            VolumeQueryStatus.CoverageUnavailable => "Waiting for terrain coverage along the cable.",
            VolumeQueryStatus.BudgetExceeded => "Terrain query held. Move closer and try again.",
            _ => "Terrain is in the way of the cable. Use a junction to lead it around.",
        };
        return hold is null ? laid : null;
    }

    private static string DeviceName(CaveInventory current, uint id) =>
        current.Power.TryGetDevice(id, out var device) ? DeviceWork.Name(device.Kind) : "device";
}
