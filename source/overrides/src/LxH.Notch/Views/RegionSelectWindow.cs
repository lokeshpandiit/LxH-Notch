using DrawingRectangle = System.Drawing.Rectangle;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

internal sealed class RegionSelectWindow : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PhysicalPoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetPhysicalCursorPos(out PhysicalPoint point);

    private readonly Canvas _canvas = new();
    private readonly System.Windows.Shapes.Rectangle _selection = new()
    {
        Stroke = Brushes.White,
        StrokeThickness = 1.5,
        Fill = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
        Visibility = Visibility.Collapsed
    };
    private Point _start;
    private Point _startPixels;
    private bool _selecting;

    public DrawingRectangle? SelectedPixels { get; private set; }

    public RegionSelectWindow()
    {
        Title = "Select screenshot area";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(112, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = Math.Max(1, SystemParameters.VirtualScreenWidth);
        Height = Math.Max(1, SystemParameters.VirtualScreenHeight);
        Cursor = Cursors.Cross;

        _canvas.Children.Add(_selection);
        Content = _canvas;
        MouseLeftButtonDown += BeginSelection;
        MouseMove += UpdateSelection;
        MouseLeftButtonUp += EndSelection;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { DialogResult = false; Close(); } };
        MouseRightButtonDown += (_, _) => { DialogResult = false; Close(); };
    }

    private void BeginSelection(object sender, MouseButtonEventArgs e)
    {
        _start = e.GetPosition(this);
        _startPixels = GetPhysicalScreenPosition(_start);
        _selecting = true;
        _selection.Visibility = Visibility.Visible;
        _selection.Width = 0;
        _selection.Height = 0;
        Canvas.SetLeft(_selection, _start.X);
        Canvas.SetTop(_selection, _start.Y);
        CaptureMouse();
        e.Handled = true;
    }

    private void UpdateSelection(object sender, MouseEventArgs e)
    {
        if (!_selecting) return;
        var current = e.GetPosition(this);
        var left = Math.Min(_start.X, current.X);
        var top = Math.Min(_start.Y, current.Y);
        _selection.Width = Math.Abs(current.X - _start.X);
        _selection.Height = Math.Abs(current.Y - _start.Y);
        Canvas.SetLeft(_selection, left);
        Canvas.SetTop(_selection, top);
    }

    private void EndSelection(object sender, MouseButtonEventArgs e)
    {
        if (!_selecting) return;
        _selecting = false;
        ReleaseMouseCapture();

        var current = e.GetPosition(this);
        var visualWidth = Math.Abs(current.X - _start.X);
        var visualHeight = Math.Abs(current.Y - _start.Y);
        if (visualWidth < 4 || visualHeight < 4)
        {
            DialogResult = false;
            Close();
            return;
        }

        // Use Win32's physical cursor coordinates for both endpoints. This avoids
        // converting one virtual-desktop DIP rectangle with only the primary
        // monitor's scale factor when the selection crosses mixed-DPI monitors.
        var endPixels = GetPhysicalScreenPosition(current);
        var pixelLeft = (int)Math.Round(Math.Min(_startPixels.X, endPixels.X));
        var pixelTop = (int)Math.Round(Math.Min(_startPixels.Y, endPixels.Y));
        var pixelWidth = (int)Math.Round(Math.Abs(endPixels.X - _startPixels.X));
        var pixelHeight = (int)Math.Round(Math.Abs(endPixels.Y - _startPixels.Y));

        if (pixelWidth < 2 || pixelHeight < 2)
        {
            DialogResult = false;
            Close();
            return;
        }

        var region = new DrawingRectangle(pixelLeft, pixelTop, pixelWidth, pixelHeight);
        if (!ScreenshotCaptureService.GetVirtualScreenBounds().Contains(region))
        {
            DialogResult = false;
            Close();
            return;
        }

        SelectedPixels = region;
        DialogResult = true;
        Close();
    }

    private Point GetPhysicalScreenPosition(Point fallbackLocalPoint)
    {
        if (GetPhysicalCursorPos(out var physical))
            return new Point(physical.X, physical.Y);

        var fallback = PointToScreen(fallbackLocalPoint);
        return new Point(Math.Round(fallback.X), Math.Round(fallback.Y));
    }
}
