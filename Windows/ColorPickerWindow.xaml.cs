using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FlpExtractor.Services;

namespace FlpExtractor.Windows;

public partial class ColorPickerWindow : Window
{
    private readonly Color _defaultColor;
    private bool _ready;
    private bool _syncingHex;
    private double _hue;
    private double _saturation;
    private double _value;
    public Color SelectedColor { get; private set; }

    public ColorPickerWindow(string title, Color initialColor, Color defaultColor)
    {
        InitializeComponent();
        _defaultColor = defaultColor;
        _ready = true;
        Heading.Text = title;
        HexBox.Text = initialColor.ToString();
        ColorField.SizeChanged += (_, _) => UpdatePickerVisuals();
        HueField.SizeChanged += (_, _) => UpdatePickerVisuals();
        UpdatePreview();
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e) => UpdatePreview();

    private void ColorField_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        ColorField.CaptureMouse();
        UpdateSaturationValue(e.GetPosition(ColorField));
    }

    private void ColorField_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (ColorField.IsMouseCaptured && e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            UpdateSaturationValue(e.GetPosition(ColorField));
    }

    private void HueField_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        HueField.CaptureMouse();
        UpdateHue(e.GetPosition(HueField));
    }

    private void HueField_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (HueField.IsMouseCaptured && e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            UpdateHue(e.GetPosition(HueField));
    }

    private void Picker_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        ColorField.ReleaseMouseCapture();
        HueField.ReleaseMouseCapture();
    }

    private void UpdateSaturationValue(System.Windows.Point point)
    {
        if (ColorField.ActualWidth <= 0 || ColorField.ActualHeight <= 0) return;
        _saturation = Math.Clamp(point.X / ColorField.ActualWidth, 0, 1);
        _value = 1 - Math.Clamp(point.Y / ColorField.ActualHeight, 0, 1);
        UpdateColorFromPicker();
    }

    private void UpdateHue(System.Windows.Point point)
    {
        if (HueField.ActualWidth <= 0) return;
        _hue = Math.Clamp(point.X / HueField.ActualWidth, 0, 1) * 360;
        if (_hue >= 360) _hue = 359.999;
        UpdateColorFromPicker();
    }

    private void UpdateColorFromPicker()
    {
        Color color = HsvToColor(_hue, _saturation, _value);
        _syncingHex = true;
        HexBox.Text = color.ToString();
        _syncingHex = false;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (!_ready) return;

        bool valid = AppearanceSettings.TryParseColor(HexBox.Text, out Color color);
        ApplyButton.IsEnabled = valid;
        HexBox.BorderBrush = valid
            ? (Brush)FindResource("BorderBrushRes")
            : (Brush)FindResource("DangerBrush");
        if (valid)
        {
            ColorPreview.Background = new SolidColorBrush(color);
            if (!_syncingHex)
            {
                RgbToHsv(color, out double hue, out _saturation, out _value);
                if (_saturation > 0) _hue = hue;
                UpdatePickerVisuals();
            }
        }
    }

    private void UpdatePickerVisuals()
    {
        if (!_ready) return;

        HueLayer.Width = ColorField.ActualWidth;
        HueLayer.Height = ColorField.ActualHeight;
        if (ColorField.Children.Count >= 3)
        {
            for (int i = 1; i <= 2; i++)
            {
                if (ColorField.Children[i] is System.Windows.Shapes.Rectangle layer)
                {
                    layer.Width = ColorField.ActualWidth;
                    layer.Height = ColorField.ActualHeight;
                }
            }
        }
        if (HueField.Children.Count > 0 && HueField.Children[0] is System.Windows.Shapes.Rectangle hueSpectrum)
        {
            hueSpectrum.Width = HueField.ActualWidth;
            hueSpectrum.Height = HueField.ActualHeight;
        }

        HueLayer.Fill = new SolidColorBrush(HsvToColor(_hue, 1, 1));
        Canvas.SetLeft(FieldMarker, _saturation * ColorField.ActualWidth - FieldMarker.Width / 2);
        Canvas.SetTop(FieldMarker, (1 - _value) * ColorField.ActualHeight - FieldMarker.Height / 2);
        HueMarker.Height = HueField.ActualHeight;
        Canvas.SetLeft(HueMarker, _hue / 360 * HueField.ActualWidth - HueMarker.Width / 2);
    }

    private static void RgbToHsv(Color color, out double hue, out double saturation, out double value)
    {
        double red = color.R / 255d;
        double green = color.G / 255d;
        double blue = color.B / 255d;
        double max = Math.Max(red, Math.Max(green, blue));
        double min = Math.Min(red, Math.Min(green, blue));
        double delta = max - min;

        if (delta == 0) hue = 0;
        else if (max == red) hue = 60 * (((green - blue) / delta) % 6);
        else if (max == green) hue = 60 * ((blue - red) / delta + 2);
        else hue = 60 * ((red - green) / delta + 4);

        if (hue < 0) hue += 360;
        saturation = max == 0 ? 0 : delta / max;
        value = max;
    }

    private static Color HsvToColor(double hue, double saturation, double value)
    {
        double chroma = value * saturation;
        double x = chroma * (1 - Math.Abs((hue / 60 % 2) - 1));
        double match = value - chroma;
        (double red, double green, double blue) = hue switch
        {
            < 60 => (chroma, x, 0d),
            < 120 => (x, chroma, 0d),
            < 180 => (0d, chroma, x),
            < 240 => (0d, x, chroma),
            < 300 => (x, 0d, chroma),
            _ => (chroma, 0d, x)
        };

        return Color.FromRgb(
            (byte)Math.Round((red + match) * 255),
            (byte)Math.Round((green + match) * 255),
            (byte)Math.Round((blue + match) * 255));
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (!AppearanceSettings.TryParseColor(HexBox.Text, out Color color)) return;
        SelectedColor = color;
        DialogResult = true;
    }

    private void ResetToDefault_Click(object sender, RoutedEventArgs e)
    {
        HexBox.Text = _defaultColor.ToString();
    }
}