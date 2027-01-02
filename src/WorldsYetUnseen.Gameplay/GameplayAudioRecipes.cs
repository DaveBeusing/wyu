namespace WorldsYetUnseen.Gameplay;

public enum GameplaySound { BasaltFootstep, OchreStoneFootstep, CraftThruster, ExteriorAir, CaveAir,
    TerrainDig, TerrainFill, BlockPlace, BlockDismantle, SlateFootstep, RainWash, RainPatter, SnowFootstep, WadeFootstep,
    ThunderCrack, ThunderRoll, ThunderRumble, WindLow, WindHigh, EngineRumble, EngineRoar }
public enum GameplayAudioBus { Footsteps, Machinery, Environment, Actions, Thunder }
public readonly record struct GameplaySoundRecipe(GameplayAudioBus Bus, bool Loop);

/// <summary>
/// Original WYU pilot sounds, authored as integer procedural PCM. Prepare once before
/// playback; no device, mixer, terrain, file, or simulation ownership lives here.
/// Sample rate is supplied by the approved host profile, never selected by a recipe.
/// </summary>
public static class GameplayAudioRecipes
{
    public const string ContentRecipe = "wyu.original-audio.v9";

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
        GameplaySound.CraftThruster or GameplaySound.EngineRumble or GameplaySound.EngineRoar => new(GameplayAudioBus.Machinery, true),
        GameplaySound.ExteriorAir or GameplaySound.CaveAir or GameplaySound.RainWash or GameplaySound.RainPatter or
            GameplaySound.WindLow or GameplaySound.WindHigh => new(GameplayAudioBus.Environment, true),
        GameplaySound.TerrainDig or GameplaySound.TerrainFill or GameplaySound.BlockPlace or GameplaySound.BlockDismantle =>
            new(GameplayAudioBus.Actions, false),
        GameplaySound.ThunderCrack or GameplaySound.ThunderRoll or GameplaySound.ThunderRumble => new(GameplayAudioBus.Thunder, false),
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
        if (recipe.Bus == GameplayAudioBus.Thunder)
            return CreateThunder(sound, sampleRate);
        if (sound is GameplaySound.WindLow or GameplaySound.WindHigh or GameplaySound.EngineRumble or GameplaySound.EngineRoar)
            return CreateBand(sound, sampleRate);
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

    // Each sound is noise below a cutoff that rises and falls in claps, because every part of the long bolt is heard at another time.
    private static float[] CreateThunder(GameplaySound sound, int rate)
    {
        // Claps come this often. Each rises and then fades to a third within the given times.
        var (seconds, cutoff, clapsPerSecond, riseMilliseconds, fadeMilliseconds) = sound switch
        {
            GameplaySound.ThunderCrack => (1, 3000, 9, 1, 45),
            GameplaySound.ThunderRoll => (4, 420, 3, 25, 350),
            _ => (7, 110, 2, 120, 600),
        };
        var signal = new int[seconds * rate];
        uint random = 0x57595531u + (uint)sound;
        // Two filters in a row, in 1/256 of a step. The factor is two pi times the cutoff over the sample rate.
        int first = 0, second = 0, peak = 1;
        long pass = Math.Min(65536, (long)cutoff * 411_775 / rate), clap = 32768L << 16, level = 0;
        for (var frame = 0; frame < signal.Length; frame++)
        {
            random ^= random << 13; random ^= random >> 17; random ^= random << 5;
            int noise = ((int)(random & 65535) - 32768) * 256;
            first += (int)((noise - (long)first) * pass >> 16);
            second += (int)(((long)first - second) * pass >> 16);
            clap -= clap * 1000 / ((long)fadeMilliseconds * rate);
            if ((random >> 8) % (uint)(rate / clapsPerSecond) == 0)
                clap = Math.Max(clap, 12_000 + (random >> 18) << 16);
            level += (clap - level) * 1000 / ((long)riseMilliseconds * rate);
            long rest = signal.Length - frame - 1;
            var value = (int)((long)(second >> 8) * (level >> 16) / 32768 * rest / signal.Length);
            signal[frame] = value;
            peak = Math.Max(peak, Math.Abs(value));
        }
        var samples = new float[signal.Length];
        for (var frame = 0; frame < signal.Length; frame++)
        {
            // Quiet parts gain most, so the later claps stay audible next to the loudest one.
            long loud = (long)signal[frame] * 196_602 / peak;
            samples[frame] = (int)(loud * 38_228 / (32_768 + Math.Abs(loud)) * Math.Min(frame, 32) / 32) / 131072f;
        }
        return samples;
    }

    // Steady noise in a band. Gusts and throttle come from the game, so the loops themselves must not rise and fall.
    private static float[] CreateBand(GameplaySound sound, int rate)
    {
        // Two loops always play together. Those of the wind repeat only after 35 seconds, those of an engine after 6.
        var (seconds, upper, lower) = sound switch
        {
            GameplaySound.WindLow => (5, 260, 50),
            GameplaySound.WindHigh => (7, 900, 450),
            GameplaySound.EngineRumble => (2, 90, 35),
            _ => (3, 1400, 180),
        };
        // The end of the noise runs on under the start of the loop, which hides the seam.
        int count = seconds * rate, seam = rate / 4;
        var signal = new int[count + seam];
        uint random = 0x57595531u + (uint)sound;
        int first = 0, second = 0, slow = 0, peak = 1;
        long up = Math.Min(65536, (long)upper * 411_775 / rate), down = Math.Min(65536, (long)lower * 411_775 / rate);
        for (var frame = -seam; frame < signal.Length; frame++)
        {
            random ^= random << 13; random ^= random >> 17; random ^= random << 5;
            int noise = ((int)(random & 65535) - 32768) * 256;
            first += (int)((noise - (long)first) * up >> 16);
            second += (int)(((long)first - second) * up >> 16);
            slow += (int)(((long)second - slow) * down >> 16);
            // The filters settle before the first sample counts.
            if (frame >= 0)
                peak = Math.Max(peak, Math.Abs(signal[frame] = second - slow));
        }
        for (var frame = 0; frame < seam; frame++)
            signal[frame] = (int)(((long)signal[frame] * frame + (long)signal[count + frame] * (seam - frame)) / seam);
        // A short fade is a click in a sound as low as the rumble, so that loop starts where the signal crosses zero.
        var start = 0;
        if (sound == GameplaySound.EngineRumble)
            for (start = 1; signal[start - 1] >= 0 || signal[start] < 0;)
                start++;
        var samples = new float[count];
        for (var frame = 0; frame < count; frame++)
        {
            int fade = start > 0 ? 32 : Math.Min(32, Math.Min(frame, count - frame - 1));
            samples[frame] = (int)((long)signal[(start + frame) % count] * 32_767 / peak * fade / 32) / 131072f;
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
