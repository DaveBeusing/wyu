using System.Text;
using Groundwork.Core;

namespace WorldsYetUnseen.Client;

// A display name kept beside the world manifest. It is presentation only: manifests, checkpoints and
// world identity never depend on it, so a missing or damaged name leaves the world unnamed but usable.
internal static partial class WorldName
{
    internal static string? Read(string root, Guid id)
    {
        try
        {
            using var directory = new WorldCatalogueDirectory(root);
            using var file = directory.OpenName(id);
            Span<byte> bytes = stackalloc byte[MaximumBytes + 1];
            var count = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            return count > MaximumBytes ? null : Decode(bytes[..count]);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            return null;
        }
    }

    // An empty name removes the file. The previous name stays in place unless the new one was written completely.
    internal static bool TryWrite(string root, Guid id, string name)
    {
        name = name.Trim();
        if (name.Length != 0 && !IsValid(name))
            return false;
        try
        {
            using var directory = new WorldCatalogueDirectory(root);
            using var manifest = directory.OpenManifest(id);
            var path = Path.Combine(directory.Root, $"{id:N}.name");
            if (name.Length == 0)
            {
                File.Delete(path);
                return true;
            }
            var candidate = path + ".pending";
            // Delete removes a leftover entry itself, so CreateNew never writes through a link.
            File.Delete(candidate);
            using (var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(Utf8.GetBytes(name));
                file.Flush(flushToDisk: true);
            }
            File.Move(candidate, path, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            return false;
        }
    }
}

internal enum WorldNameAction { None, Cancel, Accept }

internal sealed class WorldNameEditor(string? name, string title = "Name this world",
    string empty = "Leave it empty to remove the name")
{
    internal string Text { get; private set; } = name ?? "";

    internal string Menu => $"{title}\n\n> {Text}_\n\nUp to {WorldName.MaximumLength} letters, digits, spaces and . , -\n" +
        $"{empty}\n\nEnter to save · Backspace to edit\nEsc to go back";

    internal WorldNameAction Handle(InputSnapshot input)
    {
        if (!WorldCatalogueSelection.AcceptsInput(input))
            return WorldNameAction.None;
        var leftShift = WorldConsole.HeldAtStart(input, InputControl.LeftShift);
        var rightShift = WorldConsole.HeldAtStart(input, InputControl.RightShift);
        foreach (var entry in input.Events)
        {
            if (entry.Device != InputDevice.Keyboard)
                continue;
            var pressed = entry.Kind == InputEventKind.Pressed;
            switch (entry.Control)
            {
                case InputControl.LeftShift:
                    leftShift = pressed;
                    continue;
                case InputControl.RightShift:
                    rightShift = pressed;
                    continue;
            }
            if (!pressed)
                continue;
            if (entry.Control == InputControl.Escape)
                return WorldNameAction.Cancel;
            if (entry.Control is InputControl.Enter or InputControl.NumpadEnter)
                return WorldNameAction.Accept;
            if (entry.Control == InputControl.Backspace)
                Text = Text.Length == 0 ? Text : Text[..^1];
            else if (Text.Length < WorldName.MaximumLength && WorldConsole.Character(entry.Control) is { } character)
                Text += leftShift || rightShift ? char.ToUpperInvariant(character) : character;
        }
        return WorldNameAction.None;
    }
}
