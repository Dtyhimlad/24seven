using System.Windows;
using System.Windows.Media;
using System.Text.RegularExpressions;

namespace TwentyFourSeven.Windows;

internal sealed record ProfileAppearance(string? Theme, string? AccentColor, string? HighlightColor, string? WeekStart, bool? Use24HourClock);

internal static class BrandTheme
{
    // Exact web index.css palette tokens. Both Android and web use these same roles.
    private static readonly Dictionary<string, Dictionary<string, string>> Palettes = new()
    {
        ["corner-store"] = new() { ["Canvas"] = "#141110", ["CanvasAlt"] = "#181412", ["Surface"] = "#1f1a17", ["Surface2"] = "#26201c", ["Surface3"] = "#2f2823", ["Hairline"] = "#372f29", ["HairlineStrong"] = "#4a3f37", ["Ink"] = "#fff0d7", ["Muted"] = "#c9b9a0", ["Faint"] = "#8f8070", ["OnAccent"] = "#28221f", ["Accent"] = "#ff694e", ["Highlight"] = "#ffb547", ["Danger"] = "#ff4d6d", ["DangerInk"] = "#ffb3bf" },
        ["midnight"] = new() { ["Canvas"] = "#0a0d14", ["CanvasAlt"] = "#0d111a", ["Surface"] = "#121723", ["Surface2"] = "#171d2b", ["Surface3"] = "#1e2537", ["Hairline"] = "#232c3e", ["HairlineStrong"] = "#313c54", ["Ink"] = "#e7ecf5", ["Muted"] = "#9aa4b8", ["Faint"] = "#62708a", ["OnAccent"] = "#071018", ["Accent"] = "#6e8bff", ["Highlight"] = "#35e0d4", ["Danger"] = "#ff6b6b", ["DangerInk"] = "#ffb0b0" },
        ["daylight"] = new() { ["Canvas"] = "#f4f6fb", ["CanvasAlt"] = "#eef1f7", ["Surface"] = "#ffffff", ["Surface2"] = "#f4f6fa", ["Surface3"] = "#e8ecf3", ["Hairline"] = "#dde2ec", ["HairlineStrong"] = "#c5cddc", ["Ink"] = "#172033", ["Muted"] = "#48546b", ["Faint"] = "#636f87", ["OnAccent"] = "#ffffff", ["Accent"] = "#4a63e0", ["Highlight"] = "#0b8f86", ["Danger"] = "#d63a3a", ["DangerInk"] = "#b42323" },
        ["graphite"] = new() { ["Canvas"] = "#111112", ["CanvasAlt"] = "#151516", ["Surface"] = "#1b1b1d", ["Surface2"] = "#222225", ["Surface3"] = "#2b2b2f", ["Hairline"] = "#2f2f34", ["HairlineStrong"] = "#404047", ["Ink"] = "#ededee", ["Muted"] = "#a9a9b0", ["Faint"] = "#7a7a83", ["OnAccent"] = "#1a1206", ["Accent"] = "#f0a45a", ["Highlight"] = "#ff8a6b", ["Danger"] = "#ff6b6b", ["DangerInk"] = "#ffb0b0" },
    };
    public static string CurrentName { get; private set; } = "Corner Store";
    public static bool SundayFirst { get; private set; }
    public static bool Use24HourClock { get; private set; } = true;
    private static ProfileAppearance? applied;
    public static void Apply(ProfileAppearance? profile)
    {
        if (profile is not null && profile == applied) return;
        var id = profile?.Theme ?? "corner-store";
        if (!Palettes.TryGetValue(id, out var palette)) { id = "corner-store"; palette = Palettes[id]; }
        var values = new Dictionary<string, string>(palette);
        if (IsHex(profile?.AccentColor))
        {
            values["Accent"] = profile!.AccentColor!;
            values["OnAccent"] = InkOn(Parse(values["Accent"]));
        }
        if (IsHex(profile?.HighlightColor)) values["Highlight"] = profile!.HighlightColor!;
        var resources = Application.Current.Resources;
        foreach (var (key, hex) in values)
            resources[key + "Brush"] = Frozen(Parse(hex));
        resources["AccentSoftBrush"] = Frozen(Mix(Parse(values["Surface"]), Parse(values["Accent"]), .15));
        resources["HighlightSoftBrush"] = Frozen(Mix(Parse(values["Surface"]), Parse(values["Highlight"]), .12));
        var gradient = new LinearGradientBrush(Parse(values["Accent"]), Parse(values["Highlight"]), 25);
        gradient.Freeze();
        resources["BrandGradientBrush"] = gradient;
        resources[SystemColors.WindowBrushKey] = resources["SurfaceBrush"];
        resources[SystemColors.WindowTextBrushKey] = resources["InkBrush"];
        resources[SystemColors.ControlBrushKey] = resources["Surface2Brush"];
        resources[SystemColors.ControlTextBrushKey] = resources["InkBrush"];
        resources[SystemColors.ControlLightBrushKey] = resources["Surface3Brush"];
        resources[SystemColors.ControlDarkBrushKey] = resources["HairlineStrongBrush"];
        resources[SystemColors.GrayTextBrushKey] = resources["MutedBrush"];
        resources[SystemColors.HighlightBrushKey] = resources["AccentBrush"];
        resources[SystemColors.HighlightTextBrushKey] = resources["OnAccentBrush"];
        resources[SystemColors.InactiveSelectionHighlightBrushKey] = resources["AccentSoftBrush"];
        resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = resources["InkBrush"];
        CurrentName = id switch { "midnight" => "Midnight", "daylight" => "Daylight", "graphite" => "Graphite", _ => "Corner Store" };
        SundayFirst = profile?.WeekStart == "sunday";
        Use24HourClock = profile?.Use24HourClock ?? true;
        applied = profile;
    }
    public static Brush BrushFor(string key) => (Brush)Application.Current.Resources[key + "Brush"];
    public static Brush CategoryBrush(string? hex) => IsHex(hex) ? Frozen(Parse(hex!)) : BrushFor("Accent");
    private static bool IsHex(string? value) => value is not null && Regex.IsMatch(value, "^#[0-9a-fA-F]{6}$");
    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;
    private static SolidColorBrush Frozen(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }
    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb((byte)(a.R+(b.R-a.R)*amount), (byte)(a.G+(b.G-a.G)*amount), (byte)(a.B+(b.B-a.B)*amount));
    private static string InkOn(Color c)
    {
        static double Linear(byte v) { double n = v/255d; return n <= .03928 ? n/12.92 : Math.Pow((n+.055)/1.055, 2.4); }
        var l = .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);
        return (l+.05)/.05 >= 1.05/(l+.05) ? "#0b0f18" : "#ffffff";
    }
}
