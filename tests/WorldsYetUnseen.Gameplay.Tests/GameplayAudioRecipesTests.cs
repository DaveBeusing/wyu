using System.Runtime.InteropServices;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class GameplayAudioRecipesTests
{
    internal static void PublishedMaterialMappingAndOwnership()
    {
        Check(GameplayAudioRecipes.TryFootstep((ushort)ReferenceTerrainMaterial.Basalt, out var basalt) &&
            basalt == GameplaySound.BasaltFootstep, "Published basalt mapping");
        Check(GameplayAudioRecipes.TryFootstep((ushort)ReferenceTerrainMaterial.OchreStone, out var ochre) &&
            ochre == GameplaySound.OchreStoneFootstep, "Published ochre mapping");
        Check(!GameplayAudioRecipes.TryFootstep(0, out _) && !GameplayAudioRecipes.TryFootstep(ushort.MaxValue, out _),
            "Unknown material invented a recipe");
        Check(GameplayAudioRecipes.Describe(basalt) == new GameplaySoundRecipe(GameplayAudioBus.Footsteps, false), "Footsteps must finish");
        Check(GameplayAudioRecipes.Describe(GameplaySound.CraftThruster) == new GameplaySoundRecipe(GameplayAudioBus.Machinery, true), "Craft owns machinery loop");
        foreach (var (rock, step) in new[] { (CavePlanet.ShallowRock, GameplaySound.BasaltFootstep), (CavePlanet.DeepRock, GameplaySound.BasaltFootstep),
            (CavePlanet.MiddleRock, GameplaySound.SlateFootstep), (CavePlanet.Ore, GameplaySound.SlateFootstep),
            (CavePlanet.Coal, GameplaySound.SlateFootstep) })
            Check(CavePlanet.TryFootstep(rock, out var heard) && heard == step, "Cave rock mapping");
        Check(!CavePlanet.TryFootstep(0, out _) && !CavePlanet.TryFootstep((ushort)ReferenceTerrainMaterial.Basalt, out _), "Unknown cave rock invented a step");
        Check(GameplayAudioRecipes.Describe(GameplaySound.SlateFootstep) == new GameplaySoundRecipe(GameplayAudioBus.Footsteps, false), "Slate step must finish");
        Check(GameplayAudioRecipes.Describe(GameplaySound.SnowFootstep) == new GameplaySoundRecipe(GameplayAudioBus.Footsteps, false), "Snow step must finish");
        foreach (var action in new[] { GameplaySound.TerrainDig, GameplaySound.TerrainFill, GameplaySound.BlockPlace, GameplaySound.BlockDismantle })
            Check(GameplayAudioRecipes.Describe(action) == new GameplaySoundRecipe(GameplayAudioBus.Actions, false), "Actions must finish");
        Reject(() => GameplayAudioRecipes.Describe((GameplaySound)999));
    }

    internal static void OriginalPcmIsBoundedRepeatableAndDistinct()
    {
        foreach (int rate in new[] { 8000, 44100, 48000, 192000 })
        foreach (GameplaySound sound in Enum.GetValues<GameplaySound>())
        {
            var first = GameplayAudioRecipes.CreatePcm(sound, rate);
            var second = GameplayAudioRecipes.CreatePcm(sound, rate);
            Check(first.Length is > 0 && first.Length <= (sound >= GameplaySound.ThunderCrack ? 7 : 1) * rate, "Clip is too long");
            Check(MemoryMarshal.AsBytes(first.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(second.AsSpan())), "PCM bytes changed across preparations");
            // The rumble has no fade. It starts and ends next to a zero crossing.
            var silent = sound == GameplaySound.EngineRumble ? .03f : 0;
            Check(Math.Abs(first[0]) <= silent && Math.Abs(first[^1]) <= silent, "Clip endpoints are not silent");
            Check(first.All(sample => float.IsFinite(sample) && Math.Abs(sample) <= 0.25f), "PCM amplitude is invalid");
            Check(first.Any(sample => sample != 0), "Recipe produced silence");
            first[first.Length / 2] = 100;
            Check(second.All(sample => Math.Abs(sample) <= 0.25f), "Prepared clip aliases another owner");
        }
        var basalt = GameplayAudioRecipes.CreatePcm(GameplaySound.BasaltFootstep, 48000);
        var ochre = GameplayAudioRecipes.CreatePcm(GameplaySound.OchreStoneFootstep, 48000);
        Check(!basalt.AsSpan().SequenceEqual(ochre), "Two materials share one recording");
        var prints = Enum.GetValues<GameplaySound>().Select(sound => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            MemoryMarshal.AsBytes(GameplayAudioRecipes.CreatePcm(sound, 48000).AsSpan())))).ToArray();
        Check(prints.Distinct().Count() == prints.Length, "Two sounds share one recording");
        Check(Loudness(GameplaySound.SnowFootstep) < .5 * Loudness(GameplaySound.BasaltFootstep), "Snow does not muffle a step");
        Reject(() => GameplayAudioRecipes.CreatePcm(GameplaySound.CaveAir, 7999));
        Reject(() => GameplayAudioRecipes.CreatePcm(GameplaySound.CaveAir, 192001));
        // The mixer of the engine holds 1,920,000 samples for all sounds together.
        Check(Enum.GetValues<GameplaySound>().Sum(static sound => (long)GameplayAudioRecipes.CreatePcm(sound, 48_000).Length) <= 1_920_000, "The sounds do not fit into the mixer");

        static double Loudness(GameplaySound sound) =>
            Math.Sqrt(GameplayAudioRecipes.CreatePcm(sound, 48000).Average(static sample => (double)sample * sample));
    }

    internal static void CaveEnvelopeIsContinuousAndDoesNotChooseARegion()
    {
        Check(GameplayAudioRecipes.CaveGains(0) == (1f, 0f), "Exterior endpoint");
        Check(GameplayAudioRecipes.CaveGains(1) == (0f, 1f), "Cave endpoint");
        for (int step = 0; step <= 100; step++)
        {
            var (exterior, cave) = GameplayAudioRecipes.CaveGains(step / 100f);
            Check(exterior >= 0 && cave >= 0 && exterior + cave == 1, "Transition changed total gain");
        }
        Reject(() => GameplayAudioRecipes.CaveGains(float.NaN));
        Reject(() => GameplayAudioRecipes.CaveGains(-0.1f));
        Reject(() => GameplayAudioRecipes.CaveGains(1.1f));
    }

    internal static void CaveEnclosureFollowsTheGroundAboveIt()
    {
        var flat = new CavePlanet(Guid.NewGuid(), CavePlanet.Seed);
        var random = new Random(113);
        double highest = 0, lowest = 0, largestStep = 0;
        foreach (ulong seed in new ulong[] { 8, 42, 113 })
        {
            var ridges = new CavePlanet(Guid.NewGuid(), seed, connected: true);
            for (var index = 0; index < 4_000; index++)
            {
                var up = Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5));
                var ground = Scale(up, CavePlanet.Radius);
                for (var pass = 0; pass < 4; pass++)
                    ground = Add(ground, Scale(up, ridges.Depth(ground)));
                var elevation = Length(ground) - CavePlanet.Radius;
                highest = Math.Max(highest, elevation);
                lowest = Math.Min(lowest, elevation);
                Check(ridges.Enclosure(ground) == 0, "Open ground sounds like a cave");
                Check(ridges.Enclosure(Add(ground, Scale(up, -4))) == 1, "A cave under relief sounds like open air");
                var side = Unit(new(up.Y, -up.X, 0));
                var inside = Add(ground, Scale(up, -1.5));
                for (var step = 0; step < 10; step++)
                {
                    var next = Add(inside, Scale(side, .07));
                    largestStep = Math.Max(largestStep, Math.Abs(ridges.Enclosure(next) - ridges.Enclosure(inside)));
                    inside = next;
                }

                // Without relief the former rule, depth below the sphere, stays exact.
                var depth = random.NextDouble() * 6 - 2;
                var below = Scale(up, CavePlanet.Radius - depth);
                Check(flat.Enclosure(below) == (float)Math.Clamp((CavePlanet.Radius - Length(below) - .5) / 2, 0, 1), "The flat cave world changed");
            }
        }
        Console.WriteLine(FormattableString.Invariant($"  relief {lowest:F2} to {highest:F2} m, largest change in one step {largestStep:F3}"));
        Check(highest > 1 && lowest < -1, "The samples contain no relief");
        Check(largestStep < .1, "The cave sound jumps while walking");
    }

    internal static void EngineFollowsThrustAndAir()
    {
        foreach (var radius in new[] { 4096d, 8192d })
        {
            var scale = radius / 4096;
            Check(CraftExhaust.AirPressure(-5, scale, 160 * scale) == 1 && CraftExhaust.AirPressure(0, scale, 160 * scale) == 1, "Air is thin at the sea");
            Check(CraftExhaust.AirPressure(160 * scale, scale, 160 * scale) == 0 && CraftExhaust.AirPressure(1e6, scale, 160 * scale) == 0, "The orbit has air");
            var last = 1f;
            for (var meters = 0; meters <= 160; meters++)
            {
                var pressure = CraftExhaust.AirPressure(meters * scale, scale, 160 * scale);
                Check(pressure <= last && last - pressure < .05f, $"Pressure jumps at {meters} m");
                last = pressure;
            }
            foreach (var real in new[] { 500f, 800, 2000, 11_500 })
                Check(Math.Abs(ReferenceCloudLayers.RealAltitude(ReferenceCloudLayers.GameAltitude(real, (float)radius), (float)radius) - real) < .002f * real, "Heights do not come back");
        }
        // The lowest clouds of the high mountains lie above their summits, so the air there is still dense. It ends at their orbit.
        var alpine = new ReferencePlanet(Guid.NewGuid(), 42, ReferenceWorld.AlpineSummitSea);
        var summit = CraftExhaust.AirPressure(ReferencePlanet.SummitSeaHighestGround, alpine.AirScale, alpine.OrbitMeters);
        Check(summit is > .9f and < 1, $"A pressure of {summit} on the highest summit");
        Check(CraftExhaust.AirPressure(alpine.OrbitMeters, alpine.AirScale, alpine.OrbitMeters) == 0, "The high orbit has air");
        for (var meters = 10; meters <= alpine.OrbitMeters; meters += 10)
            Check(CraftExhaust.AirPressure(meters - 10, alpine.AirScale, alpine.OrbitMeters) - CraftExhaust.AirPressure(meters, alpine.AirScale, alpine.OrbitMeters) is >= 0 and < .05f,
                $"Pressure jumps at {meters} m over the high mountains");
        Check(CraftExhaust.Sound(0, 1) == default, "An engine without thrust sounds");
        var (hover, full, space) = (CraftExhaust.Sound(.33f, 1), CraftExhaust.Sound(1, 1), CraftExhaust.Sound(1, 0));
        Check(full.Roar > 2 * hover.Roar && full.Rumble > hover.Rumble && hover.Roar > .1f && full.Roar <= 1, $"Hover {hover}, full {full}");
        Check(space.Roar == 0 && space.Rumble == full.Rumble, "The roar needs air and the hull does not");
        // The rumble is alone in space, so the loop must not click: no sharper bend at its seam than elsewhere.
        var loop = GameplayAudioRecipes.CreatePcm(GameplaySound.EngineRumble, 48_000);
        float seam = 0, inside = 0;
        for (var at = 0; at < loop.Length; at++)
        {
            var bend = Math.Abs(loop[at] - 2 * loop[(at + 1) % loop.Length] + loop[(at + 2) % loop.Length]);
            if (at < 40 || at >= loop.Length - 40)
                seam = Math.Max(seam, bend);
            else
                inside = Math.Max(inside, bend);
        }
        Console.WriteLine($"  rumble bends {seam:F6} at the seam, {inside:F6} elsewhere");
        Check(seam <= 2 * inside, "The rumble clicks when it repeats");
        Reject(() => CraftExhaust.Sound(1.1f, 1));
        Reject(() => CraftExhaust.Sound(1, float.NaN));
        Reject(() => CraftExhaust.AirPressure(double.NaN, 1, 160));
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("Invalid recipe input accepted");
    }
    private static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
}
