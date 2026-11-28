using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using static QZDL4.Localization;

namespace QZDL4;

internal sealed class LauncherDialog : Window
{
    private readonly StackPanel actions;
    public StackPanel Form { get; } = new();

    public LauncherDialog(Window owner, string title, double width = 460, string? accept = "Apply", bool acceptByDefault = true, string? cancel = null)
    {
        Owner = owner;
        Title = title;
        Icon = owner.Icon;
        Width = width;
        MaxHeight = Math.Min(720, SystemParameters.WorkArea.Height - 40);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SetResourceReference(FontSizeProperty, "InterfaceBodySize");
        SetResourceReference(FontFamilyProperty, "InterfaceFont");
        SetResourceReference(TextOptions.TextRenderingModeProperty, "InterfaceTextRendering");
        SetResourceReference(TextOptions.TextFormattingModeProperty, "InterfaceTextFormatting");
        SetResourceReference(UseLayoutRoundingProperty, "TextModePixelSnap");
        SetResourceReference(SnapsToDevicePixelsProperty, "TextModePixelSnap");
        SetResourceReference(BackgroundProperty, "Canvas");
        SetResourceReference(ForegroundProperty, "Ink");
        LauncherThemes.ApplyConfigurationColors(this);
        TrackWindowAppearance(this);

        var root = new DockPanel { Margin = new(19), LastChildFill = true };
        var heading = new TextBlock { Text = title, Style = (Style)FindResource("SectionTitle"), Margin = new(0, 0, 0, 14) };
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom);
        root.Children.Add(actions);
        var close = new Button { Content = T(cancel ?? (accept is null ? "Close" : "Cancel")), IsCancel = true, IsDefault = !acceptByDefault || accept is null, MinWidth = 87 };
        var defaultButton = close;
        actions.Children.Add(close);
        if (accept is not null)
        {
            var okay = AddButton(T(accept), () =>
            {
                if (Validate?.Invoke() ?? true)
                    DialogResult = true;
            });
            okay.IsDefault = acceptByDefault;
            if (acceptByDefault)
                defaultButton = okay;
        }
        if (LauncherThemes.UsesFluentControls)
            defaultButton.SetResourceReference(StyleProperty, "Primary");
        root.Children.Add(new ScrollViewer { Content = Form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    public Func<bool>? Validate { get; set; }

    public static bool ShowMessage(Window owner, string title, string message, string? accept = null)
    {
        var dialog = new LauncherDialog(owner, title, accept: accept, acceptByDefault: false);
        dialog.Form.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        return dialog.ShowDialog() == true;
    }

    public Button AddButton(string caption, Action click)
    {
        var button = new Button { Content = caption, MinWidth = 90, Margin = new(7, 0, 0, 0) };
        button.Click += (_, _) => click();
        actions.Children.Add(button);
        return button;
    }

    public TextBox Field(string label, string value, Panel? panel = null)
    {
        var text = new TextBox { Text = value };
        AddField(label, text, panel);
        return text;
    }

    public ComboBox Choice(string label, string[] items, int selection, Panel? panel = null)
    {
        var choice = new ComboBox { ItemsSource = items, SelectedIndex = selection };
        AddField(label, choice, panel);
        return choice;
    }

    public void AddField(string label, FrameworkElement input, Panel? container = null)
    {
        var row = new StackPanel { Margin = new(0, 0, 0, 9) };
        row.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("FieldLabel") });
        System.Windows.Automation.AutomationProperties.SetName(input, label);
        row.Children.Add(input);
        (container ?? Form).Children.Add(row);
    }

    internal static void TrackWindowAppearance(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            LauncherThemes.ApplyTextModeFontSize(window);
            ApplyThemeTitle(window);
        };
        window.DpiChanged += (_, e) => LauncherThemes.ApplyTextModeFontSize(window, e.NewDpi.DpiScaleY);
        window.Activated += (_, _) => ApplyThemeTitle(window);
        window.Deactivated += (_, _) => ApplyThemeTitle(window);
    }

    internal static void ApplyThemeTitle(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;
        var enabled = LauncherThemes.DarkCaption ? 1 : 0;
        if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
            DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
        var background = ColorRef(LauncherThemes.CaptionBackground(window.IsActive));
        var foreground = ColorRef(LauncherThemes.CaptionForeground(window.IsActive));
        const int defaultBorderColor = unchecked((int)0xFFFFFFFF);
        var border = LauncherThemes.Current.Appearance == LauncherThemes.Look.Windows311 ? ColorRef(Colors.Black) : defaultBorderColor;
        DwmSetWindowAttribute(handle, 34, ref border, sizeof(int));
        DwmSetWindowAttribute(handle, 35, ref background, sizeof(int));
        DwmSetWindowAttribute(handle, 36, ref foreground, sizeof(int));
        var cornerPreference = LauncherThemes.SquareCaption ? 1 : 0;
        DwmSetWindowAttribute(handle, 33, ref cornerPreference, sizeof(int));
    }

    private static int ColorRef(Color color) => color.R | color.G << 8 | color.B << 16;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
