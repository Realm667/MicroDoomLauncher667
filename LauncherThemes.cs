using System.Windows;
using System.Windows.Media;

namespace QZDL4;

internal static class LauncherThemes
{
    internal const string DefaultId = "dark";
    private const string Windows311Id = "windows-3.11";
    private const int VgaCellHeight = 16;

    internal sealed record Option(string Id, string Name, Look Appearance, Palette Colors);
    internal enum Look { Dark, Light, Windows311, Dos, Masters }

    internal sealed record Palette(
        string Canvas, string Sidebar, string Surface, string Input, string Stroke, string Hover, string Selected,
        string Ink, string Muted, string Accent, string AccentHover, string Focus, string AccentInk, string Error,
        string? AccentText = null, string? SelectionInk = null);

    private static readonly Option[] Presets =
    [
        new(DefaultId, "Dark", Look.Dark, new(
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
            "FFFFFF", "C0C0C0", "C0C0C0", "FFFFFF", "000000", "C0C0C0", "000080",
            "000000", "3E3E3E", "C0C0C0", "D4D4D4", "000080", "000000", "800000", "000080", "FFFFFF")),
        new("ms-dos", "MS-DOS 6.22", Look.Dos, new(
            "000000", "000000", "000000", "000000", "555555", "555555", "AAAAAA",
            "AAAAAA", "AAAAAA", "AAAAAA", "FFFFFF", "FFFFFF", "000000", "FFFFFF", "FFFFFF", "000000")),
        new("masters-of-doom", "Masters of Doom", Look.Masters, new(
            "0000AA", "0000AA", "0000AA", "000000", "5555FF", "0000AA", "AA0000",
            "FFFFFF", "AAAAAA", "AAAAAA", "FFFFFF", "FFFF55", "780000", "FF5555", "FFFF55", "FFFFFF"))
    ];

    private static readonly string[] RoundedCorners =
    [
        "CornerMark", "CornerThumb", "CornerSmall", "CornerNav", "CornerControl", "CornerSecondary", "CornerButton",
        "CornerPanel", "CornerCard", "CornerTab", "CornerLaunchPanel"
    ];
    private static readonly string[] TextModeFontSizes =
    [
        "InterfaceBodySize", "InterfaceLabelSize", "InterfaceDetailSize", "WindowHeadingSize",
        "SectionHeadingSize", "LaunchHeadingSize", "EmptyStateHeadingSize", "ScrollArrowFontSize",
        "MetaTextSize", "EntryTitleSize"
    ];

    private static ResourceDictionary? appliedPalette;
    private static ResourceDictionary? mastersConfigurationColors;
    internal static IReadOnlyList<Option> Options => Presets;
    internal static Option Current { get; private set; } = Presets[0];
    internal static bool DarkCaption => Current.Appearance != Look.Light;
    internal static bool SquareCaption => Current.Appearance == Look.Windows311 || TextMode;
    internal static bool UsesFluentControls => !SquareCaption;
    internal static double MinimumWindowWidth => TextMode ? 876 : 0;
    private static bool TextMode => Current.Appearance is Look.Dos or Look.Masters;
    internal static Color CaptionBackground(bool active) => ReadColor(Current.Appearance == Look.Windows311
        ? active ? "000080" : "FFFFFF"
        : Current.Colors.Sidebar);
    internal static Color CaptionForeground(bool active) => ReadColor(Current.Appearance == Look.Windows311
        ? active ? "FFFFFF" : "000000"
        : Current.Colors.Ink);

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
        Brush("LaunchWorkspace", palette.Surface);
        Brush("CardBackground", palette.Surface);
        Brush("Input", palette.Input);
        Brush("InputInk", palette.Ink);
        Brush("LibraryListBackground", palette.Input);
        Brush("LibraryListInk", palette.Ink);
        Brush("ButtonInk", palette.Ink);
        Brush("ButtonBackground", palette.Surface);
        Brush("ButtonBorder", palette.Stroke);
        Brush("PrimaryButtonInk", palette.AccentInk);
        Brush("PrimaryButtonBorder", palette.Accent);
        Brush("Stroke", palette.Stroke);
        Brush("Hover", palette.Hover);
        Brush("Selected", palette.Selected);
        Brush("Ink", palette.Ink);
        Brush("HeadingInk", Current.Appearance switch { Look.Dos => "FFFFFF", Look.Masters => "FFFF55", _ => palette.Ink });
        Brush("Muted", palette.Muted);
        Brush("Accent", palette.Accent);
        Brush("AccentHover", palette.AccentHover);
        Brush("AccentBlue", palette.Focus);
        Brush("AccentInk", palette.AccentInk);
        Brush("AccentText", palette.AccentText ?? palette.Accent);
        Brush("SelectionInk", palette.SelectionInk ?? palette.Ink);
        Brush("NavSelectionInk", palette.SelectionInk ?? palette.AccentText ?? palette.Accent);
        resources["NavigationIndicator"] = resources["NavSelectionInk"];
        Brush("NavigationHover", palette.Hover);
        Brush("NavigationPressed", palette.Hover);
        Brush("NavigationSelected", palette.Selected);
        resources["NavigationSelectedHover"] = resources["NavigationSelected"];
        resources["NavigationSelectedPressed"] = resources["NavigationSelected"];
        Brush("TabMarker", palette.AccentText ?? palette.Accent);
        Brush("CheckedBox", palette.Accent);
        Brush("Checkmark", palette.AccentInk);
        Brush("Error", palette.Error);
        Brush("MenuBackground", Current.Appearance == Look.Windows311 ? palette.Input : palette.Surface);
        Brush("DropdownBackground", Current.Appearance == Look.Windows311 ? palette.Input : palette.Surface);
        Brush("LauncherScrollThumb", palette.Stroke);
        Brush("LauncherScrollThumbHover", palette.Muted);
        Brush("ScrollArrowBackground", palette.Surface);
        Brush("ScrollArrowInk", palette.Ink);

        resources["StandardButtonTemplate"] = application.FindResource(
            UsesFluentControls ? "FluentButtonTemplate" : "RetroStandardButtonTemplate");
        resources["PrimaryButtonTemplate"] = application.FindResource(
            UsesFluentControls ? "FluentButtonTemplate" : "RetroPrimaryButtonTemplate");
        if (UsesFluentControls)
        {
            resources["HeadlineFont"] = new FontFamily(new Uri("pack://application:,,,/MicroDoomLauncher667;component/"),
                "./Assets/Fonts/#Titillium Web");
            ApplyFluentButtonColors(resources, palette, Current.Appearance == Look.Light);
            resources["ButtonFocusStyle"] = application.FindResource("FluentButtonFocus");
        }
        if (SquareCaption)
        {
            foreach (var key in RoundedCorners)
                resources[key] = new CornerRadius(0);
            resources["DropdownAnimation"] = System.Windows.Controls.Primitives.PopupAnimation.None;
            resources["InterfaceBodySize"] = 13d;
            resources["InterfaceLabelSize"] = 12d;
            resources["MenuFontSize"] = 12d;
            resources["IconFont"] = new FontFamily("Segoe MDL2 Assets");
            resources["ButtonMinHeight"] = 33d;
            resources["FooterButtonHeight"] = 33d;
            resources["ButtonPadding"] = new Thickness(11, 5, 11, 5);
            resources["LaunchSecondaryPadding"] = new Thickness(10, 4, 10, 4);
            resources["LaunchPrimaryPadding"] = new Thickness(18, 6, 18, 6);
            resources["LaunchCommandPadding"] = new Thickness(12, 6, 12, 6);
            resources["ListRowPadding"] = new Thickness(9, 7, 9, 7);
            Brush("CheckedBox", palette.Input);
            Brush("Checkmark", palette.Ink);
        }
        if (Current.Appearance == Look.Windows311)
        {
            resources["InterfaceFont"] = new FontFamily("Microsoft Sans Serif");
            resources["HeadlineFont"] = resources["InterfaceFont"];
            resources["FieldLabelWeight"] = FontWeights.SemiBold;
            resources["ButtonWeight"] = FontWeights.SemiBold;
            resources["PrimaryButtonWeight"] = FontWeights.Bold;
            resources["InterfaceTextRendering"] = TextRenderingMode.Aliased;
            resources["InterfaceTextFormatting"] = TextFormattingMode.Display;
            resources["WindowHeadingSize"] = 19d;
            resources["SectionHeadingSize"] = 16d;
            resources["LaunchHeadingSize"] = 16d;
            resources["EmptyStateHeadingSize"] = 16d;
            resources["BevelVisibility"] = Visibility.Visible;
            resources["ModernDropVisibility"] = Visibility.Collapsed;
            resources["ClassicFocusVisibility"] = Visibility.Visible;
            resources["ModernCheckVisibility"] = Visibility.Collapsed;
            resources["CheckmarkSize"] = 13d;
            resources["ButtonPressedOpacity"] = 1d;
            resources["MenuPadding"] = new Thickness(1);
            resources["MenuItemPadding"] = new Thickness(6, 3, 6, 3);
            resources["MenuSeparatorMargin"] = new Thickness(3, 2, 3, 2);
            resources["LauncherScrollBarSize"] = 16d;
            resources["LauncherScrollThumbInset"] = new Thickness(0);
            Brush("BevelShadow", "808080");
            Brush("LaunchWorkspace", palette.Canvas);
            Brush("CardBackground", palette.Canvas);
            Brush("ToolbarBackground", palette.Surface);
            Brush("LaunchSecondaryBackground", palette.Surface);
            Brush("LauncherScrollTrack", "DFDFDF");
            Brush("LauncherScrollThumb", palette.Surface);
            Brush("LauncherScrollThumbHover", palette.Surface);
            Brush("LauncherScrollThumbBorder", palette.Stroke);
        }
        if (TextMode)
        {
            var font = new FontFamily(new Uri("pack://application:,,,/MicroDoomLauncher667;component/"),
                "./Assets/Fonts/#PxPlus IBM VGA 9x16, Lucida Console");
            resources["InterfaceFont"] = font;
            resources["HeadlineFont"] = font;
            resources["CommandFont"] = font;
            resources["InterfaceTextRendering"] = TextRenderingMode.Aliased;
            resources["InterfaceTextFormatting"] = TextFormattingMode.Display;
            resources["InterfaceSemibold"] = FontWeights.Normal;
            resources["InterfaceBold"] = FontWeights.Normal;
            resources["TextModePixelSnap"] = true;
            resources["ModCheckboxWidth"] = 32d;
            resources["ModsColumnWidth"] = new GridLength(1, GridUnitType.Star);
            resources["GameSetupColumnWidth"] = new GridLength(1.04, GridUnitType.Star);
            resources["ThemeIconsVisibility"] = Visibility.Collapsed;
            resources["TerminalGlyphVisibility"] = Visibility.Visible;
            resources["ButtonPressedOpacity"] = 1d;
        }
        if (Current.Appearance == Look.Dos)
        {
            resources["TerminalPromptVisibility"] = Visibility.Visible;
            resources["ArgumentPadding"] = new Thickness(28, 4, 9, 4);
        }
        if (Current.Appearance == Look.Masters)
        {
            resources["BevelVisibility"] = Visibility.Visible;
            resources["ModernDropVisibility"] = Visibility.Collapsed;
            resources["MastersPanelMarkerVisibility"] = Visibility.Visible;
            resources["TerminalCheckedText"] = "[■]";
            resources["LaunchSecondaryPadding"] = new Thickness(4, 4, 4, 4);
            resources["RaisedLightSides"] = new Thickness(0, 1, 1, 0);
            resources["RaisedShadeSides"] = new Thickness(1, 0, 0, 1);
            resources["LauncherScrollBarSize"] = 16d;
            resources["LauncherScrollThumbInset"] = new Thickness(0);
            Brush("BevelLight", "5555FF");
            Brush("BevelShadow", "000000");
            Brush("ButtonInk", "FFFF55");
            Brush("InputInk", "AAAAAA");
            Brush("DropdownBackground", palette.Canvas);
            Brush("LauncherScrollTrack", palette.Input);
            Brush("LauncherScrollThumb", "AAAAAA");
            Brush("LauncherScrollThumbHover", "FFFFFF");
            Brush("LauncherScrollThumbBorder", palette.Input);
            Brush("ScrollArrowBackground", palette.Input);
            Brush("ScrollArrowInk", "FFFFFF");
        }

        var dictionaries = application.Resources.MergedDictionaries;
        var previousIndex = appliedPalette is null ? -1 : dictionaries.IndexOf(appliedPalette);
        if (previousIndex < 0)
            dictionaries.Add(resources);
        else
            dictionaries[previousIndex] = resources;
        appliedPalette = resources;

        void Brush(string key, string hex) => resources[key] = ThemeBrush(hex);
    }

    private static void ApplyFluentButtonColors(ResourceDictionary resources, Palette palette, bool light)
    {
        var accent = ReadColor(palette.Accent);
        var text = ReadColor(palette.Ink);
        var hover = Darken(accent, .84);
        var pressed = Darken(accent, .70);
        var subtleHover = ThemeBrush(light ? "09000000" : "0FFFFFFF");
        var subtlePressed = ThemeBrush(light ? "06000000" : "0AFFFFFF");
        resources["ButtonBackground"] = ThemeBrush(light ? "B3FFFFFF" : "0FFFFFFF");
        resources["LaunchSecondaryBackground"] = resources["ButtonBackground"];
        resources["ButtonHover"] = ThemeBrush(light ? "80F9F9F9" : "15FFFFFF");
        resources["ButtonPressed"] = ThemeBrush(light ? "4DF9F9F9" : "08FFFFFF");
        resources["ButtonDisabled"] = ThemeBrush(light ? "4DF9F9F9" : "0BFFFFFF");
        resources["ButtonDisabledInk"] = ThemeBrush(light ? "5C000000" : "5DFFFFFF");
        var stroke = light ? "0F000000" : "12FFFFFF";
        resources["ButtonFlatBorder"] = ThemeBrush(stroke);
        resources["ButtonBorder"] = ElevationBorder(light ? "29000000" : "18FFFFFF", stroke, light);
        resources["SubtleButtonHover"] = subtleHover;
        resources["SubtleButtonPressed"] = subtlePressed;
        resources["PrimaryButtonInk"] = ThemeBrush(ContrastForeground(accent, text));
        resources["PrimaryButtonHover"] = ThemeBrush(hover);
        resources["PrimaryButtonHoverInk"] = ThemeBrush(ContrastForeground(hover, text));
        resources["PrimaryButtonPressed"] = ThemeBrush(pressed);
        resources["PrimaryButtonPressedInk"] = ThemeBrush(ContrastForeground(pressed, text));
        resources["PrimaryButtonDisabled"] = ThemeBrush(light ? "37000000" : "28FFFFFF");
        resources["PrimaryButtonDisabledInk"] = ThemeBrush(WithAlpha(ContrastForeground(accent, text), 160));
        resources["PrimaryButtonBorder"] = ElevationBorder(light ? "66000000" : "23000000", "14FFFFFF", true);
        resources["ButtonFocusOuter"] = ThemeBrush(ContrastForeground(ReadColor(palette.Canvas), accent));
        resources["ButtonFocusInner"] = ThemeBrush(palette.Canvas);
        resources["NavSelectionInk"] = ThemeBrush(text);
        resources["NavigationIndicator"] = ThemeBrush(accent);
        resources["NavigationHover"] = subtleHover;
        resources["NavigationPressed"] = subtlePressed;
        resources["NavigationSelected"] = ThemeBrush(WithAlpha(accent, 46));
        resources["NavigationSelectedHover"] = ThemeBrush(WithAlpha(accent, 64));
        resources["NavigationSelectedPressed"] = ThemeBrush(WithAlpha(accent, 82));
    }

    private static LinearGradientBrush ElevationBorder(string edge, string stroke, bool bottom)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 3), MappingMode = BrushMappingMode.Absolute
        };
        if (bottom)
            brush.RelativeTransform = new ScaleTransform(1, -1, .5, .5);
        brush.GradientStops.Add(new GradientStop(ReadColor(edge), .33));
        brush.GradientStops.Add(new GradientStop(ReadColor(stroke), 1));
        brush.Freeze();
        return brush;
    }

    private static Color Darken(Color color, double factor) => Color.FromRgb(
        (byte)Math.Round(color.R * factor), (byte)Math.Round(color.G * factor), (byte)Math.Round(color.B * factor));

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static Color ContrastForeground(Color background, Color preferred)
    {
        var backgroundLuminance = Luminance(background);
        var textLuminance = Luminance(preferred);
        var contrast = (Math.Max(backgroundLuminance, textLuminance) + .05) / (Math.Min(backgroundLuminance, textLuminance) + .05);
        if (contrast >= 4.5)
            return preferred;
        return (backgroundLuminance + .05) / .05 >= 1.05 / (backgroundLuminance + .05) ? Colors.Black : Colors.White;
    }

    private static double Luminance(Color color) => .2126 * color.ScR + .7152 * color.ScG + .0722 * color.ScB;

    internal static void ApplyTextModeFontSize(Window window, double? dpiScale = null)
    {
        var resources = window.Resources;
        if (!TextMode)
        {
            foreach (var key in TextModeFontSizes)
                resources.Remove(key);
            return;
        }

        var scale = dpiScale ?? VisualTreeHelper.GetDpi(window).DpiScaleY;
        // The VGA outlines follow a 16-pixel cell. Fractional scaling repeats the source rows unevenly.
        var size = VgaCellHeight * Math.Max(1, Math.Floor(scale)) / scale;
        foreach (var key in TextModeFontSizes)
            resources[key] = size;
    }

    internal static void ApplyConfigurationColors(FrameworkElement surface)
    {
        var dictionaries = surface.Resources.MergedDictionaries;
        if (Current.Appearance == Look.Masters)
        {
            mastersConfigurationColors ??= CreateMastersConfigurationColors();
            if (!dictionaries.Contains(mastersConfigurationColors))
                dictionaries.Add(mastersConfigurationColors);
        }
        else if (mastersConfigurationColors is not null)
        {
            dictionaries.Remove(mastersConfigurationColors);
        }
    }

    private static ResourceDictionary CreateMastersConfigurationColors()
    {
        var gray = ThemeBrush("AAAAAA");
        var blue = ThemeBrush("000080");
        var black = ThemeBrush("000000");
        var red = ThemeBrush("780000");
        return new()
        {
            ["Canvas"] = gray,
            ["Surface"] = gray,
            ["CardBackground"] = gray,
            ["ToolbarBackground"] = gray,
            ["HeadingInk"] = blue,
            ["Ink"] = blue,
            ["LibraryListInk"] = black,
            ["LibraryListBackground"] = gray,
            ["InputInk"] = gray,
            ["Muted"] = ThemeBrush("242424"),
            ["ButtonInk"] = red,
            ["ButtonBackground"] = gray,
            ["ButtonBorder"] = black,
            ["Error"] = red,
            ["Stroke"] = black,
            ["Hover"] = ThemeBrush("D5D5D5"),
            ["AccentBlue"] = blue,
            ["AccentText"] = blue,
            ["MenuBackground"] = gray,
            ["DropdownBackground"] = gray,
            ["BevelLight"] = ThemeBrush("FFFFFF")
        };
    }

    private static SolidColorBrush ThemeBrush(string hex) => ThemeBrush(ReadColor(hex));

    private static SolidColorBrush ThemeBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color ReadColor(string hex) => (Color)ColorConverter.ConvertFromString("#" + hex);
}
