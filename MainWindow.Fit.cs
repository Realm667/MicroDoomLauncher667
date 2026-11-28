using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace QZDL4;

public partial class MainWindow
{
    private const uint NearestMonitor = 2;
    private const uint MoveWithoutResizeOrActivation = 0x0015;
    private double baselineWidth;
    private double baselineHeight;
    private bool fitQueued;
    private nint fittedMonitor;

    private void ConfigureWindowFit()
    {
        baselineWidth = MinWidth;
        baselineHeight = MinHeight;
        Loaded += (_, _) => QueueWindowFit();
        SizeChanged += (_, _) => QueueWindowFit();
        DpiChanged += (_, _) => QueueWindowFit();
        LocationChanged += (_, _) => QueueWindowFit();
        StateChanged += (_, _) => QueueWindowFit();
    }

    private void ContentScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeightChange != 0 || e.ExtentWidthChange != 0 ||
            e.ViewportWidthChange != 0 || e.ViewportHeightChange != 0)
            QueueWindowFit();
    }

    private void QueueWindowFit()
    {
        if (fitQueued || !IsLoaded || closing)
            return;
        fitQueued = true;
        _ = Dispatcher.InvokeAsync(() =>
        {
            fitQueued = false;
            FitWindowToContent();
        }, DispatcherPriority.Loaded);
    }

    private void FitWindowToContent()
    {
        if (closing || WindowState == WindowState.Minimized ||
            PresentationSource.FromVisual(this) is not HwndSource { CompositionTarget: { } composition } source)
            return;
        var monitor = MonitorFromWindow(source.Handle, NearestMonitor);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info))
            return;

        var work = info.Work;
        var available = composition.TransformFromDevice.Transform(new Vector(work.Right - work.Left, work.Bottom - work.Top));
        var maximumWidth = Math.Max(1, Math.Floor(available.X));
        var maximumHeight = Math.Max(1, Math.Floor(available.Y));
        var requiredWidth = Math.Max(baselineWidth, LauncherThemes.MinimumWindowWidth);
        var requiredHeight = baselineHeight;
        if (TabHeadersScroll.IsVisible && TabHeadersScroll.ViewportWidth > 0)
            requiredWidth = Math.Max(requiredWidth, ActualWidth - TabHeadersScroll.ViewportWidth + TabStripContent.DesiredSize.Width);
        var page = StartView.IsVisible ? GameSetupScroll : SettingsView;
        if (page.IsVisible && page.ViewportHeight > 0 && page.Content is FrameworkElement controls)
            requiredHeight = Math.Max(requiredHeight, ActualHeight - page.ViewportHeight + controls.DesiredSize.Height);
        if (StartView.IsVisible)
            requiredHeight = Math.Max(requiredHeight, ListFitHeight(ModsList));
        else if (LibraryView.IsVisible)
            requiredHeight = Math.Max(requiredHeight, Math.Max(ListFitHeight(PortsPanel.EntryList), ListFitHeight(IwadsPanel.EntryList)));

        var width = Math.Clamp(ActualWidth, Math.Min(Math.Ceiling(requiredWidth), maximumWidth), maximumWidth);
        var height = Math.Clamp(ActualHeight, Math.Min(Math.Ceiling(requiredHeight), maximumHeight), maximumHeight);
        MinWidth = Math.Min(Math.Ceiling(requiredWidth), maximumWidth);
        MinHeight = Math.Min(Math.Ceiling(requiredHeight), maximumHeight);

        var monitorChanged = fittedMonitor != monitor;
        fittedMonitor = monitor;
        if (WindowState != WindowState.Normal)
            return;
        var widthChanged = Math.Abs(width - ActualWidth) > .25;
        var heightChanged = Math.Abs(height - ActualHeight) > .25;
        if (widthChanged)
            Width = width;
        if (heightChanged)
            Height = height;
        if ((monitorChanged || widthChanged || heightChanged) && GetWindowRect(source.Handle, out var window))
        {
            var size = composition.TransformToDevice.Transform(new Vector(width, height));
            var left = Math.Clamp(window.Left, work.Left, Math.Max(work.Left, work.Right - (int)Math.Ceiling(size.X)));
            var top = Math.Clamp(window.Top, work.Top, Math.Max(work.Top, work.Bottom - (int)Math.Ceiling(size.Y)));
            if (left != window.Left || top != window.Top)
                SetWindowPos(source.Handle, 0, left, top, 0, 0, MoveWithoutResizeOrActivation);
        }
    }

    private double ListFitHeight(ListBox list) =>
        list.HasItems && FindScrollViewer(list) is { ViewportHeight: > 0 } scroll
            ? ActualHeight - scroll.ViewportHeight + scroll.ExtentHeight
            : 0;

    private static ScrollViewer? FindScrollViewer(DependencyObject element)
    {
        if (element is ScrollViewer scroll)
            return scroll;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
            if (FindScrollViewer(VisualTreeHelper.GetChild(element, index)) is { } found)
                return found;
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Bounds, Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo information);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
