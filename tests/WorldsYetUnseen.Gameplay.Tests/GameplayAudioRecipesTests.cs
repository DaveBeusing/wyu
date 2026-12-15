using System.Runtime.InteropServices;
using WorldsYetUnseen.Gameplay;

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
        Reject(() => GameplayAudioRecipes.Describe((GameplaySound)999));
    }

    internal static void OriginalPcmIsBoundedRepeatableAndDistinct()
    {
        foreach (int rate in new[] { 8000, 44100, 48000, 192000 })
        foreach (GameplaySound sound in Enum.GetValues<GameplaySound>())
        {
            var first = GameplayAudioRecipes.CreatePcm(sound, rate);
            var second = GameplayAudioRecipes.CreatePcm(sound, rate);
            Check(first.Length is > 0 && first.Length <= rate, "Clip length exceeds one second");
            Check(MemoryMarshal.AsBytes(first.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(second.AsSpan())), "PCM bytes changed across preparations");
            Check(first[0] == 0 && first[^1] == 0, "Clip endpoints are not silent");
            Check(first.All(sample => float.IsFinite(sample) && Math.Abs(sample) <= 0.25f), "PCM amplitude is invalid");
            Check(first.Any(sample => sample != 0), "Recipe produced silence");
            first[first.Length / 2] = 100;
            Check(second.All(sample => Math.Abs(sample) <= 0.25f), "Prepared clip aliases another owner");
        }
        var basalt = GameplayAudioRecipes.CreatePcm(GameplaySound.BasaltFootstep, 48000);
        var ochre = GameplayAudioRecipes.CreatePcm(GameplaySound.OchreStoneFootstep, 48000);
        Check(!basalt.AsSpan().SequenceEqual(ochre), "Two materials share one recording");
        Reject(() => GameplayAudioRecipes.CreatePcm(GameplaySound.CaveAir, 7999));
        Reject(() => GameplayAudioRecipes.CreatePcm(GameplaySound.CaveAir, 192001));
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

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("Invalid recipe input accepted");
    }
    private static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
}
