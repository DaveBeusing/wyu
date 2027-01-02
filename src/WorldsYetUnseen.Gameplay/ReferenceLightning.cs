using Groundwork.Voxels;
using static WorldsYetUnseen.Gameplay.ConstructionMath;

namespace WorldsYetUnseen.Gameplay;

/// <summary>One bolt from a thundercloud to the ground. Picture and thunder both belong to it.</summary>
/// <param name="Tick">Weather clock at the first stroke.</param>
/// <param name="Seed">Chooses the way of the bolt and its strokes.</param>
public readonly record struct LightningStrike(ulong Tick, uint Seed, PlanetVector Start, PlanetVector End);

/// <summary>Lightning from the weather that already forms the clouds. It adds no state: the same world and clock always
/// give the same strikes. They change nothing in the world.</summary>
public sealed class ReferenceLightning(ReferencePlanet planet)
{
    public const string RecipeId = "wyu.lightning.v1";

    /// <summary>At most one bolt starts near a player in each period, and never closer than <see cref="MinimumGapTicks"/> to the
    /// one before. With up to three strokes within half a second, each second then holds at most three flashes, which is
    /// the limit for sensitive players (WCAG 2.3.1).</summary>
    public const ulong PeriodTicks = 120;
    public const ulong MinimumGapTicks = PeriodTicks - Jitter;
    private const ulong Jitter = 30;

    // Strikes belong to cubes that stand still in the world. A player hears the eight nearest, so everything within half a cube.
    private const double CubeMeters = 768;
    // Random points in a cube count only close to the sphere. A storm is often smaller than a cube, so a few of them look for it.
    private const double ShellMeters = 128;
    private const int Points = 16, Looks = 2;
    // The bolt takes the best of a few places around its point. A tree counts like a hill of its own height.
    private const int Places = 4;
    private const double SearchMeters = 40, TreeMeters = 15;

    // Weather keeps only the regions of its last call. A shared one would lose those of the player.
    // Its cache also allows only one search at a time.
    private readonly Lock _search = new();
    private readonly ReferenceWeather _weather = new(planet);
    private readonly ReferenceBiomes _biomes = new(planet);
    private readonly ReferenceGroves _groves = new(planet.Descriptor.Seed, planet.Descriptor.RadiusMeters);

    /// <summary>Tick at which the bolt of a period would start.</summary>
    public ulong StartTick(ulong period) => checked(period * PeriodTicks) + Mix(Key(period) ^ 0x74696d65UL) % (Jitter + 1);

    /// <summary>The bolt of a period near a listener, if the thunderstorm there has one. The exact ground below the weather of
    /// Summit Sea costs up to two milliseconds, so a game searches outside its frame. Any thread may call this.</summary>
    public LightningStrike? Find(ulong period, PlanetVector listener)
    {
        lock (_search)
            return Search(period, listener);
    }

    private LightningStrike? Search(ulong period, PlanetVector listener)
    {
        // In each period one of eight kinds of cubes has its turn. The eight nearest hold each kind exactly once.
        var turn = Key(period);
        var random = turn;
        Span<long> cube = [Nearest(listener.X, turn & 1), Nearest(listener.Y, turn >> 1 & 1), Nearest(listener.Z, turn >> 2 & 1)];
        foreach (var index in cube)
            random = Mix(random ^ (ulong)index);

        var radius = planet.Descriptor.RadiusMeters;
        var tick = StartTick(period);
        for (int point = 0, look = 0; point < Points && look < Looks; point++)
        {
            var place = new PlanetVector(Within(cube[0]), Within(cube[1]), Within(cube[2]));
            var distance = Length(place);
            if (Math.Abs(distance - radius) > ShellMeters)
                continue;
            look++;
            // The weather of a mountain is that of its slopes, as for the rain there.
            place = Scale(place, radius / distance);
            place = Scale(place, 1 + Math.Max(0, planet.DistantHeight(place)) / radius);
            var cloudiness = (float)ReferenceCloudWeather.EvaluateCloudiness(_weather, place, tick, 0);
            // Spares the climate and the clouds in the usual weather.
            if (cloudiness <= ReferenceRain.MinimumCloudiness)
                continue;
            var biome = _weather.EvaluateCloudBiome(place);
            if (ReferenceCloudWeather.TryEvaluate(planet.Descriptor.Seed, (float)radius, tick, 0, cloudiness, biome, out var clouds) &&
                Next() < Chance(clouds.Cumulonimbus.Weight) &&
                ReferenceCloudLayers.TryEvaluate(planet.Descriptor.Seed, (float)radius, tick, 0, cloudiness, biome, out var layers))
                return Strike(place, layers.Low);
        }
        return null;

        LightningStrike? Strike(PlanetVector point, in CloudLayerWeather cloud)
        {
            var (end, best) = (default(PlanetVector), double.NegativeInfinity);
            for (var place = 0; place < Places; place++)
            {
                var near = Move(point, new(Aside(SearchMeters), Aside(SearchMeters), Aside(SearchMeters)));
                near = Scale(near, radius / Length(near));
                // The sea is level, and nothing grows on it.
                var height = Math.Max(0, planet.DistantHeight(near));
                var score = height;
                if (height > 0 || !planet.HasSea)
                {
                    var trees = ReferencePlants.TreeShare(_biomes.Climate(near).Weights);
                    score += TreeMeters * trees * _groves.Density(near, trees);
                }
                if (score > best)
                    (end, best) = (Scale(near, 1 + height / radius), score);
            }
            // A summit in the clouds has no sky for a bolt.
            if (Length(end) - radius > cloud.BaseAltitudeMeters)
                return null;
            // The bolt begins a little way up in the cloud and leans.
            var top = radius + cloud.BaseAltitudeMeters + .2 * cloud.ThicknessMeters;
            var lean = .3 * cloud.BaseAltitudeMeters;
            var above = Move(end, new(Aside(lean), Aside(lean), Aside(lean)));
            return new LightningStrike(tick, (uint)(random >> 32), Scale(above, top / Length(above)), end);
        }

        double Within(long index) => (index + Next()) * CubeMeters;
        double Aside(double reach) => (2 * Next() - 1) * reach;
        double Next()
        {
            random = Mix(random);
            return (random >> 11) * (1.0 / (1UL << 53));
        }
    }

    /// <summary>Part of the possible bolts that a cloud makes. It needs a real thundercloud, not only a dense sky.</summary>
    /// <param name="storm">Share of the thundercloud among the formations.</param>
    public static float Chance(float storm)
    {
        var t = Math.Clamp((storm - .35f) / .4f, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // The one of the two nearest cubes along an axis that is even or odd, as asked.
    private static long Nearest(double value, ulong odd)
    {
        var first = (long)Math.Floor(value / CubeMeters - .5);
        return (first & 1) == (long)odd ? first : first + 1;
    }

    private static PlanetVector Move(PlanetVector a, PlanetVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private ulong Key(ulong period) => Mix(Mix(planet.Descriptor.Seed ^ 0x6c696768746eUL) ^ period);
    private static ulong Mix(ulong value) => ReferenceGroves.Mix(value);
}
