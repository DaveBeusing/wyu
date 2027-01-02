using System.Globalization;
using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>Writes a display state as plain text for the present sidebar. Test scripts and players know these words.</summary>
public static class HudText
{
    /// <summary>Parts are separated by an empty line. Null means that there is nothing to show.</summary>
    public static string? Sidebar(in HudState state)
    {
        if (state.Hold is { IsExclusive: true } hold)
            return Hold(hold);
        var text = Join(Life(state.Vitals), Center(state));
        foreach (var place in state.Places.Span)
            text = Join(text, Place(place));
        return text;
    }

    /// <summary>Health and body warmth, each only while it is not normal.</summary>
    public static string? Life(in HudVitals vitals)
    {
        var health = vitals.Health.Level == HudLevel.Normal ? null : FormattableString.Invariant($"Health {vitals.Health.Value}");
        if (vitals.Warmth.Level == HudLevel.Normal)
            return health;
        var name = (vitals.Warmth.Value < 0, vitals.Warmth.Level == HudLevel.Danger) switch
        {
            (true, false) => "Cold",
            (true, true) => "HYPOTHERMIA",
            (false, false) => "Heat",
            _ => "HEAT STROKE",
        };
        var place = vitals.Celsius is { } celsius ? FormattableString.Invariant($" · {(vitals.InWater ? "water" : "air")} {celsius} °C") : "";
        var warmth = FormattableString.Invariant($"{name} {Math.Abs(vitals.Warmth.Value)}{place}");
        return health is null ? warmth : $"{health}\n{warmth}";
    }

    public static string Place(in HudPlace place) => place switch
    {
        { Meters: null } => $"{place.Name} out of range",
        { Kind: HudPlaceKind.Mark } => FormattableString.Invariant($"Mark {place.Name}\n{place.Meters:0.0} m · {place.Direction ?? "At mark."}"),
        _ => FormattableString.Invariant($"{place.Name} {place.Meters:0} m\n{place.Direction ?? "You are here."}"),
    };

    /// <summary>A device or a bed with its values and keys.</summary>
    public static string Target(HudTarget target)
    {
        var text = new StringBuilder(target.Name);
        if (target.Details is { } details)
            text.Append('\n').Append(details);
        return target.Actions.Count == 0 ? text.ToString() : Actions(text.Append("\n\n"), target.Actions, " · ").ToString();
    }

    /// <summary>The building strip with its keys and the newest notice.</summary>
    private static string Build(HudBuild build, string? notice)
    {
        var text = new StringBuilder();
        if (build.Question is { } question)
            return Actions(text.Append(question.Title).Append('\n').Append(question.Details).Append('\n'), question.Actions, " · ").ToString();
        text.Append("Build · ").Append(build.Name).Append(" · ");
        for (var index = 0; index < build.Cost.Count; index++)
        {
            var cost = build.Cost[index];
            text.Append(CultureInfo.InvariantCulture, $"{(index == 0 ? "" : " + ")}{cost.Needed} {cost.Item}");
            if (cost.Missing > 0)
                text.Append(CultureInfo.InvariantCulture, $" ({cost.Missing} missing)");
        }
        text.Append(build.Snap ? " · Snap on\n" : " · Snap off\n").Append(build.Reason);
        if (build.Cable is { } cable)
            text.Append('\n').Append(cable);
        text.Append("\n\n");
        for (var index = 0; index < build.Blocks.Count; index++)
            text.Append(index == 0 ? "" : index == 3 ? "\n" : " · ").Append(build.Blocks[index].Key).Append(' ').Append(build.Blocks[index].Name);
        for (var index = 0; index < build.Actions.Count; index++)
            text.Append(index is 0 or 3 ? "\n" : " · ").Append(build.Actions[index].Key).Append(' ').Append(build.Actions[index].Label);
        return notice is null ? text.ToString() : text.Append("\n\n").Append(notice).ToString();
    }

    private static string? Center(in HudState state)
    {
        if (state.Build is { } build)
            return Build(build, state.Latest?.Text);
        if (state.Target is { Kind: HudTargetKind.Device or HudTargetKind.Bed } thing)
            return Join(Target(thing), state.Latest?.Text);
        return state.Latest?.Text ?? (state.Hold is { } hold ? Hold(hold) : Water(state) ?? Ground(state));
    }

    private static string Hold(HudHold hold) => hold.Details is { } details ? $"{hold.Title}\n{details}" : hold.Title;

    private static string? Water(in HudState state)
    {
        var air = state.Vitals.Air;
        var swimming = state.Guide is { Kind: HudGuideKind.Swimming } guide ? guide.Actions : default;
        return air.Level switch
        {
            HudLevel.Danger => "No air left. This costs health until you reach the surface.",
            HudLevel.Warning when swimming.Count > 0 => FormattableString.Invariant($"Air for {air.Value} s. Swim up: {swimming[swimming.Count - 1].Key}"),
            HudLevel.Normal => swimming.Count == 0 ? null : Actions(new(), swimming, " · ").ToString(),
            _ => FormattableString.Invariant($"Air {air.Value} s"),
        };
    }

    private static string? Ground(in HudState state)
    {
        if (state.Guide is { Kind: HudGuideKind.CaveMouth } mouth)
            return $"{state.World} | {Carried(state.Carried)}\n{mouth.Text}";
        if (state.Target is not { } target)
            return null;
        if (state.Guide is not { Kind: HudGuideKind.CaveExit } exit)
            return target.Kind != HudTargetKind.Deposit ? null : Actions(new($"Target: {target.Name}\n{Carried(state.Carried)}\n"), target.Actions, " | ").ToString();
        var text = new StringBuilder($"{state.World} | {Carried(state.Carried)}\n{(target.Kind == HudTargetKind.OutOfReach ? "" : "Target: ")}{target.Name}\n");
        Actions(text, target.Actions, " | ").Append('\n');
        return Actions(text, exit.Actions, " | ").Append('\n').Append(exit.Text).ToString();
    }

    private static string Carried(HudCarried carried) => carried.Coal is { } coal
        ? FormattableString.Invariant($"Ore {carried.Ore} | Coal {coal} | Stone {carried.Stone}")
        : FormattableString.Invariant($"Ore {carried.Ore} | Stone {carried.Stone}");

    /// <summary>The size of the hole belongs to mining, so it stays beside it.</summary>
    private static StringBuilder Actions(StringBuilder text, HudList<HudAction> actions, string separator)
    {
        for (var index = 0; index < actions.Count; index++)
            text.Append(index == 0 ? "" : actions[index].Kind == HudActionKind.HoleSize ? " · " : separator)
                .Append(actions[index].Key).Append(' ').Append(actions[index].Label);
        return text;
    }

    private static string? Join(string? first, string? second) =>
        first is null ? second : second is null ? first : $"{first}\n\n{second}";
}
