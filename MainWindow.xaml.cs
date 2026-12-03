using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using static QZDL4.Localization;

namespace QZDL4;

public partial class MainWindow : Window
{
    public static readonly DependencyProperty PathsVisibleProperty =
        DependencyProperty.Register(nameof(PathsVisible), typeof(bool), typeof(MainWindow));

    public bool PathsVisible { get => (bool)GetValue(PathsVisibleProperty); private set => SetValue(PathsVisibleProperty, value); }

    private readonly ObservableCollection<ModEntry> mods = [];
    private SessionSettings session = new();
    private Dictionary<string, string> pickerDirectories = new();
    private string portName = "";
    private string iwadName = "";
    private bool updating = true;
    private bool closing;
    private bool stateReadable = true;
    private bool saveOnClose = true;
    private string? skippedUpdateVersion;
    private readonly CancellationTokenSource updateCancellation = new();
    private CancellationTokenSource? mapScan;
    private readonly CancellationTokenSource versionScans = new();
    private readonly SemaphoreSlim versionSlots = new(2);
    private bool? numberedIwad;
    private string? scannedIwad;

    public MainWindow(string[] startupArgs, bool checkForUpdates = true)
    {
        Use("en");
        InitializeComponent();
        ConfigureWindowFit();
        LauncherDialog.TrackWindowAppearance(this);
        LanguageChoice.ItemsSource = Languages;
        ThemeChoice.ItemsSource = LauncherThemes.Options;
        ModsList.ItemsSource = mods;
        mods.CollectionChanged += (_, _) =>
        {
            if (updating)
                return;
            UpdateModView();
            ScanMaps();
        };
        ConfigureLibrary(PortsPanel, ports: true);
        ConfigureLibrary(IwadsPanel, ports: false);

        var loaded = false;
        try
        {
            var state = StateStore.Load();
            var adjacent = Path.Combine(AppContext.BaseDirectory, "zdl.ini");
            if (!File.Exists(StateStore.Path) && File.Exists(adjacent))
                state = LegacyConfig.Read(adjacent).ReadSettings(AppContext.BaseDirectory);
            ApplySettings(state);
            RestorePosition(state);
            loaded = true;
        }
        catch (Exception error) when (Recoverable(error) || error is JsonException)
        {
            stateReadable = false;
            ApplySettings(new());
            SetStatus(T("StorageReadError", error.Message), true);
        }
        if (loaded)
            SetReadyStatus();
        ContentRendered += Startup;

        async void Startup(object? sender, EventArgs args)
        {
            ContentRendered -= Startup;
            OpenStartupFiles(startupArgs);
            if (!closing && checkForUpdates)
                await CheckForUpdatesAsync();
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        LauncherUpdates.AvailableUpdate? update;
        var cancellationToken = updateCancellation.Token;
        try { update = await LauncherUpdates.CheckAsync(skippedUpdateVersion, cancellationToken); }
        catch (Exception error) when (LauncherUpdates.IsUpdateError(error) || error is OperationCanceledException) { return; }
        if (closing || update is null)
            return;

        var dialog = new LauncherDialog(this, T("UpdateTitle"), 520, accept: null, cancel: "UpdateLater");
        dialog.Form.Children.Add(new TextBlock { Text = T("UpdateAvailable", update.Version), TextWrapping = TextWrapping.Wrap });
        var skip = false;
        dialog.AddButton(T("UpdateSkip"), () => { skip = true; dialog.DialogResult = false; });
        dialog.AddButton(T("UpdateNow"), () => dialog.DialogResult = true);
        var download = dialog.ShowDialog() == true;
        if (skip)
        {
            skippedUpdateVersion = update.Version.ToString();
            if (stateReadable)
                Run(() => StateStore.Save(CaptureSettings(persist: true)));
        }
        if (!download || closing)
            return;

        SetStatus(T("UpdateDownloading", update.Version));
        try
        {
            await LauncherUpdates.DownloadAndScheduleAsync(update, Code, () =>
            {
                if (stateReadable)
                    StateStore.Save(CaptureSettings(persist: true));
            }, cancellationToken);
            saveOnClose = false;
            Close();
        }
        catch (OperationCanceledException) when (closing) { }
        catch (Exception error) when (LauncherUpdates.IsUpdateError(error) || error is OperationCanceledException)
        {
            SetStatus(T("UpdateError", error.Message), true);
        }
    }

    private void ConfigureLibrary(LibraryPanel panel, bool ports)
    {
        panel.AddRequested = () => Run(() =>
        {
            if (ChooseFiles(ports ? T("AddPorts") : T("AddIwads"),
                ports ? T("WindowsExecutables") + "|*.exe" : DoomFiles.IwadFilter, ports ? "port" : "iwad", multiple: true) is { } paths)
                AddLibraryFiles(panel, paths, ports);
        });
        panel.DiscoverRequested = () => DiscoverLibrary(panel, ports);
        panel.FilesDropped = paths => Run(() => AddLibraryFiles(panel, paths, ports));
        panel.EditRequested = entry => Run(() => EditLibraryEntry(panel, entry, ports));
        panel.Entries.CollectionChanged += (_, e) => LibraryChanged(ports, e);
    }

    private void LibraryChanged(bool ports, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace && e.NewItems is not null)
            foreach (var entry in e.NewItems.OfType<LibraryEntry>())
                ReadVersion(entry, ports);
        if (updating)
            return;
        if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems is not null)
            foreach (var entry in e.OldItems.OfType<LibraryEntry>())
                UpdateTabAliases(ports, entry.Name, "");
        RefreshChoices();
        SetReadyStatus();
        if (!ports)
            ScanMaps();
    }

    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private async void ReadVersion(LibraryEntry entry, bool port)
    {
        var cancellation = versionScans.Token;
        try
        {
            await versionSlots.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                var release = await Task.Run(() => FileVersions.Read(entry.Path, port), cancellation).ConfigureAwait(false);
                await Dispatcher.InvokeAsync(() => entry.SetDetectedRelease(release), DispatcherPriority.Background, cancellation);
            }
            finally
            {
                versionSlots.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // The launcher is closing.
        }
    }

    private sealed record LaunchChoice(string Alias, string Label, LibraryEntry? Entry = null);

    private void RefreshChoices()
    {
        portName = FillChoice(PortChoice, PortsPanel.Entries, portName, T("SelectPort"));
        iwadName = FillChoice(IwadChoice, IwadsPanel.Entries, iwadName, T("EngineDefault"));
    }

    private string FillChoice(ComboBox selector, IEnumerable<LibraryEntry> source, string name, string placeholder)
    {
        var entries = source.Select(entry => new LaunchChoice(entry.Name, entry.Name, entry)).ToList();
        entries.Insert(0, new("", placeholder));
        var selected = entries.Find(entry => Same(entry.Alias, name));
        if (selected is null && name.Length > 0)
        {
            selected = new(name, T("MissingChoice", name));
            entries.Insert(0, selected);
        }
        selected ??= entries[0];
        var wasUpdating = updating;
        updating = true;
        selector.ItemsSource = entries;
        selector.SelectedItem = selected;
        updating = wasUpdating;
        return selected.Alias;
    }

    private void PortChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || PortChoice.SelectedItem is not LaunchChoice entry)
            return;
        portName = entry.Alias;
        SetReadyStatus();
    }

    private void IwadChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || IwadChoice.SelectedItem is not LaunchChoice entry)
            return;
        iwadName = entry.Alias;
        SetReadyStatus();
        ScanMaps();
    }

    private LibraryEntry? SelectedPort => PortsPanel.Entries.FirstOrDefault(entry => Same(entry.Name, portName));
    private LibraryEntry? SelectedIwad => IwadsPanel.Entries.FirstOrDefault(entry => Same(entry.Name, iwadName));

    private async void DiscoverLibrary(LibraryPanel panel, bool ports)
    {
        var directory = ChooseFolder(ports ? T("PickPortFolder") : T("PickIwadFolder"), ports ? "port" : "iwad");
        if (directory is null)
            return;
        SetStatus(T("ScanningFolder"));
        try
        {
            var found = await Task.Run(() => DoomFiles.Discover(directory, ports).Order(StringComparer.OrdinalIgnoreCase).ToArray());
            if (closing)
                return;
            if (found.Length == 0)
                SetStatus(T("NoMatches"));
            else
                AddLibraryFiles(panel, found, ports);
        }
        catch (Exception error) when (Recoverable(error))
        {
            SetStatus(error.Message, true);
        }
    }

    private void AddLibraryFiles(LibraryPanel panel, IEnumerable<string> paths, bool ports)
    {
        var added = new List<LibraryEntry>();
        var assignedIwad = iwadName.Length > 0;
        var names = new HashSet<string>(panel.Entries.Select(entry => entry.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var raw in paths)
        {
            var path = Path.GetFullPath(raw);
            if (!File.Exists(path) || (ports && !Same(Path.GetExtension(path), ".exe")) ||
                panel.Entries.Any(entry => Same(entry.Path, path)) || added.Any(entry => Same(entry.Path, path)))
                continue;
            var stem = DoomFiles.Name(path, ports);
            var name = stem;
            for (var suffix = 2; !names.Add(name); suffix++)
                name = $"{stem} ({suffix})";
            added.Add(new(name, path));
        }
        if (added.Count == 0)
        {
            SetStatus(T("NoNewFiles"));
            return;
        }
        updating = true;
        foreach (var entry in added)
            panel.Entries.Add(entry);
        if (!ports && !assignedIwad && panel.Entries.Count == added.Count)
            iwadName = added[0].Name;
        updating = false;
        RefreshChoices();
        panel.Select(added[0]);
        if (!ports)
            ScanMaps();
        SetStatus(added.Count == 1 ? T("OneAdded", added[0].Name) : T("ManyAdded", added.Count));
    }

    private void EditLibraryEntry(LibraryPanel panel, LibraryEntry entry, bool ports)
    {
        var dialog = new LauncherDialog(this, ports ? T("EditPort") : T("EditIwad"));
        var name = dialog.Field(T("DisplayName"), entry.Name);
        var pathRow = new DockPanel();
        var browse = new Button { Content = T("Browse"), Margin = new(6, 0, 0, 0) };
        DockPanel.SetDock(browse, Dock.Right);
        pathRow.Children.Add(browse);
        var path = new TextBox { Text = entry.Path };
        pathRow.Children.Add(path);
        dialog.AddField(T("FilePath"), pathRow);
        System.Windows.Automation.AutomationProperties.SetName(path, T("FilePath"));
        var version = dialog.Field(T("Version"), entry.Version ?? "");
        var versionHint = new TextBlock { Style = (Style)FindResource("MutedText") };
        dialog.Form.Children.Add(versionHint);
        string? selectedPath = entry.Path;

        void UpdateVersionField()
        {
            var sameFile = Same(selectedPath, entry.Path);
            var detected = sameFile ? entry.DetectedVersion : null;
            version.IsReadOnly = detected is not null;
            version.Text = detected ?? (sameFile ? entry.ManualVersion : null) ?? "";
            versionHint.Text = T(version.IsReadOnly ? "DetectedVersionHint" : "ManualVersionHint");
        }

        void OnEntryVersionChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LibraryEntry.Version) && Same(selectedPath, entry.Path) && entry.DetectedVersion is not null)
                UpdateVersionField();
        }

        path.TextChanged += (_, _) =>
        {
            var text = path.Text.Trim();
            string? nextPath;
            try { nextPath = text.Length == 0 ? null : Path.GetFullPath(text); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException) { nextPath = null; }
            if (Same(selectedPath, nextPath))
                return;
            selectedPath = nextPath;
            UpdateVersionField();
        };
        UpdateVersionField();
        entry.PropertyChanged += OnEntryVersionChanged;
        dialog.Closed += (_, _) => entry.PropertyChanged -= OnEntryVersionChanged;

        browse.Click += (_, _) =>
        {
            if (ChooseFiles(T("PickFile"), ports ? T("WindowsExecutables") + "|*.exe" : DoomFiles.IwadFilter,
                ports ? "port" : "iwad", owner: dialog) is { Length: > 0 } files)
                path.Text = files[0];
        };
        dialog.Validate = () =>
        {
            var validName = name.Text.Trim();
            if (validName.Length > 0 && selectedPath is not null &&
                (Same(selectedPath, entry.Path) || (File.Exists(selectedPath) && (!ports || Same(Path.GetExtension(selectedPath), ".exe")))) &&
                !panel.Entries.Any(other => other != entry && (Same(other.Name, validName) || Same(other.Path, selectedPath))))
                return true;
            LauncherDialog.ShowMessage(dialog, dialog.Title, T("UniqueName"));
            return false;
        };
        if (dialog.ShowDialog() != true)
            return;
        var replacement = new LibraryEntry(name.Text.Trim(), selectedPath!, version.IsReadOnly ? entry.ManualVersion : version.Text);
        var samePath = Same(entry.Path, replacement.Path);
        if (samePath)
            replacement.SetDetectedRelease(entry.DetectedRelease);
        var index = panel.Entries.IndexOf(entry);
        if (index < 0)
            return;
        UpdateTabAliases(ports, entry.Name, replacement.Name);
        panel.Entries[index] = replacement;
        panel.Select(replacement);
        if (stateReadable && (entry.ManualVersion != replacement.ManualVersion || (!samePath && replacement.ManualVersion is not null)))
            StateStore.Save(CaptureSettings(persist: true));
    }

    private void AddModFiles(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (ChooseFiles(T("AddModFiles"), DoomFiles.ModFilter, "mods", multiple: true) is { } paths)
            AddMods(paths);
    });

    private void AddModDirectory(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (ChooseFolder(T("AddModFolder"), "modFolder") is { } directory)
            AddMods([directory]);
    });

    private void OpenRecentModsMenu(object sender, RoutedEventArgs e) => Run(() =>
    {
        RecentModsMenu.Items.Clear();
        RecentModsMenu.IsEnabled = false;
        if (!stateReadable)
            return;
        foreach (var path in StateStore.Load().RecentMods.Where(path => !string.IsNullOrWhiteSpace(path)).Take(StateStore.RecentModLimit))
        {
            var available = ModExists(path);
            var entry = new MenuItem
            {
                Header = new TextBlock { Text = new ModEntry(path).Name, MaxWidth = 290, TextTrimming = TextTrimming.CharacterEllipsis },
                IsEnabled = available,
                ToolTip = available ? path : $"{T("RecentModMissing")}\n{path}"
            };
            ToolTipService.SetShowOnDisabled(entry, true);
            entry.Click += (_, _) => Run(() => UseRecentMod(path));
            RecentModsMenu.Items.Add(entry);
        }
        if (RecentModsMenu.Items.Count == 0)
            return;
        RecentModsMenu.IsEnabled = true;
        RecentModsMenu.Items.Add(new Separator { Style = (Style)FindResource("MenuSeparator") });
        var clear = new MenuItem { Header = T("ClearRecentMods") };
        clear.Click += (_, _) => Run(StateStore.ClearRecentMods);
        RecentModsMenu.Items.Add(clear);
    });

    private void UseRecentMod(string path)
    {
        if (!ModExists(path))
            throw new FileNotFoundException(T("ModFileMissing", path));
        var existing = mods.FirstOrDefault(mod => Same(Path.TrimEndingDirectorySeparator(mod.Path), Path.TrimEndingDirectorySeparator(path)));
        if (existing is null)
            AddMods([path]);
        else if (!existing.Enabled)
            Toggle(existing);
        else
        {
            ModsList.SelectedItem = existing;
            ModsList.ScrollIntoView(existing);
        }
    }

    private static bool ModExists(string path) => File.Exists(path) || Directory.Exists(path);

    private void AddMods(IEnumerable<string> paths)
    {
        var existing = new HashSet<string>(mods.Select(mod => mod.Path), StringComparer.OrdinalIgnoreCase);
        var added = paths.Select(Path.GetFullPath).Where(path => ModExists(path) && existing.Add(path)).ToList();
        if (added.Count == 0)
        {
            SetStatus(T("NoNewFiles"));
            return;
        }
        var wasUpdating = updating;
        updating = true;
        foreach (var path in added)
            mods.Add(new(path));
        updating = wasUpdating;
        ModsList.SelectedItem = mods[^1];
        ModsList.ScrollIntoView(mods[^1]);
        UpdateModView();
        ScanMaps();
        SetReadyStatus();
    }

    private void FilesDragOver(object sender, DragEventArgs e) => SetFileDropEffect(e);

    internal static void SetFileDropEffect(DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void ModsDropped(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            Run(() =>
            {
                if (paths.Length == 1 && Same(Path.GetExtension(paths[0]), ".zdl"))
                    LoadProfile(paths[0]);
                else
                    AddMods(paths);
            });
        e.Handled = true;
    }

    private void ToggleMod(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: ModEntry entry })
            Toggle(entry);
    }

    private void ModsDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origin &&
            ItemsControl.ContainerFromElement(ModsList, origin) is ListBoxItem { DataContext: ModEntry entry })
            Toggle(entry);
    }

    private void Toggle(ModEntry entry)
    {
        var index = mods.IndexOf(entry);
        if (index < 0)
            return;
        mods[index] = entry with { Enabled = !entry.Enabled };
        ModsList.SelectedItem = mods[index];
    }

    private void RemoveMods(object sender, RoutedEventArgs e) => RemoveSelectedMods();
    private void MoveModsUp(object sender, RoutedEventArgs e) => MoveSelectedMods(-1);
    private void MoveModsDown(object sender, RoutedEventArgs e) => MoveSelectedMods(1);
    private void ModSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateModView();

    private void RemoveSelectedMods()
    {
        var selected = ModsList.SelectedItems.Cast<ModEntry>().ToArray();
        if (selected.Length == 0)
            return;
        var index = ModsList.SelectedIndex;
        updating = true;
        foreach (var entry in selected)
            mods.Remove(entry);
        updating = false;
        ModsList.SelectedIndex = Math.Min(index, mods.Count - 1);
        UpdateModView();
        ScanMaps();
    }

    private void MoveSelectedMods(int direction)
    {
        var selected = ModsList.SelectedItems.Cast<ModEntry>().ToHashSet();
        var indices = Enumerable.Range(0, mods.Count).Where(index => selected.Contains(mods[index])).ToArray();
        if (indices.Length == 0)
            return;
        if (direction > 0)
            Array.Reverse(indices);
        updating = true;
        foreach (var index in indices)
        {
            var destination = index + direction;
            if (destination >= 0 && destination < mods.Count && !selected.Contains(mods[destination]))
                mods.Move(index, destination);
        }
        ModsList.SelectedItems.Clear();
        foreach (var entry in mods.Where(selected.Contains))
            ModsList.SelectedItems.Add(entry);
        ModsList.ScrollIntoView(ModsList.SelectedItem);
        updating = false;
        UpdateModView();
    }

    private void UpdateModView()
    {
        if (ModCount is null || ModsList is null || ModUp is null || updating)
            return;
        ModEmpty.Visibility = mods.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ModCount.Text = T("ModCount", mods.Count(mod => mod.Enabled), mods.Count);
        var selected = ModsList.SelectedItems.Cast<ModEntry>().ToHashSet();
        RemoveModsButton.IsEnabled = selected.Count > 0;
        ModUp.IsEnabled = Enumerable.Range(1, Math.Max(0, mods.Count - 1))
            .Any(index => selected.Contains(mods[index]) && !selected.Contains(mods[index - 1]));
        ModDown.IsEnabled = Enumerable.Range(0, Math.Max(0, mods.Count - 1))
            .Any(index => selected.Contains(mods[index]) && !selected.Contains(mods[index + 1]));
    }

    private void MapChoiceLoaded(object sender, RoutedEventArgs e)
    {
        if (MapChoice.Template.FindName("PART_EditableTextBox", MapChoice) is TextBox editor)
            editor.CharacterCasing = CharacterCasing.Upper;
    }

    private void ScanMaps()
    {
        mapScan?.Cancel();
        var current = new CancellationTokenSource();
        mapScan = current;
        var iwad = SelectedIwad?.Path;
        var files = mods.Where(mod => mod.Enabled).Select(mod => mod.Path).ToArray();
        _ = Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                var result = await Task.Run(() => DoomFiles.Maps(iwad, files, current.Token), current.Token);
                if (closing || current.IsCancellationRequested)
                    return;
                var text = MapChoice.Text.ToUpperInvariant();
                MapChoice.ItemsSource = result.Maps.Prepend("").ToArray();
                MapChoice.Text = text;
                numberedIwad = result.NumberedIwad;
                scannedIwad = iwad;
            }
            catch (OperationCanceledException)
            {
                // A newer selection owns the map list.
            }
            catch (Exception error) when (Recoverable(error))
            {
                if (!closing && !current.IsCancellationRequested)
                    SetStatus(error.Message, true);
            }
            finally
            {
                if (mapScan == current)
                    mapScan = null;
                current.Dispose();
            }
        }, DispatcherPriority.Background);
    }

    private void Navigate(object sender, RoutedEventArgs e) => SelectView((Button)sender);
    private void OpenLibrary(object sender, RoutedEventArgs e) => SelectView(LibraryNav);

    private void SelectView(Button navigation)
    {
        StartView.Visibility = navigation == StartNav ? Visibility.Visible : Visibility.Collapsed;
        LibraryView.Visibility = navigation == LibraryNav ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = navigation == SettingsNav ? Visibility.Visible : Visibility.Collapsed;
        foreach (var button in new[] { StartNav, LibraryNav, SettingsNav })
            button.Tag = button == navigation ? "Active" : null;
        var titleKey = navigation == StartNav ? "Loc.Start" : navigation == LibraryNav ? "Loc.Library" : "Loc.Settings";
        ViewTitle.SetResourceReference(TextBlock.TextProperty, titleKey);
        QueueWindowFit();
    }

    private void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || LanguageChoice.SelectedValue is not string code || code == Code)
            return;
        ApplyLanguage(code);
        RefreshChoices();
        UpdateModView();
        UpdateSessionLabels();
        SetReadyStatus();
    }

    private void ApplyLanguage(string? code)
    {
        if (code != Code)
        {
            Use(code);
            foreach (var entry in IwadsPanel.Entries)
                entry.RefreshVersionLabel();
        }
        Language = XmlLanguage.GetLanguage(Code);
        LanguageChoice.SelectedValue = Code;
    }

    private void ThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || ThemeChoice.SelectedValue is not string id || id == LauncherThemes.Current.Id)
            return;
        ApplyTheme(id);
        if (stateReadable)
            Run(() => StateStore.Save(CaptureSettings(persist: true)));
    }

    private void ApplyTheme(string? id)
    {
        LauncherThemes.Apply(id);
        LauncherThemes.ApplyTextModeFontSize(this);
        LauncherThemes.ApplyConfigurationColors(LibraryView);
        LauncherThemes.ApplyConfigurationColors(SettingsView);
        LauncherThemes.ApplyConfigurationColors(Footer);
        ThemeChoice.SelectedValue = LauncherThemes.Current.Id;
        LauncherDialog.ApplyThemeTitle(this);
        QueueWindowFit();
    }

    private void PathsChanged(object sender, RoutedEventArgs e) => PathsVisible = ShowPaths.IsChecked == true;

    private void EditMultiplayer(object sender, RoutedEventArgs e)
    {
        var path = SelectedPort?.Path;
        var value = MultiplayerDialog.Edit(this, session, path is null ? null : Path.GetDirectoryName(path));
        if (value is null)
            return;
        session = value;
        UpdateSessionLabels();
    }

    private void UpdateSessionLabels()
    {
        var mode = session.Mode switch
        {
            GameMode.Single => T("Off"),
            GameMode.Coop => T("Coop"),
            GameMode.AltDeathmatch => "AltDeathmatch",
            _ => "Deathmatch"
        };
        MultiplayerButton.Content = $"{T("Multiplayer")}  ·  {mode}";
        var action = session.Mode == GameMode.Single ? "Play" : session.Join ? "JoinGame" : "HostGame";
        LaunchButton.Content = T(action);
    }

    private LaunchProfile CaptureProfile() => new()
    {
        PortName = portName, IwadName = iwadName, Map = MapChoice.Text.Trim().ToUpperInvariant(), Skill = Math.Max(0, SkillChoice.SelectedIndex),
        Arguments = ExtraArguments.Text, Mods = mods.ToList(), Session = session
    };

    private void ApplyProfile(LaunchProfile profile)
    {
        var wasUpdating = updating;
        updating = true;
        portName = profile.PortName;
        iwadName = profile.IwadName;
        mods.Clear();
        foreach (var item in profile.Mods)
            mods.Add(item);
        MapChoice.Text = profile.Map?.ToUpperInvariant() ?? "";
        SkillChoice.SelectedIndex = Math.Clamp(profile.Skill, 0, 5);
        ExtraArguments.Text = profile.Arguments;
        session = profile.Session;
        RefreshChoices();
        updating = wasUpdating;
        UpdateModView();
        UpdateSessionLabels();
        ScanMaps();
    }

    private LauncherState CaptureSettings(bool persist = false)
    {
        var profile = CaptureProfile();
        var bounds = RestoreBounds;
        var remember = RememberMods.IsChecked == true;
        var keepMods = !persist || remember;
        return new()
        {
            Ports = PortsPanel.Entries.ToList(), Iwads = IwadsPanel.Entries.ToList(),
            Profile = keepMods ? profile : profile with { Mods = [] },
            Tabs = CaptureTabs(profile, keepMods), ActiveTab = LaunchTabs.SelectedIndex,
            Language = Code, Theme = LauncherThemes.Current.Id,
            AlwaysArguments = AlwaysArguments.Text, CloseOnLaunch = CloseOnLaunch.IsChecked == true,
            ShowPaths = PathsVisible, RememberMods = remember, TransparentLaunch = TransparentLaunch.IsChecked == true,
            Width = bounds.Width > 0 ? bounds.Width : Width, Height = bounds.Height > 0 ? bounds.Height : Height,
            Left = double.IsFinite(bounds.Left) ? bounds.Left : null, Top = double.IsFinite(bounds.Top) ? bounds.Top : null,
            PickerDirectories = pickerDirectories, SkippedUpdateVersion = skippedUpdateVersion
        };
    }

    private void ApplySettings(LauncherState state)
    {
        updating = true;
        ApplyLanguage(state.Language);
        ApplyTheme(state.Theme);
        PortsPanel.Entries.Clear();
        IwadsPanel.Entries.Clear();
        foreach (var entry in state.Ports)
            PortsPanel.Entries.Add(entry);
        foreach (var entry in state.Iwads)
            IwadsPanel.Entries.Add(entry);
        AlwaysArguments.Text = state.AlwaysArguments;
        CloseOnLaunch.IsChecked = state.CloseOnLaunch;
        ShowPaths.IsChecked = state.ShowPaths;
        RememberMods.IsChecked = state.RememberMods;
        TransparentLaunch.IsChecked = state.TransparentLaunch;
        pickerDirectories = state.PickerDirectories;
        skippedUpdateVersion = state.SkippedUpdateVersion;
        if (state.Width >= MinWidth && state.Width <= SystemParameters.VirtualScreenWidth)
            Width = state.Width;
        if (state.Height >= MinHeight && state.Height <= SystemParameters.VirtualScreenHeight)
            Height = state.Height;
        RestoreTabs(state);
        updating = false;
        ActivateTab((TabItem)LaunchTabs.SelectedItem);
    }

    private void RestorePosition(LauncherState state)
    {
        if (state.Left is not { } left || state.Top is not { } top ||
            left < SystemParameters.VirtualScreenLeft || top < SystemParameters.VirtualScreenTop ||
            left + 100 > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth ||
            top + 80 > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = left;
        Top = top;
    }

    private void OpenStartupFiles(string[] arguments)
    {
        if (arguments.Length == 0)
            return;
        Run(() =>
        {
            var ini = arguments.FirstOrDefault(arg => Same(Path.GetExtension(arg), ".ini"));
            var profile = arguments.FirstOrDefault(arg => Same(Path.GetExtension(arg), ".zdl"));
            if (ini is not null)
                LoadSettings(ini);
            if (profile is not null)
                LoadProfile(profile);
            var resources = arguments.Where(arg => !arg.StartsWith('-') &&
                !Same(Path.GetExtension(arg), ".ini") && !Same(Path.GetExtension(arg), ".zdl")).ToArray();
            if (resources.Length > 0)
            {
                if (profile is null)
                    mods.Clear();
                AddMods(resources);
            }
            if (profile is not null && TransparentLaunch.IsChecked == true)
                StartSelectedPort(transparent: true);
        });
    }

    private void OpenProfileMenu(object sender, RoutedEventArgs e) => OpenMenu((Button)sender);
    private void OpenAddModMenu(object sender, RoutedEventArgs e) => OpenMenu((Button)sender);

    private static void OpenMenu(Button button)
    {
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }

    private void OpenProfile(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (ChooseFiles(T("OpenProfile"), T("ZdlProfiles") + "|*.zdl", "profile") is { } paths)
            LoadProfile(paths[0]);
    });

    private void LoadProfile(string path)
    {
        path = Path.GetFullPath(path);
        var profile = LegacyConfig.Read(path).ReadProfile(Path.GetDirectoryName(path)!);
        AddLaunchTab(Path.GetFileNameWithoutExtension(path), profile);
        SelectView(StartNav);
        SetStatus(T("ProfileLoaded", Path.GetFileName(path)));
    }

    private void SaveProfile(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (ChooseSave(T("SaveProfile"), T("ZdlProfiles") + "|*.zdl", ".zdl", "profile") is { } path)
        {
            LegacyConfig.WriteProfile(path, CaptureProfile());
            SetStatus(T("ProfileSaved", Path.GetFileName(path)));
        }
    });

    private void ImportSettings(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (ChooseFiles(T("ImportConfig"), T("IniConfigs") + "|*.ini", "ini") is { } paths)
            LoadSettings(paths[0]);
    });

    private void LoadSettings(string path)
    {
        path = Path.GetFullPath(path);
        var incoming = LegacyConfig.Read(path).ReadSettings(Path.GetDirectoryName(path)!);
        var current = CaptureSettings();
        var tabs = current.Tabs!;
        tabs[current.ActiveTab] = tabs[current.ActiveTab] with { Profile = incoming.Profile };
        ApplySettings(incoming with
        {
            Language = current.Language, Theme = current.Theme, Width = current.Width, Height = current.Height, Left = current.Left, Top = current.Top,
            PickerDirectories = pickerDirectories, SkippedUpdateVersion = current.SkippedUpdateVersion,
            Tabs = tabs, ActiveTab = current.ActiveTab
        });
        stateReadable = true;
        SetStatus(T("ConfigImported", Path.GetFileName(path)));
    }

    private void ExportSettings(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (ChooseSave(T("ExportConfig"), T("IniConfigs") + "|*.ini", ".ini", "ini") is { } path)
        {
            LegacyConfig.WriteSettings(path, CaptureSettings());
            SetStatus(T("ConfigSaved", Path.GetFileName(path)));
        }
    });

    private void ClearMods(object sender, RoutedEventArgs e)
    {
        mods.Clear();
        SetReadyStatus();
    }

    private void ClearProfile(object sender, RoutedEventArgs e)
    {
        ApplyProfile(new());
        SetReadyStatus();
    }

    private void ResetSettings(object sender, RoutedEventArgs e)
    {
        if (!LauncherDialog.ShowMessage(this, T("ResetAll"), T("ResetPrompt"), "Reset"))
            return;
        ApplySettings(new());
        stateReadable = true;
        SetReadyStatus();
        Run(() => StateStore.Save(CaptureSettings(persist: true), resetRecentMods: true));
    }

    private void EditAssociations(object sender, RoutedEventArgs e) => Run(() =>
    {
        var dialog = new LauncherDialog(this, T("Associations"), 470);
        var description = new TextBlock
        {
            Text = T("ChooseAssociations", App.DisplayName),
            Style = (Style)FindResource("MutedText"), Margin = new(0, 0, 0, 13)
        };
        dialog.Form.Children.Add(description);
        var grid = new UniformGrid { Columns = 3 };
        dialog.Form.Children.Add(grid);
        var checkboxes = DoomFiles.AssociatedExtensions.Select(extension => new CheckBox
        {
            Content = extension, IsChecked = Associations.IsEnabled(extension), Margin = new(0, 0, 0, 6)
        }).ToArray();
        foreach (var box in checkboxes)
            grid.Children.Add(box);
        if (dialog.ShowDialog() != true)
            return;
        Associations.Apply(checkboxes.Where(box => box.IsChecked == true).Select(box => (string)box.Content).ToArray());
        SetStatus(T("AssociationsUpdated"));
    });

    private void About(object sender, RoutedEventArgs e)
    {
        var dialog = new LauncherDialog(this, T("AboutApp"), 460, accept: null);
        dialog.Form.Children.Add(new TextBlock
        {
            Text = $"{App.DisplayName} {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}\n{T("WindowsLauncher")}",
            Style = (Style)FindResource("MutedText")
        });
        dialog.Form.Children.Add(new TextBlock
        {
            Text = "PxPlus IBM VGA 9x16 © VileR\nint10h.org/oldschool-pc-fonts/ · CC BY-SA 4.0",
            Style = (Style)FindResource("MutedText"), Margin = new(0, 10, 0, 0)
        });
        dialog.ShowDialog();
    }

    private LaunchCommand CurrentCommand()
    {
        var port = SelectedPort ?? throw new InvalidDataException(portName.Length == 0
            ? PortSelectionPrompt()
            : T("PortAliasMissing", portName));
        var iwad = SelectedIwad;
        if (iwad is null && iwadName.Length > 0)
            throw new InvalidDataException(T("IwadAliasMissing", iwadName));
        var profile = CaptureProfile();
        var format = Same(scannedIwad, iwad?.Path) ? numberedIwad
            : DoomFiles.Maps(iwad?.Path, [], CancellationToken.None).NumberedIwad;
        return LaunchCommand.Build(port, iwad, profile, AlwaysArguments.Text, format);
    }

    private void PreviewCommand(object sender, RoutedEventArgs e) => Run(() =>
    {
        var command = CurrentCommand();
        var dialog = new LauncherDialog(this, T("Command"), 650, accept: null);
        var text = new TextBox
        {
            Text = command.Display, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 78,
            MaxHeight = 250, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        text.SetResourceReference(TextBox.FontFamilyProperty, "CommandFont");
        dialog.Form.Children.Add(text);
        dialog.Form.Children.Add(new TextBlock
        {
            Text = $"{T("WorkingDirectory")}\n{command.WorkingDirectory}",
            Style = (Style)FindResource("MutedText"), Margin = new(0, 10, 0, 0)
        });
        dialog.AddButton(T("CopyCommand"), () => Run(() => Clipboard.SetText(command.Display)));
        dialog.ShowDialog();
    });

    private void Launch(object sender, RoutedEventArgs e) => Run(() => StartSelectedPort());

    private void StartSelectedPort(bool transparent = false)
    {
        var command = CurrentCommand();
        if (!File.Exists(command.Executable))
            throw new FileNotFoundException(T("PortFileMissing", command.Executable));
        if (SelectedIwad is { } iwad && !File.Exists(iwad.Path))
            throw new FileNotFoundException(T("IwadFileMissing", iwad.Path));
        var launched = mods.Where(mod => mod.Enabled).Select(mod => mod.Path).ToArray();
        if (launched.FirstOrDefault(path => !ModExists(path)) is { } missingMod)
            throw new FileNotFoundException(T("ModFileMissing", missingMod));
        command.Start();
        SetStatus(T("PortStarted", SelectedPort!.Name));
        if (stateReadable)
            Run(() => StateStore.RecordRecentMods(launched));
        if (transparent || CloseOnLaunch.IsChecked == true)
        {
            saveOnClose = !transparent;
            Close();
        }
    }

    private void SetReadyStatus()
    {
        var port = SelectedPort;
        var path = port?.Path;
        DosStatusPrompt.Text = path is { Length: >= 3 } && char.IsAsciiLetter(path[0]) && path[1] == ':' && Path.IsPathFullyQualified(path)
            ? $"{char.ToUpperInvariant(path[0])}:\\>" : ">";
        if (port is null)
            SetStatus(portName.Length == 0 ? PortSelectionPrompt() : T("PortAliasMissing", portName));
        else if (SelectedIwad is null && iwadName.Length > 0)
            SetStatus(T("IwadAliasMissing", iwadName));
        else
            SetStatus($"{port.Name}  /  {SelectedIwad?.Name ?? T("DefaultIwad")}");
    }

    private string PortSelectionPrompt() => T(PortsPanel.Entries.Count == 0 ? "NoPort" : "SelectPort");

    private void SetStatus(string text, bool error = false)
    {
        Status.Text = text;
        Status.ToolTip = text;
        Status.SetResourceReference(TextBlock.ForegroundProperty, error ? "Error" : "Muted");
    }

    private string[]? ChooseFiles(string title, string filter, string key, bool multiple = false, Window? owner = null)
    {
        var picker = new OpenFileDialog { Title = title, Filter = filter, Multiselect = multiple, InitialDirectory = PickerDirectory(key) };
        if (picker.ShowDialog(owner ?? this) != true)
            return null;
        pickerDirectories[key] = Path.GetDirectoryName(picker.FileName)!;
        return picker.FileNames;
    }

    private string? ChooseFolder(string title, string key)
    {
        var picker = new OpenFolderDialog { Title = title, InitialDirectory = PickerDirectory(key) };
        if (picker.ShowDialog(this) != true)
            return null;
        pickerDirectories[key] = picker.FolderName;
        return picker.FolderName;
    }

    private string? ChooseSave(string title, string filter, string extension, string key)
    {
        var picker = new SaveFileDialog { Title = title, Filter = filter, DefaultExt = extension, AddExtension = true, InitialDirectory = PickerDirectory(key) };
        if (picker.ShowDialog(this) != true)
            return null;
        pickerDirectories[key] = Path.GetDirectoryName(picker.FileName)!;
        return picker.FileName;
    }

    private string PickerDirectory(string key)
    {
        var previous = pickerDirectories.GetValueOrDefault(key);
        if (Directory.Exists(previous))
            return previous!;
        if (key is "iwad" or "mods")
        {
            var doom = Environment.GetEnvironmentVariable("DOOMWADDIR");
            if (Directory.Exists(doom))
                return doom!;
        }
        return "";
    }

    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.F5 && modifiers == ModifierKeys.None)
            Launch(this, e);
        else if (modifiers == ModifierKeys.Control && key == Key.O)
            OpenProfile(this, e);
        else if (modifiers == ModifierKeys.Control && key == Key.S)
            SaveProfile(this, e);
        else if (modifiers == ModifierKeys.Control && key == Key.D)
            AddModFiles(this, e);
        else if (ModsList.IsKeyboardFocusWithin && modifiers == ModifierKeys.None && key == Key.Delete)
            RemoveSelectedMods();
        else if (ModsList.IsKeyboardFocusWithin && modifiers == ModifierKeys.Alt && key is Key.Up or Key.Down)
            MoveSelectedMods(key == Key.Up ? -1 : 1);
        else
            return;
        e.Handled = true;
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception error) when (Recoverable(error)) { SetStatus(error.Message, true); }
    }

    private static bool Recoverable(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException
        or ArgumentException or InvalidOperationException or Win32Exception or SecurityException or DecoderFallbackException
        or System.Runtime.InteropServices.ExternalException;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel)
            return;
        if (stateReadable && saveOnClose)
        {
            try { StateStore.Save(CaptureSettings(persist: true)); }
            catch (Exception error) when (Recoverable(error))
            {
                if (MessageBox.Show(this, T("StorageWriteError", error.Message), App.DisplayName,
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
        }
        closing = true;
        updateCancellation.Cancel();
        mapScan?.Cancel();
        versionScans.Cancel();
    }
}
