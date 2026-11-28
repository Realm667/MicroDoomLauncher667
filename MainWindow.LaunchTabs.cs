using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using static QZDL4.Localization;

namespace QZDL4;

public partial class MainWindow
{
    private void NewLaunchTab(object sender, RoutedEventArgs e)
    {
        var suggestion = NextTabName();
        if (PromptForTabName("NewLaunchTab", suggestion) is { } name)
            AddLaunchTab(name.Length == 0 ? suggestion : name, new());
    }

    private string NextTabName()
    {
        var names = LaunchTabs.Items.OfType<TabItem>().Select(tab => (string)tab.Header)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; ; index++)
        {
            var name = T("DefaultTabName", index);
            if (!names.Contains(name))
                return name;
        }
    }

    private string? PromptForTabName(string title, string current)
    {
        var dialog = new LauncherDialog(this, T(title), 375);
        var name = dialog.Field(T("TabName"), current);
        name.MaxLength = 80;
        dialog.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        return dialog.ShowDialog() == true ? name.Text.Trim() : null;
    }

    private TabItem CreateTab(string name, LaunchProfile profile)
    {
        var tab = new TabItem { Header = name, Tag = profile };
        var menu = new ContextMenu();
        var rename = new MenuItem();
        rename.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Loc.RenameLaunchTab");
        rename.Click += (_, _) =>
        {
            var current = (string)tab.Header;
            if (PromptForTabName("RenameLaunchTab", current) is { Length: > 0 } renamed)
            {
                tab.Header = renamed;
                AutomationProperties.SetName(tab, renamed);
            }
        };
        var close = new MenuItem();
        close.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Loc.CloseLaunchTab");
        close.Click += (_, _) => CloseTab(tab);
        menu.Items.Add(rename);
        menu.Items.Add(close);
        tab.ContextMenu = menu;
        AutomationProperties.SetName(tab, name);
        return tab;
    }

    private void AddLaunchTab(string name, LaunchProfile profile)
    {
        var tab = CreateTab(name, profile);
        LaunchTabs.Items.Add(tab);
        LaunchTabs.SelectedItem = tab;
    }

    private void LaunchTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || e.Source != LaunchTabs || LaunchTabs.SelectedItem is not TabItem selected)
            return;
        if (e.RemovedItems.OfType<TabItem>().FirstOrDefault() is { } previous)
            previous.Tag = CaptureProfile();
        ActivateTab(selected);
    }

    private void ActivateTab(TabItem tab)
    {
        ApplyProfile((LaunchProfile)tab.Tag);
        SetReadyStatus();
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (LaunchTabs.SelectedItem != tab)
                return;
            tab.BringIntoView();
            if (LaunchTabs.SelectedIndex == LaunchTabs.Items.Count - 1)
                NewTabButton.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    private void CloseLaunchTab(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && ItemsControl.ContainerFromElement(LaunchTabs, button) is TabItem tab)
            CloseTab(tab);
    }

    private void CloseTab(TabItem tab)
    {
        var index = LaunchTabs.Items.IndexOf(tab);
        if (index < 0)
            return;
        if (LaunchTabs.SelectedItem != tab)
        {
            LaunchTabs.Items.RemoveAt(index);
            return;
        }

        updating = true;
        LaunchTabs.Items.RemoveAt(index);
        if (LaunchTabs.Items.Count == 0)
            LaunchTabs.Items.Add(CreateTab(T("DefaultTabName", 1), new()));
        LaunchTabs.SelectedIndex = Math.Min(index, LaunchTabs.Items.Count - 1);
        updating = false;
        ActivateTab((TabItem)LaunchTabs.SelectedItem);
    }

    private void RestoreTabs(LauncherState state)
    {
        var legacy = state.Profile;
        if (state.Tabs is null && legacy.PortName.Length == 0 && state.Ports.FirstOrDefault() is { } first)
            legacy = legacy with { PortName = first.Name };
        var tabs = state.Tabs is { Count: > 0 } ? state.Tabs : [new(T("DefaultTabName", 1), legacy)];
        LaunchTabs.Items.Clear();
        foreach (var tab in tabs)
            LaunchTabs.Items.Add(CreateTab(tab.Name, tab.Profile));
        LaunchTabs.SelectedIndex = Math.Clamp(state.ActiveTab, 0, tabs.Count - 1);
    }

    private List<LaunchTab> CaptureTabs(LaunchProfile active, bool keepMods) =>
        LaunchTabs.Items.OfType<TabItem>().Select(tab =>
        {
            var profile = tab == LaunchTabs.SelectedItem ? active : (LaunchProfile)tab.Tag;
            return new LaunchTab((string)tab.Header, keepMods ? profile : profile with { Mods = [] });
        }).ToList();

    private void UpdateTabAliases(bool ports, string oldName, string newName)
    {
        if (ports && Same(portName, oldName))
            portName = newName;
        if (!ports && Same(iwadName, oldName))
            iwadName = newName;

        foreach (var tab in LaunchTabs.Items.OfType<TabItem>())
        {
            if (tab == LaunchTabs.SelectedItem || tab.Tag is not LaunchProfile profile)
                continue;
            if (ports && Same(profile.PortName, oldName))
                tab.Tag = profile with { PortName = newName };
            if (!ports && Same(profile.IwadName, oldName))
                tab.Tag = profile with { IwadName = newName };
        }
    }
}
