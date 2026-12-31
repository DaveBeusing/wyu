namespace WorldsYetUnseen.Gameplay;

public enum GameplaySound { BasaltFootstep, OchreStoneFootstep, CraftThruster, ExteriorAir, CaveAir,
    TerrainDig, TerrainFill, BlockPlace, BlockDismantle, SlateFootstep, RainWash, RainPatter, SnowFootstep, WadeFootstep }
public enum GameplayAudioBus { Footsteps, Machinery, Environment, Actions }
public readonly record struct GameplaySoundRecipe(GameplayAudioBus Bus, bool Loop);

/// <summary>
/// Original WYU pilot sounds, authored as integer procedural PCM. Prepare once before
/// playback; no device, mixer, terrain, file, or simulation ownership lives here.
/// Sample rate is supplied by the approved host profile, never selected by a recipe.
/// </summary>
public static class GameplayAudioRecipes
{
    public const string ContentRecipe = "wyu.original-audio.v6";

    // Material IDs belong to the existing reference world's published material catalogue.
    // Missing/stale publication and unknown materials must not invent a footstep sound.
    public static bool TryFootstep(ushort publishedMaterial, out GameplaySound sound)
    {
        switch ((ReferenceTerrainMaterial)publishedMaterial)
        {
            case ReferenceTerrainMaterial.Basalt: sound = GameplaySound.BasaltFootstep; return true;
            case ReferenceTerrainMaterial.OchreStone: sound = GameplaySound.OchreStoneFootstep; return true;
            case ReferenceTerrainMaterial.EmberOre or ReferenceTerrainMaterial.Coal: sound = GameplaySound.SlateFootstep; return true;
            default: sound = default; return false;
        }
    }

    public static GameplaySoundRecipe Describe(GameplaySound sound) => sound switch
    {
        GameplaySound.BasaltFootstep or GameplaySound.OchreStoneFootstep or GameplaySound.SlateFootstep or
            GameplaySound.SnowFootstep or GameplaySound.WadeFootstep => new(GameplayAudioBus.Footsteps, false),
        GameplaySound.CraftThruster => new(GameplayAudioBus.Machinery, true),
        GameplaySound.ExteriorAir or GameplaySound.CaveAir or GameplaySound.RainWash or GameplaySound.RainPatter => new(GameplayAudioBus.Environment, true),
        GameplaySound.TerrainDig or GameplaySound.TerrainFill or GameplaySound.BlockPlace or GameplaySound.BlockDismantle =>
            new(GameplayAudioBus.Actions, false),
        _ => throw new ArgumentOutOfRangeException(nameof(sound)),
    };

    /// <summary>Linear transition from a caller-owned canonical region snapshot.</summary>
    public static (float Exterior, float Cave) CaveGains(float caveAmount)
    {
        if (!float.IsFinite(caveAmount) || caveAmount is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(caveAmount));
        return (1 - caveAmount, caveAmount);
    }

    /// <summary>
    /// Returns newly owned, mono PCM for startup preloading. All intermediate sample
    /// arithmetic is integer; conversion uses a power of two for reproducible bytes.
    /// No third-party recordings or audio assets are used.
    /// </summary>
    public static float[] CreatePcm(GameplaySound sound, int sampleRate)
    {
        var recipe = Describe(sound);
        if (sampleRate is < 8_000 or > 192_000)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        int count = sound switch
        {
            GameplaySound.BasaltFootstep => sampleRate / 8,
            GameplaySound.OchreStoneFootstep or GameplaySound.SnowFootstep => sampleRate / 6,
            GameplaySound.CraftThruster => sampleRate / 2,
            GameplaySound.TerrainDig or GameplaySound.TerrainFill or GameplaySound.BlockDismantle or GameplaySound.WadeFootstep => sampleRate / 4,
            GameplaySound.BlockPlace => sampleRate / 6,
            GameplaySound.SlateFootstep => sampleRate / 10,
            // Both rain loops play together. Their joint pattern repeats only after 29 seconds.
            GameplaySound.RainPatter => sampleRate * 29 / 37,
            _ => sampleRate,
        };
        // Dismantling is two strikes, every other one-shot is a single one.
        int strike = sound == GameplaySound.BlockDismantle ? (count + 1) / 2 : count;
        var samples = new float[count];
        uint random = 0x57595531u + (uint)sound;
        int filtered = 0;
        int drop = 0;
        for (int frame = 0; frame < count; frame++)
        {
            random ^= random << 13; random ^= random >> 17; random ^= random << 5;
            int noise = (int)(random & 65535) - 32768;
            filtered = (filtered * 7 + noise) / 8;
            // About 300 drops a second, each a click that fades within a few milliseconds.
            drop = (random >> 16) % (uint)(sampleRate / 300) == 0 ? 32768 : drop - drop * 600 / sampleRate - 1;
            drop = Math.Max(0, drop);
            int signal = sound switch
            {
                GameplaySound.BasaltFootstep => (noise + Triangle(frame, sampleRate, 80)) / 2,
                GameplaySound.OchreStoneFootstep => filtered,
                GameplaySound.CraftThruster => (Triangle(frame, sampleRate, 60) * 3 + Triangle(frame, sampleRate, 180)) / 4,
                GameplaySound.ExteriorAir => filtered / 4,
                GameplaySound.CaveAir => (filtered + Triangle(frame, sampleRate, 40)) / 8,
                // Digging chops the noise into grains. Filling is a dull thud without them.
                GameplaySound.TerrainDig => (int)((long)noise * Math.Abs(Triangle(frame, sampleRate, 23)) / 32768 + Triangle(frame, sampleRate, 55)) / 2,
                GameplaySound.TerrainFill => (filtered * 3 + Triangle(frame, sampleRate, 70)) / 4,
                GameplaySound.BlockPlace => (Triangle(frame, sampleRate, 220) * 2 + Triangle(frame, sampleRate, 587) + noise) / 4,
                GameplaySound.BlockDismantle => (Triangle(frame, sampleRate, frame < strike ? 440 : 294) * 2 + noise) / 3,
                GameplaySound.SlateFootstep => (noise * 2 + Triangle(frame, sampleRate, 190)) / 3,
                // Snow crunches in grains that are much softer than those of digging, and it has no tone.
                GameplaySound.SnowFootstep => (int)((long)filtered * Math.Abs(Triangle(frame, sampleRate, 41)) / 32768) * 2 / 3,
                // A splash: hissing drops over a dull push of water.
                GameplaySound.WadeFootstep => (filtered * 2 + (int)((long)noise * drop / 65536) + (noise - filtered) / 4) / 4,
                GameplaySound.RainWash => (noise - filtered) / 4,
                GameplaySound.RainPatter => (int)((long)noise * drop / 65536),
                _ => 0,
            };
            if (!recipe.Loop)
            {
                int envelope = (int)((long)(strike - frame % strike - 1) * 32768 / (strike - 1));
                signal = (int)((long)signal * envelope * envelope / (32768L * 32768));
            }
            // Every clip has silent endpoints; short fades also bound looping joins.
            int fade = Math.Min(32, Math.Min(frame, count - frame - 1));
            samples[frame] = (signal * fade / 32) / 131072f;
        }
        return samples;
    }

    private static int Triangle(int frame, int rate, int frequency)
    {
        int phase = (int)((long)frame * frequency * 65536 / rate % 65536);
        return phase switch
        {
            < 16384 => phase * 2,
            < 49152 => 65536 - phase * 2,
            _ => phase * 2 - 131072,
        };
    }
}
