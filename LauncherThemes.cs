using System.Windows;
using System.Windows.Media;

namespace QZDL4;

internal static class LauncherThemes
{
    internal const string DefaultId = "micro";
    private const string Windows311Id = "windows-3.11";

    internal sealed record Option(string Id, string Name, Look Appearance, Palette Colors);
    internal enum Look { Dark, Light, Windows311, Dos }

    internal sealed record Palette(
        string Canvas, string Sidebar, string Surface, string Input, string Stroke, string Hover, string Selected,
        string Ink, string Muted, string Accent, string AccentHover, string Focus, string AccentInk, string Error,
        string? AccentText = null, string? SelectionInk = null);

    private static readonly Option[] Presets =
    [
        new(DefaultId, "Micro Doom 667", Look.Dark, new(
            "1B1D1F", "111214", "222426", "191B1D", "383B3D", "303335", "243541",
            "F4F2EF", "B1ACA6", "4CAA9F", "44998F", "3F81AC", "071013", "FF9B91")),
        new("dark", "Dark", Look.Dark, new(
            "111114", "0E0E11", "1B1B1F", "141418", "46464C", "2A2A30", "19383A",
            "FFFFFF", "B9B9BE", "28A1A0", "229391", "28A1A0", "0B1415", "F78B78")),
        new("light", "Light", Look.Light, new(
            "F7F7F8", "FFFFFF", "FFFFFF", "F7F7F8", "C8CCD0", "E8E8EC", "D9ECF6",
            "1A1A1A", "555960", "3A90BC", "358AB4", "2D7398", "091923", "A63F2C", "226589")),
        new("doomworld", "Doomworld", Look.Dark, new(
            "082939", "061F2B", "0D3446", "0A2B3A", "466273", "164154", "1A4D65",
            "FFFFFF", "ABC4D0", "189BD8", "168CC5", "45B6EB", "051823", "FF9C89", "61C2EF")),
        new("realm667", "Realm667", Look.Dark, new(
            "343A40", "24292E", "3D444C", "2E343A", "69747D", "49535D", "314D52",
            "FFFFFF", "CFD4D8", "4CAA9F", "44998F", "3F81AC", "071013", "F5AD75", "77CCBF")),
        new("uzdoom", "UZDoom", Look.Dark, new(
            "212121", "171717", "2A2A2A", "202020", "565656", "353535", "22434A",
            "FFFFFF", "C5C5C5", "20E1F8", "1FC6DC", "65F0FF", "06171A", "FF9C89")),
        new("zdoom", "ZDoom", Look.Dark, new(
            "242629", "1C1E20", "2D3034", "242629", "5D6268", "393C40", "542D33",
            "FFFFFF", "C9CBCD", "9D0005", "AF1117", "C4262B", "FFFFFF", "FF9985", "FF9399")),
        new(Windows311Id, "Windows 3.11", Look.Windows311, new(
            "C0C0C0", "D8D8D8", "C0C0C0", "FFFFFF", "000000", "D4D4D4", "000080",
            "000000", "3E3E3E", "C0C0C0", "D4D4D4", "000080", "000000", "800000", "000080", "FFFFFF")),
        new("ms-dos", "MS-DOS 6.22", Look.Dos, new(
            "000000", "000000", "000000", "000000", "555555", "252525", "AAAAAA",
            "AAAAAA", "AAAAAA", "AAAAAA", "FFFFFF", "FFFFFF", "000000", "FFFFFF", "FFFFFF", "000000"))
    ];

    private static readonly string[] RoundedCorners =
    [
        "CornerMark", "CornerThumb", "CornerSmall", "CornerNav", "CornerControl", "CornerSecondary", "CornerButton",
        "CornerPanel", "CornerCard", "CornerTab", "CornerLaunchPanel"
    ];

    private static ResourceDictionary? appliedPalette;
    internal static IReadOnlyList<Option> Options => Presets;
    internal static Option Current { get; private set; } = Presets[0];
    internal static bool DarkCaption => Current.Appearance != Look.Light;
    internal static bool SquareCaption => Current.Appearance is Look.Dos or Look.Windows311;
    internal static Color CaptionBackground => ReadColor(Current.Appearance switch
    {
        Look.Windows311 => "000080",
        _ => Current.Colors.Sidebar
    });
    internal static Color CaptionForeground => ReadColor(Current.Appearance == Look.Windows311
        ? "FFFFFF" : Current.Colors.Ink);

    internal static void Apply(string? id)
    {
        if (string.Equals(id, "windows-95", StringComparison.OrdinalIgnoreCase))
            id = Windows311Id;
        Current = Array.Find(Presets, theme => string.Equals(theme.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Presets[0];
        if (Application.Current is not { } application)
            return;

        var palette = Current.Colors;
        var resources = new ResourceDictionary();
        Brush("Canvas", palette.Canvas);
        Brush("SideRail", palette.Sidebar);
        Brush("Surface", palette.Surface);
        Brush("Input", palette.Input);
        Brush("Stroke", palette.Stroke);
        Brush("Hover", palette.Hover);
        Brush("Selected", palette.Selected);
        Brush("Ink", palette.Ink);
        Brush("HeadingInk", Current.Appearance == Look.Dos ? "FFFFFF" : palette.Ink);
        Brush("Muted", palette.Muted);
        Brush("Accent", palette.Accent);
        Brush("AccentHover", palette.AccentHover);
        Brush("AccentBlue", palette.Focus);
        Brush("AccentInk", palette.AccentInk);
        Brush("AccentText", palette.AccentText ?? palette.Accent);
        Brush("SelectionInk", palette.SelectionInk ?? palette.Ink);
        Brush("NavSelectionInk", palette.SelectionInk ?? palette.AccentText ?? palette.Accent);
        Brush("TabMarker", palette.AccentText ?? palette.Accent);
        Brush("CheckedBox", palette.Accent);
        Brush("Checkmark", palette.AccentInk);
        Brush("Error", palette.Error);
        Brush("MenuBackground", Current.Appearance == Look.Windows311 ? palette.Input : palette.Surface);
        Brush("DropdownBackground", Current.Appearance == Look.Windows311 ? palette.Input : palette.Surface);

        if (SquareCaption)
        {
            foreach (var key in RoundedCorners)
                resources[key] = new CornerRadius(0);
            resources["CheckGlyph"] = Current.Appearance switch { Look.Windows311 => "×", Look.Dos => "X", _ => "✓" };
            resources["DropdownAnimation"] = System.Windows.Controls.Primitives.PopupAnimation.None;
            Brush("CheckedBox", palette.Input);
            Brush("Checkmark", palette.Ink);
        }
        if (Current.Appearance == Look.Windows311)
        {
            resources["InterfaceFont"] = new FontFamily("Microsoft Sans Serif");
            resources["WindowHeadingSize"] = 19d;
            resources["SectionHeadingSize"] = 16d;
            resources["LaunchHeadingSize"] = 16d;
            resources["BevelVisibility"] = Visibility.Visible;
            resources["ModernDropVisibility"] = Visibility.Collapsed;
            resources["ClassicFocusVisibility"] = Visibility.Visible;
            resources["CheckmarkSize"] = 13d;
            Brush("BevelShadow", "808080");
            resources["CornerSecondary"] = new CornerRadius(2);
            resources["CornerButton"] = new CornerRadius(2);
        }
        if (Current.Appearance == Look.Dos)
        {
            var font = new FontFamily(new Uri("pack://application:,,,/MicroDoomLauncher667;component/"),
                "./Assets/Fonts/#PxPlus IBM VGA 9x16, Lucida Console");
            resources["InterfaceFont"] = font;
            resources["CommandFont"] = font;
            resources["InterfaceTextRendering"] = TextRenderingMode.Aliased;
            resources["InterfaceSemibold"] = FontWeights.Normal;
            resources["InterfaceBold"] = FontWeights.Normal;
            resources["WindowHeadingSize"] = 16d;
            resources["SectionHeadingSize"] = 16d;
            resources["LaunchHeadingSize"] = 16d;
            resources["ThemeIconsVisibility"] = Visibility.Collapsed;
            resources["CommandPromptVisibility"] = Visibility.Visible;
            resources["TerminalButtonVisibility"] = Visibility.Visible;
            resources["ArgumentPadding"] = new Thickness(27, 4, 9, 4);
        }

        var dictionaries = application.Resources.MergedDictionaries;
        var previousIndex = appliedPalette is null ? -1 : dictionaries.IndexOf(appliedPalette);
        if (previousIndex < 0)
            dictionaries.Add(resources);
        else
            dictionaries[previousIndex] = resources;
        appliedPalette = resources;

        void Brush(string key, string hex) => resources[key] = new SolidColorBrush(ReadColor(hex));
    }

    private static Color ReadColor(string hex) => (Color)ColorConverter.ConvertFromString("#" + hex);
}
