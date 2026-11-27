using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace QZDL4;

public partial class LibraryPanel : UserControl
{
    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(nameof(Header), typeof(string), typeof(LibraryPanel));
    public static readonly DependencyProperty AddLabelProperty = DependencyProperty.Register(nameof(AddLabel), typeof(string), typeof(LibraryPanel));
    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(nameof(EmptyText), typeof(string), typeof(LibraryPanel));

    public string Header { get => (string)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
    public string AddLabel { get => (string)GetValue(AddLabelProperty); set => SetValue(AddLabelProperty, value); }
    public string EmptyText { get => (string)GetValue(EmptyTextProperty); set => SetValue(EmptyTextProperty, value); }

    public ObservableCollection<LibraryEntry> Entries { get; } = [];
    internal ListBox EntryList => List;
    internal Action? AddRequested { get; set; }
    internal Action? DiscoverRequested { get; set; }
    internal Action<string[]>? FilesDropped { get; set; }
    internal Action<LibraryEntry>? EditRequested { get; set; }

    public LibraryPanel()
    {
        InitializeComponent();
        List.ItemsSource = Entries;
        Entries.CollectionChanged += (_, _) => UpdateButtons();
        UpdateButtons();
    }

    internal void Select(LibraryEntry entry)
    {
        List.SelectedItem = entry;
        List.ScrollIntoView(entry);
    }

    private void Add(object sender, RoutedEventArgs e) => AddRequested?.Invoke();
    private void Discover(object sender, RoutedEventArgs e) => DiscoverRequested?.Invoke();
    private void SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();
    private void OnDragOver(object sender, DragEventArgs e) => MainWindow.SetFileDropEffect(e);

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            FilesDropped?.Invoke(paths);
        e.Handled = true;
    }

    private void Edit(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is LibraryEntry entry)
            EditRequested?.Invoke(entry);
    }

    private void Remove(object sender, RoutedEventArgs e)
    {
        var index = List.SelectedIndex;
        if (index < 0)
            return;
        Entries.RemoveAt(index);
        List.SelectedIndex = Math.Min(index, Entries.Count - 1);
    }

    private void MoveUp(object sender, RoutedEventArgs e) => Move(-1);
    private void MoveDown(object sender, RoutedEventArgs e) => Move(1);

    private void Move(int direction)
    {
        var index = List.SelectedIndex;
        var destination = index + direction;
        if (index < 0 || destination < 0 || destination >= Entries.Count)
            return;
        Entries.Move(index, destination);
        List.SelectedIndex = destination;
    }

    private void UpdateButtons()
    {
        Empty.Visibility = Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EditButton.IsEnabled = RemoveButton.IsEnabled = List.SelectedIndex >= 0;
        Up.IsEnabled = List.SelectedIndex > 0;
        Down.IsEnabled = List.SelectedIndex >= 0 && List.SelectedIndex < Entries.Count - 1;
    }
}
