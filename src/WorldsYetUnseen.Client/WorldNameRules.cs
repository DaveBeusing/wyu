using System.Text;

namespace WorldsYetUnseen.Client;

/// <summary>Which names worlds and waypoints can have.</summary>
internal static partial class WorldName
{
    internal const int MaximumLength = 24;
    internal const int MaximumBytes = MaximumLength * 3;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // Rejects the menu separators and control characters, so a file cannot add lines to the selector.
    internal static bool Accepts(char character) =>
        char.IsLetterOrDigit(character) || character is ' ' or '.' or ',' or '-';

    internal static string? Decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var name = Utf8.GetString(bytes);
            return IsValid(name) ? name : null;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    internal static bool IsValid(string name) => name.Length is > 0 and <= MaximumLength &&
        name[0] != ' ' && name[^1] != ' ' && name.All(Accepts);
}
