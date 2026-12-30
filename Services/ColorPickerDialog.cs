using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Gta6Launcher.Services;

/// <summary>
/// Paleta de cores WPF (matiz + satura??o/valor + HEX) no mesmo visual do launcher.
/// Usada pela página Temas para escolher qualquer cor personalizada.
/// </summary>
public sealed class ColorPickerDialog : Window
{
    private readonly Grid _svArea;
    private readonly Border _hueBar;
    private readonly Border _preview;
    private readonly Border _svCursor;
    private readonly Border _hueCursor;
    private readonly TextBox _hexBox;
    private bool _updating;
    private double _hue;
    private double _sat = 1;
    private double _val = 1;

    public System.Windows.Media.Color SelectedColor { get; private set; }

    public ColorPickerDialog(System.Windows.Media.Color initial)
    {
        Title = "Paleta de cores";
        Width = 420;
        Height = 452;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Foreground = (Brush)Application.Current.Resources["TextBrush"];

        RgbToHsv(initial, out _hue, out _sat, out _val);
        SelectedColor = initial;

        var root = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x16, 0x1B)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2A, 0x2D, 0x36)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18)
        };

        var stack = new StackPanel();
        root.Child = stack;

        // cabeçalho arrastável
        var header = new Border { Height = 28, Margin = new Thickness(0, 0, 0, 10), Cursor = Cursors.SizeAll };
        var headerGrid = new Grid();
        header.Child = headerGrid;
        var title = new TextBlock
        {
            Text = "PALETA DE CORES",
            FontFamily = (FontFamily)Application.Current.Resources["NeonFont"],
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["TextBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };
        var closeBtn = new Button
        {
            Content = "\u00d7",
            Width = 26,
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = (Brush)Application.Current.Resources["MutedBrush"],
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand
        };
        closeBtn.Click += (_, _) => { DialogResult = false; Close(); };
        headerGrid.Children.Add(title);
        headerGrid.Children.Add(closeBtn);
        header.MouseLeftButtonDown += (_, e) => { try { DragMove(); } catch { } };
        stack.Children.Add(header);

        // ?rea satura??o/valor
        _svArea = new Grid { Height = 220, Margin = new Thickness(0, 0, 0, 12), Cursor = Cursors.Cross, ClipToBounds = true };
        var svBase = new Border { Background = new SolidColorBrush(HueToColor(_hue)) };
        var whiteLayer = new Rectangle
        {
            Fill = new LinearGradientBrush(Colors.White, Colors.Transparent, new Point(0, 0), new Point(1, 0))
        };
        var blackLayer = new Rectangle
        {
            Fill = new LinearGradientBrush(Colors.Transparent, Colors.Black, new Point(0, 0), new Point(0, 1))
        };
        _svCursor = new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(7),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false
        };
        _svArea.Children.Add(svBase);
        _svArea.Children.Add(whiteLayer);
        _svArea.Children.Add(blackLayer);
        _svArea.Children.Add(_svCursor);
        _svArea.MouseDown += SvPointer;
        _svArea.MouseMove += SvPointer;
        stack.Children.Add(_svArea);

        // barra de matiz
        _hueBar = new Border { Height = 20, CornerRadius = new CornerRadius(4), BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), Cursor = Cursors.Cross, ClipToBounds = true };
        var hueGradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        double[] stops = [0, 1.0 / 6, 2.0 / 6, 3.0 / 6, 4.0 / 6, 5.0 / 6, 1];
        System.Windows.Media.Color[] hueColors =
        [
            Colors.Red, Colors.Yellow, Colors.Lime, Colors.Cyan, Colors.Blue, Colors.Magenta, Colors.Red
        ];
        for (int i = 0; i < stops.Length; i++) hueGradient.GradientStops.Add(new GradientStop(hueColors[i], stops[i]));
        _hueBar.Background = hueGradient;
        _hueCursor = new Border
        {
            Width = 6,
            Height = 24,
            CornerRadius = new CornerRadius(3),
            Background = Brushes.White,
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        _hueBar.Child = _hueCursor;
        _hueBar.MouseDown += HuePointer;
        _hueBar.MouseMove += HuePointer;
        stack.Children.Add(_hueBar);

        // prévia + HEX
        var hexRow = new Grid { Margin = new Thickness(0, 14, 0, 14) };
        hexRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        hexRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _preview = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(8), BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1) };
        _hexBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["DarkTextBox"],
            Margin = new Thickness(10, 0, 0, 0),
            MaxLength = 9,
            VerticalContentAlignment = VerticalAlignment.Center,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI")
        };
        _hexBox.TextChanged += HexChanged;
        Grid.SetColumn(_preview, 0);
        Grid.SetColumn(_hexBox, 1);
        hexRow.Children.Add(_preview);
        hexRow.Children.Add(_hexBox);
        stack.Children.Add(hexRow);

        // botões
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button
        {
            Content = "Cancelar",
            Style = (Style)Application.Current.Resources["GhostButton"],
            Margin = new Thickness(0, 0, 8, 0)
        };
        cancel.Click += (_, _) => { DialogResult = false; Close(); };
        var ok = new Button
        {
            Content = "Selecionar cor",
            Style = (Style)Application.Current.Resources["PrimaryButton"],
            Padding = new Thickness(18, 0, 18, 0)
        };
        ok.Click += (_, _) => { DialogResult = true; Close(); };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        stack.Children.Add(buttons);

        Content = root;
        UpdateFromHsv();
    }

    private void SvPointer(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(_svArea);
        _sat = Math.Clamp(pos.X / Math.Max(1, _svArea.ActualWidth), 0, 1);
        _val = 1 - Math.Clamp(pos.Y / Math.Max(1, _svArea.ActualHeight), 0, 1);
        UpdateFromHsv();
    }

    private void HuePointer(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(_hueBar);
        _hue = Math.Clamp(pos.X / Math.Max(1, _hueBar.ActualWidth), 0, 1) * 360;
        if (_svArea.Children[0] is Border b)
            b.Background = new SolidColorBrush(HueToColor(_hue));
        UpdateFromHsv();
    }

    private void HexChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        var c = ThemeService.TryParseColor(_hexBox.Text);
        if (c == null) return;
        _updating = true;
        RgbToHsv(c.Value, out _hue, out _sat, out _val);
        if (_svArea.Children[0] is Border b)
            b.Background = new SolidColorBrush(HueToColor(_hue));
        UpdateFromHsv();
        _updating = false;
    }

    private void UpdateFromHsv()
    {
        SelectedColor = HsvToRgb(_hue, _sat, _val);
        var hex = ThemeService.ToHex(SelectedColor);
        _preview.Background = new SolidColorBrush(SelectedColor);
        if (!_updating)
        {
            _updating = true;
            _hexBox.Text = hex;
            _updating = false;
        }

        var x = _sat * Math.Max(1, _svArea.ActualWidth - 14);
        var y = (1 - _val) * Math.Max(1, _svArea.ActualHeight - 14);
        _svCursor.Margin = new Thickness(x, y, 0, 0);
        _hueCursor.Margin = new Thickness((_hue / 360.0) * Math.Max(1, _hueBar.ActualWidth - 6), 0, 0, 0);
    }

    private static System.Windows.Media.Color HueToColor(double h)
    {
        return HsvToRgb(h, 1, 1);
    }

    private static System.Windows.Media.Color HsvToRgb(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        double m = v - c;
        double r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }
        return System.Windows.Media.Color.FromRgb(
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }

    private static void RgbToHsv(System.Windows.Media.Color c, out double h, out double s, out double v)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double d = max - min;
        v = max;
        s = max == 0 ? 0 : d / max;
        if (d == 0) { h = 0; return; }
        if (max == r) h = 60 * (((g - b) / d) % 6);
        else if (max == g) h = 60 * ((b - r) / d + 2);
        else h = 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
    }
}
