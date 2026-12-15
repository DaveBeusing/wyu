namespace WorldsYetUnseen.Gameplay;

public enum GameplaySound { BasaltFootstep, OchreStoneFootstep, CraftThruster, ExteriorAir, CaveAir }
public enum GameplayAudioBus { Footsteps, Machinery, Environment }
public readonly record struct GameplaySoundRecipe(GameplayAudioBus Bus, bool Loop);

/// <summary>
/// Original WYU pilot sounds, authored as integer procedural PCM. Prepare once before
/// playback; no device, mixer, terrain, file, or simulation ownership lives here.
/// Sample rate is supplied by the approved host profile, never selected by a recipe.
/// </summary>
public static class GameplayAudioRecipes
{
    public const string ContentRecipe = "wyu.original-audio.v1";

    // Material IDs belong to the existing reference world's published material catalogue.
    // Missing/stale publication and unknown materials must not invent a footstep sound.
    public static bool TryFootstep(ushort publishedMaterial, out GameplaySound sound)
    {
        switch ((ReferenceTerrainMaterial)publishedMaterial)
        {
            case ReferenceTerrainMaterial.Basalt: sound = GameplaySound.BasaltFootstep; return true;
            case ReferenceTerrainMaterial.OchreStone: sound = GameplaySound.OchreStoneFootstep; return true;
            default: sound = default; return false;
        }
    }

    public static GameplaySoundRecipe Describe(GameplaySound sound) => sound switch
    {
        GameplaySound.BasaltFootstep or GameplaySound.OchreStoneFootstep => new(GameplayAudioBus.Footsteps, false),
        GameplaySound.CraftThruster => new(GameplayAudioBus.Machinery, true),
        GameplaySound.ExteriorAir or GameplaySound.CaveAir => new(GameplayAudioBus.Environment, true),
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
        _ = Describe(sound);
        if (sampleRate is < 8_000 or > 192_000)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        int count = sound switch
        {
            GameplaySound.BasaltFootstep => sampleRate / 8,
            GameplaySound.OchreStoneFootstep => sampleRate / 6,
            GameplaySound.CraftThruster => sampleRate / 2,
            _ => sampleRate,
        };
        var samples = new float[count];
        uint random = 0x57595531u + (uint)sound;
        int filtered = 0;
        for (int frame = 0; frame < count; frame++)
        {
            random ^= random << 13; random ^= random >> 17; random ^= random << 5;
            int noise = (int)(random & 65535) - 32768;
            filtered = (filtered * 7 + noise) / 8;
            int signal = sound switch
            {
                GameplaySound.BasaltFootstep => (noise + Triangle(frame, sampleRate, 80)) / 2,
                GameplaySound.OchreStoneFootstep => filtered,
                GameplaySound.CraftThruster => (Triangle(frame, sampleRate, 60) * 3 + Triangle(frame, sampleRate, 180)) / 4,
                GameplaySound.ExteriorAir => filtered / 4,
                GameplaySound.CaveAir => (filtered + Triangle(frame, sampleRate, 40)) / 8,
                _ => 0,
            };
            if (sound is GameplaySound.BasaltFootstep or GameplaySound.OchreStoneFootstep)
            {
                int envelope = (int)((long)(count - frame - 1) * 32768 / (count - 1));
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
