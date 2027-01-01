using System.Text.Json;
using System.Text.Json.Serialization;
using Groundwork.Rendering;

namespace WorldsYetUnseen.Client;

/// <summary>Writes submitted frames for the native orbit capture and its offline verifier.</summary>
internal static class NativeOrbitFrameJson
{
    internal static JsonSerializerOptions CreateOptions() => new() { IncludeFields = true, Converters = { new RainGround(), new Water() } };

    /// <summary>The protected capture has no scene color output and admits no water. An explicit converter also keeps
    /// the serializer from inspecting the span-based lake and ice constructors when a frame has no water.</summary>
    private sealed class Water : JsonConverter<RenderWater>
    {
        public override RenderWater Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("The native orbit capture does not read water.");

        public override void Write(Utf8JsonWriter writer, RenderWater value, JsonSerializerOptions options) =>
            throw new NotSupportedException("The native orbit capture does not admit water.");
    }

    /// <summary>
    /// The serializer rejects every frame because the constructor of the rain map takes a span. The orbital capture has no
    /// scene color output and so never draws rain. A frame with rain still fails, since its map would be missing from the hash.
    /// </summary>
    private sealed class RainGround : JsonConverter<RenderRainGround>
    {
        public override RenderRainGround Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("The native orbit capture does not read rain.");

        public override void Write(Utf8JsonWriter writer, RenderRainGround value, JsonSerializerOptions options) =>
            throw new NotSupportedException("The native orbit capture does not admit rain.");
    }
}
