using DrawingRectangle = System.Drawing.Rectangle;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Controls;

namespace LxH.Notch.Views;

internal sealed class RegionSelectWindow : Window
{
    private readonly Canvas _canvas = new();
    private readonly System.Windows.Shapes.Rectangle _selection = new()
    {
        Stroke = Brushes.White,
        StrokeThickness = 1.5,
        Fill = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
        Visibility = Visibility.Collapsed
    };
    private Point _start;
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
        var width = Math.Abs(current.X - _start.X);
        var height = Math.Abs(current.Y - _start.Y);
        if (width < 4 || height < 4)
        {
            DialogResult = false;
            Close();
            return;
        }

        // Convert each endpoint independently into physical desktop pixels. This
        // respects negative virtual-screen origins and the active window DPI better
        // than multiplying a virtual coordinate by one monitor's scale factor.
        var startPixels = PointToScreen(_start);
        var endPixels = PointToScreen(current);
        var pixelLeft = (int)Math.Round(Math.Min(startPixels.X, endPixels.X));
        var pixelTop = (int)Math.Round(Math.Min(startPixels.Y, endPixels.Y));
        var pixelWidth = (int)Math.Round(Math.Abs(endPixels.X - startPixels.X));
        var pixelHeight = (int)Math.Round(Math.Abs(endPixels.Y - startPixels.Y));

        if (pixelWidth < 2 || pixelHeight < 2)
        {
            DialogResult = false;
            Close();
            return;
        }

        SelectedPixels = new DrawingRectangle(pixelLeft, pixelTop, pixelWidth, pixelHeight);
        DialogResult = true;
        Close();
    }
}
