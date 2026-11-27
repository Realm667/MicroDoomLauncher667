using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static QZDL4.Localization;

namespace QZDL4;

internal static class MultiplayerDialog
{
    public static SessionSettings? Edit(Window owner, SessionSettings session, string? portDirectory)
    {
        var dialog = new LauncherDialog(owner, T("Multiplayer"), 520);
        var mode = dialog.Choice(T("GameMode"), [T("SinglePlayer"), T("Coop"), "Deathmatch", "AltDeathmatch"], (int)session.Mode);
        var connection = new StackPanel();
        dialog.Form.Children.Add(connection);
        var connectionRow = Columns(connection);
        var role = dialog.Choice(T("Connection"), [T("HostGame"), T("JoinGame")], session.Join ? 1 : 0, connectionRow.Left);
        var port = dialog.Field(T("NetworkPortOptional"), session.Port, connectionRow.Right);
        var host = dialog.Field(T("HostAddress"), session.Host, connection);
        var hostOptions = new StackPanel();
        connection.Children.Add(hostOptions);
        var limits = Columns(hostOptions);
        var frags = dialog.Field(T("FragLimit"), session.FragLimit, limits.Left);
        var time = dialog.Field(T("TimeLimitMinutes"), session.TimeLimit, limits.Right);
        var flags = Columns(hostOptions);
        var flags1 = dialog.Field("DMFlags", session.DmFlags, flags.Left);
        var flags2 = dialog.Field("DMFlags2", session.DmFlags2, flags.Right);
        var editFlags = new Button { Content = T("ChooseFlags"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 10) };
        editFlags.Click += (_, _) => EditFlags(dialog, flags1, flags2);
        hostOptions.Children.Add(editFlags);
        var primary = Columns(connection);
        var players = dialog.Field(T("PlayerCount"), session.Players, primary.Left);
        var netMode = dialog.Choice(T("NetworkMode"), [T("Default"), "0 · Peer-to-Peer", "1 · Client/Server"], session.NetMode + 1, primary.Right);
        var advanced = Columns(connection);
        var dup = dialog.Field(T("TicDup") + " (1–9)", session.Dup, advanced.Left);
        var extra = new CheckBox { Content = T("ExtraTic"), IsChecked = session.ExtraTic, Margin = new(0, 24, 0, 0) };
        advanced.Right.Children.Add(extra);

        var saveField = new DockPanel();
        var browse = new Button { Content = T("Browse"), Margin = new(6, 0, 0, 0) };
        DockPanel.SetDock(browse, Dock.Right);
        saveField.Children.Add(browse);
        var save = new TextBox { Text = session.SaveGame };
        saveField.Children.Add(save);
        browse.Click += (_, _) =>
        {
            var picker = new OpenFileDialog
            {
                Filter = $"{T("Saves")}|*.zds;*.dsg;*.esg;*.sav|{T("AllFiles")}|*.*",
                InitialDirectory = portDirectory ?? ""
            };
            if (picker.ShowDialog(dialog) == true)
                save.Text = picker.FileName;
        };
        dialog.AddField(T("SavedGameOptional"), saveField, connection);
        System.Windows.Automation.AutomationProperties.SetName(save, T("SavedGameOptional"));

        void Update()
        {
            connection.Visibility = mode.SelectedIndex > 0 ? Visibility.Visible : Visibility.Collapsed;
            ((FrameworkElement)host.Parent).Visibility = role.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            hostOptions.Visibility = role.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            ((FrameworkElement)players.Parent).Visibility = hostOptions.Visibility;
        }
        mode.SelectionChanged += (_, _) => Update();
        role.SelectionChanged += (_, _) => Update();
        Update();
        if (dialog.ShowDialog() != true)
            return null;
        return new()
        {
            Mode = (GameMode)mode.SelectedIndex,
            Join = role.SelectedIndex == 1, Host = host.Text.Trim(), Port = port.Text.Trim(), Players = players.Text.Trim(),
            FragLimit = frags.Text.Trim(), TimeLimit = time.Text.Trim(), DmFlags = flags1.Text.Trim(), DmFlags2 = flags2.Text.Trim(),
            SaveGame = save.Text.Trim(), NetMode = netMode.SelectedIndex - 1, ExtraTic = extra.IsChecked == true, Dup = dup.Text.Trim()
        };
    }

    private static (StackPanel Left, StackPanel Right) Columns(Panel parent)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = new(10) });
        grid.ColumnDefinitions.Add(new());
        var left = new StackPanel();
        var right = new StackPanel();
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(right);
        parent.Children.Add(grid);
        return (left, right);
    }

    private static void EditFlags(Window owner, TextBox first, TextBox second)
    {
        if ((!string.IsNullOrWhiteSpace(first.Text) && !int.TryParse(first.Text, out _)) ||
            (!string.IsNullOrWhiteSpace(second.Text) && !int.TryParse(second.Text, out _)))
        {
            LauncherDialog.ShowMessage(owner, "DMFlags", T("InvalidFlags"));
            return;
        }
        var dialog = new LauncherDialog(owner, T("ZdoomFlags"), 660);
        var columns = Columns(dialog.Form);
        var readFirst = FlagOptions(dialog, columns.Left, "DMFlags", first.Text,
        [
            (0, T("Flag0")), (1, T("Flag1")), (2, T("Flag2")),
            (6, T("Flag6")), (7, T("Flag7")), (8, T("Flag8")),
            (9, T("Flag9")), (10, T("Flag10")), (11, T("Flag11")), (12, T("Flag12")),
            (13, T("Flag13")), (14, T("Flag14")), (15, T("Flag15")),
            (20, T("Flag20")), (21, T("Flag21")),
            (24, T("Flag24")), (25, T("Flag25")), (26, T("Flag26")),
            (27, T("Flag27")), (28, T("Flag28")), (29, T("Flag29")),
            (30, T("Flag30"))
        ], withModes: true);
        var readSecond = FlagOptions(dialog, columns.Right, "DMFlags2", second.Text,
        [
            (1, T("Flag2_1")), (4, T("Flag2_4")), (6, T("Flag2_6")),
            (7, T("Flag2_7")), (8, T("Flag2_8")), (9, T("Flag2_9")),
            (10, T("Flag2_10")), (12, T("Flag2_12")), (13, T("Flag2_13")),
            (14, T("Flag2_14")), (15, T("Flag2_15")), (16, T("Flag2_16")),
            (17, T("Flag2_17")), (18, T("Flag2_18")), (19, T("Flag2_19")),
            (20, T("Flag2_20")), (21, T("Flag2_21")), (22, T("Flag2_22")),
            (23, T("Flag2_23")), (24, T("Flag2_24")), (25, T("Flag2_25")),
            (26, T("Flag2_26")), (27, T("Flag2_27"))
        ], withModes: false);
        if (dialog.ShowDialog() == true)
        {
            first.Text = readFirst().ToString(CultureInfo.InvariantCulture);
            second.Text = readSecond().ToString(CultureInfo.InvariantCulture);
        }
    }

    private static Func<int> FlagOptions(LauncherDialog dialog, StackPanel column, string title, string text,
        (int Bit, string Label)[] options, bool withModes)
    {
        int.TryParse(text, out var original);
        var flags = new List<(int Mask, CheckBox Control)>();
        var modes = new List<(int Shift, ComboBox Control)>();
        column.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 6) });
        foreach (var (bit, label) in options)
        {
            var mask = 1 << bit;
            var box = new CheckBox
            {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
                IsChecked = (original & mask) != 0, Margin = new(0, 0, 0, 3)
            };
            column.Children.Add(box);
            flags.Add((mask, box));
        }
        if (withModes)
        {
            modes.Add((3, dialog.Choice(T("FallDamage"), [T("Off"), "ZDoom", "Hexen", "Strife"], (original >> 3) & 3, column)));
            foreach (var (shift, label) in new[] { (16, T("Jump")), (18, T("Freelook")), (22, T("Crouch")) })
                modes.Add((shift, dialog.Choice(label, [T("Default"), T("Disallow"), T("Force"), T("Reserved")], (original >> shift) & 3, column)));
        }
        return () =>
        {
            var value = original;
            foreach (var (mask, box) in flags)
                value = box.IsChecked == true ? value | mask : value & ~mask;
            foreach (var (shift, control) in modes)
                value = (value & ~(3 << shift)) | (control.SelectedIndex << shift);
            return value;
        };
    }
}
