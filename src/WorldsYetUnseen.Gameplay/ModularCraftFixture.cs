using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum ModularCraftComponentKind { Structure, Power, Propulsion }
public readonly record struct ModularCraftComponent(ulong Id, int X, int Y, int Z,
    ModularCraftComponentKind Kind, double MassKilograms);

/// <summary>Explicit engineering fixture on the existing 25 cm grid, not a production prefab class.
/// Local +X is forward, +Y right and +Z up. Its six connected cells have fixed dry mass.</summary>
public static class ModularCraftFixture
{
    public const long MaximumEnergyMilliJoules = 1_000_000;
    public const double CellMeters = ConstructionGridBounds.CellMeters;
    private static readonly ModularCraftComponent[] components =
    [
        new(1, 0, 0, 0, ModularCraftComponentKind.Structure, 10),
        new(2, 1, 0, 0, ModularCraftComponentKind.Structure, 10),
        new(3, 0, 1, 0, ModularCraftComponentKind.Structure, 10),
        new(4, 1, 1, 0, ModularCraftComponentKind.Structure, 10),
        new(5, 0, 0, 1, ModularCraftComponentKind.Power, 20),
        new(6, 1, 0, 1, ModularCraftComponentKind.Propulsion, 20),
    ];

    public static ReadOnlySpan<ModularCraftComponent> Components => components;
    public static AggregateDefinition Definition { get; } = Build();

    public static ModularCraftState Create(PlanetVector anchor, PlanetFlightOrientation orientation)
    {
        if (!AggregateDynamics.TryCreateState(Definition, anchor, orientation, default, default, out var body))
            throw new ArgumentException("Craft requires an admitted canonical anchor and unit orientation.", nameof(anchor));
        return new(body, MaximumEnergyMilliJoules);
    }

    private static AggregateDefinition Build()
    {
        AggregateElement[] elements = new AggregateElement[components.Length];
        for (int i = 0; i < components.Length; i++)
        {
            var part = components[i];
            elements[i] = new(part.Id, part.MassKilograms,
                new((part.X + 0.5) * CellMeters, (part.Y + 0.5) * CellMeters, (part.Z + 0.5) * CellMeters),
                new(CellMeters, CellMeters, CellMeters), PlanetFlightOrientation.Identity);
        }
        AggregateConnection[] links = [new(1, 2), new(1, 3), new(2, 4), new(3, 4), new(1, 5), new(2, 6), new(5, 6)];
        if (!AggregateConstruction.TryBuild(elements, links, out var bodies, out _) || bodies.Length != 1)
            throw new InvalidOperationException("The prescribed craft must be one valid connected aggregate.");
        return bodies[0];
    }
}
