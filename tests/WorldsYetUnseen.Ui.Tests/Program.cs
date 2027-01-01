using System.Reflection;
using WorldsYetUnseen.Client.Ui.Tests;

if (args.Contains("--console-publication-only", StringComparer.Ordinal) && args is not ["--console-publication-only"])
    throw new ArgumentException("--console-publication-only does not accept additional arguments.", nameof(args));
ConsolePublicationTests.Run();
if (args is ["--console-publication-only"])
    return;

MenuInputTests.Run();
var assembly = Assembly.Load("WorldsYetUnseen.Client");
var overlay = assembly.GetType("WorldsYetUnseen.Client.AlphaOverlay", throwOnError: true)!;
var sizeType = overlay.GetNestedType("Size", BindingFlags.NonPublic)!;
var measure = overlay.GetMethod("MeasurePanelHeight", BindingFlags.NonPublic | BindingFlags.Static)!;
var layout = overlay.GetMethod("LayoutPanel", BindingFlags.NonPublic | BindingFlags.Static)!;
var scaleType = assembly.GetType("WorldsYetUnseen.Client.DisplayScale", throwOnError: true)!;
var pixels = scaleType.GetMethod("Pixels", BindingFlags.NonPublic | BindingFlags.Instance, [typeof(int)])!;
var fontMethod = overlay.GetMethod("CreateFont", BindingFlags.NonPublic | BindingFlags.Static)!;
var delete = overlay.GetMethod("DeleteObject", BindingFlags.NonPublic | BindingFlags.Static)!;
var pointType = overlay.GetNestedType("Point", BindingFlags.NonPublic)!;
var areaType = overlay.GetNestedType("Area", BindingFlags.NonPublic)!;
var drawPanel = overlay.GetMethod("DrawPanel", BindingFlags.NonPublic | BindingFlags.Static)!;
var denied = drawPanel.Invoke(null, [(nint)0, "Optional diagnostics\nFrame and memory statistics",
    Activator.CreateInstance(areaType, Activator.CreateInstance(pointType, 0, 0), Activator.CreateInstance(sizeType, 540, 12)), 10, 16, true, 540, true,
    Activator.CreateInstance(scaleType, 96u)])!;
if ((int)sizeType.GetProperty("Height")!.GetValue(denied)! != -1)
    throw new InvalidOperationException("Optional telemetry must hide rather than draw a partial panel.");
Console.WriteLine("PASS: optional telemetry refuses an incomplete 12-pixel viewport before native painting.");

// Real menu wording, with a failed-open notice and full checkpoint identity.
// This checks presentation only; it makes no persistence/outcome-authority claim.
var catalogue = "WYU · Free Test World\n> Continue WWWWWWWWWWWWWWWWWWWWWWWW (32/32)\n0123456789abcdef 0123456789abcdef\n" +
    "Saved 2026-12-27 12:34\nSeed 18446744073709551615\nProfile Far Horizon\nCheckpoint generation 18446744073709551615\n" +
    "Checkpoint ID 0123456789abcdef 0123456789abcdef\n" +
    "This world has damaged checkpoint data. Its files were kept.\nStatus is from the last check; F5 checks again.\n\n" +
    "This world could not be opened while busy or recovering. Try again.\nChoose a new world for a separate slot.\n\n" +
    "Up / Down to choose · Enter to open\nF2 names this world · F5 refreshes · Esc exits";
var terminal = "WYU paused\n> Resume\nSave\nSettings\nControls\nLeave\nSave and Leave\n" +
    "The terrain session is closed. Return to the menu and reopen this world. " +
    "Saving is unavailable. You can leave without saving.";
var longReason = "Save failed. The checkpoint could not be confirmed at " + new string('W', 160) +
    ". The previous checkpoint was kept. Return to the menu and check storage access.\nEsc returns to the menu.";
var settings = "Settings\nWindow 1600x900\nMouse 300%\nInvert Off\nMaster 100%\nEffects 100%\n> Environment 100%\nMute Off\nBrightness 100% (set by start option)\nAutosave On\nSky and hills Off\nImage quality Standard\nKeys Standard\n" +
    "Apply\nCancel\nReset\nSave failed; previous window size could not be restored";
var controls = "Controls\nWASD move · Mouse look\nE remove terrain · Q add terrain\n1/2 fill material\nI inventory · B build\n" +
    "F6 flight\nF5 save · F10 save and leave\nF2 test actions · F1 diagnostics · F3 console\nEsc back";
var skyEffects = "Sky and hills (preview)\nNight sky Stars (shown with other effects)\n> Clouds Layers\nGround fog On\nDistant hills On\nTree and rock shadows On\nRain On\nSea On (Summit Sea, at once)\nBack\n" +
    "Chosen: stars, cloud layers, ground fog, distant hills, tree and rock shadows, rain. Clouds, aurora and fog are not drawn: " + new string('W', 40) + "\n" +
    "Select Apply in Settings. Changes show when you next open a Far Horizon or Summit Sea world\nUp/Down select; Left/Right edit; Esc back";
var image = "Image quality (preview)\nQuality Custom\nShade in corners On\nLight on plants Off\nShadows on plants Off\n> Cloud shadows On (needs Clouds Layers)\nCave lamp and rock On\nSea waves On\n" +
    "Ground textures On (next world)\nSteady fine detail On (next world)\nSoft detail change On (next world)\nBack\nA start option sets these effects, so changes do not show now\n" +
    "Effects cost graphics time that is not measured yet. Select Apply in Settings. Rows with \"next world\" change when you next open a world\nUp/Down select; Left/Right edit; Esc back";
var keys = "Keys\nPage 3/8: Building\nPlace: E\nDismantle: X\n> Cable: C (also Second function, dive (hold))\nTurn: R\nSnap: Tab\nNew grid: N\nCube: 1\nLong block: 2\n" +
    "Generator: 3\nBattery: 4\nSmelter: 5\nJunction: 6\nWorkbench: 7\nHeater: 8\nBed: 9\nStandard keys for this page\nBack\nLeft/Right page; Up/Down select; Enter change; Esc back";
var workbench = "Workbench\nChest: 7 finished · 1 to do · next 100 %\nNot connected to a generator or battery\n\n> Chest · 10 s\n" +
    "    4 metal · you carry 1000, 4 missing\n    5 stone · you carry 1000, 5 missing\n  Scanner module · 20 s\n    6 metal · you carry 1000, 6 missing\n    4 coal · you carry 1000, 4 missing\n\nScanner reaches 10 m · E remove the module\n\nUp/Down select · Enter make one\n" +
    "T take finished · X cancel, material returns\nU/Esc close\n\nThe workbench holds up to 8 pieces. Take the finished ones first.";
var samples = new[] { catalogue, terminal, settings, keys, workbench, skyEffects, image, controls, longReason, "Terrain edit held. Wait for coverage, then try again." };
var cases = 0;
var oldOverflow = 0;
foreach (var scale in new[] { 100, 125, 150, 200 })
foreach (var (logicalWidth, logicalHeight) in new[] { (960, 540), (1280, 720), (1600, 900) })
{
    // Presets are units of the display scale: the client draws in physical pixels and
    // enlarges its window, fonts and margins itself.
    var display = Activator.CreateInstance(scaleType, (uint)(96 * scale / 100))!;
    int Scale(int value) => (int)pixels.Invoke(display, [value])!;
    var width = Scale(logicalWidth);
    var height = Scale(logicalHeight);
    var top = Scale(18);
    var font = (nint)fontMethod.Invoke(null, [-Scale(18), 0, 0, 0, 400, (uint)0, (uint)0, (uint)0,
        (uint)1, (uint)0, (uint)0, (uint)4, (uint)0, "Segoe UI"])!;
    if (font == 0) throw new InvalidOperationException("Cannot create the native UI font.");
    try
    {
        foreach (var text in samples)
        {
            var available = Activator.CreateInstance(sizeType, width, height)!;
            var fitted = layout.Invoke(null, [text, available, top, font, Scale(340), display])!;
            var measured = (int)measure.Invoke(null, [text, fitted, top, font, display])!;
            var fittedWidth = (int)sizeType.GetProperty("Width")!.GetValue(fitted)!;
            if (measured <= 0 || measured > height || fittedWidth > width)
                throw new InvalidOperationException($"Text does not fit: {logicalWidth}x{logicalHeight} {scale}% needs {measured}/{height} pixels.");
            var narrow = Activator.CreateInstance(sizeType, Scale(340), height)!;
            if ((int)measure.Invoke(null, [text, narrow, top, font, display])! > height) oldOverflow++;
            var dc = (nint)overlay.GetMethod("GetDC", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [(nint)0])!;
            var select = overlay.GetMethod("SelectObject", BindingFlags.NonPublic | BindingFlags.Static)!;
            var previous = (nint)select.Invoke(null, [dc, font])!;
            try
            {
                var rect = overlay.GetMethod("PanelTextBounds", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [fittedWidth, top, top, display])!;
                var wrapped = (string)overlay.GetMethod("BreakLongWords", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [dc, text, fittedWidth - Scale(16) - Scale(12)])!;
                if (wrapped.Replace("\n", "", StringComparison.Ordinal) != text.Replace("\n", "", StringComparison.Ordinal)) throw new InvalidOperationException("Wrapping discarded reason text.");
                object?[] drawArguments = [dc, wrapped, wrapped.Length, rect, (uint)0xC10];
                overlay.GetMethod("DrawText", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, drawArguments);
                var right = (int)rect.GetType().GetField("Right", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(drawArguments[3])!;
                if (right > fittedWidth - Scale(12)) throw new InvalidOperationException("An unbroken reason extends past the panel.");
            }
            finally
            {
                select.Invoke(null, [dc, previous]);
                overlay.GetMethod("ReleaseDC", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [(nint)0, dc]);
            }
            cases++;
        }
        Console.WriteLine($"PASS: {logicalWidth}x{logicalHeight} at {scale}% equivalent native geometry ({width}x{height}).");
    }
    finally { delete.Invoke(null, [font]); }
}
Console.WriteLine($"PASSED: {cases} native text layout cases. Synthetic DPI geometry; actual OS-DPI interaction is a separate check.");

if (oldOverflow == 0) throw new InvalidOperationException("The fixtures did not exercise the original clipping regression.");
Console.WriteLine($"PASS: {oldOverflow} original narrow layouts overflow; responsive layouts fit.");

if (args.Contains("--preview", StringComparer.Ordinal))
{
    using var owner = new Form { Text = "WYU UI validation · Space next · Esc close", ClientSize = new(960, 540),
        BackColor = System.Drawing.Color.FromArgb(30, 40, 50), KeyPreview = true };
    owner.Show();
    Application.DoEvents();
    using var panels = (IDisposable)Activator.CreateInstance(overlay, BindingFlags.Instance | BindingFlags.NonPublic,
        null, [true], null)!;
    var menu = overlay.GetProperty("Menu", BindingFlags.Instance | BindingFlags.NonPublic)!;
    overlay.GetProperty("Performance", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(panels,
        "Optional diagnostics\nFrame and memory statistics");
    var index = 0;
    menu.SetValue(panels, samples[index]);
    owner.KeyDown += (_, e) =>
    {
        if (e.KeyCode == Keys.Escape) owner.Close();
        if (e.KeyCode == Keys.Space) menu.SetValue(panels, samples[index = (index + 1) % samples.Length]);
    };
    Application.Run(owner);
}
