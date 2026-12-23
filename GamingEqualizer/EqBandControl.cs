namespace GamingEqualizer;

/// <summary>One band: gain label, drawn track, and frequency label. Used by the headphone and
/// microphone panels.</summary>
public sealed class EqBandControl : StackPanel
{
    private const double SliderH  = 180;
    private const double CenterY  = SliderH / 2.0;
    private const double MaxFillH = CenterY - 6;

    public static readonly string[] FrequencyLabels =
        { "32", "64", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };

    public Slider Slider { get; }

    private readonly TextBlock       _gainLabel;
    private readonly Rectangle       _fill;
    private readonly Ellipse         _thumb;
    private readonly SolidColorBrush _brush;   // shared by the label, fill and thumb

    public EqBandControl(int index, string tooltip, Action<float> onChanged)
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment   = VerticalAlignment.Center;
        ToolTip.SetTip(this, tooltip);

        _brush = new SolidColorBrush(ThemeColors.Band(index / 9.0));

        _gainLabel = new TextBlock
        {
            Text                = "0",
            Foreground          = _brush,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontSize            = 11,
            FontWeight          = FontWeight.SemiBold,
            Margin              = new Thickness(0, 0, 0, 4)
        };

        var track = new Rectangle
        {
            Width = 4, Height = SliderH, RadiusX = 2, RadiusY = 2,
            Fill  = new SolidColorBrush(Color.FromRgb(20, 20, 40))
        };
        var tick = new Rectangle
        {
            Width = 12, Height = 1,
            Fill  = new SolidColorBrush(Color.FromRgb(42, 42, 74))
        };
        _fill = new Rectangle
        {
            Width = 4, Height = 0, RadiusX = 2, RadiusY = 2,
            Fill  = _brush, Opacity = 0.9
        };
        _thumb = new Ellipse
        {
            Width = 13, Height = 13, StrokeThickness = 2,
            Fill   = new SolidColorBrush(Color.FromRgb(11, 11, 22)),
            Stroke = _brush
        };

        var canvas = new Canvas { Width = 32, Height = SliderH };
        void Place(Control c, double left, double top)
        {
            Canvas.SetLeft(c, left);
            Canvas.SetTop(c, top);
            canvas.Children.Add(c);
        }
        Place(track,  14,  0);
        Place(tick,   10,  CenterY);
        Place(_fill,  14,  CenterY);
        Place(_thumb, 9.5, CenterY - 6.5);

        // Transparent overlay slider — Opacity=0 keeps it invisible but still captures input
        Slider = new Slider
        {
            Orientation   = Orientation.Vertical,
            Minimum       = -12,
            Maximum       = 12,
            TickFrequency = 1,
            Width         = 32,
            Height        = SliderH,
            Opacity       = 0
        };
        Slider.ValueChanged += (_, _) => onChanged((float)Slider.Value);
        Slider.DoubleTapped += (_, _) => { Slider.Value = 0; };

        var overlay = new Grid { Width = 32, Height = SliderH };
        overlay.Children.Add(canvas);
        overlay.Children.Add(Slider);

        Children.Add(_gainLabel);
        Children.Add(overlay);
        Children.Add(new TextBlock
        {
            Text                = FrequencyLabels[index] + "Hz",
            Foreground          = new SolidColorBrush(Color.FromRgb(42, 42, 74)),
            HorizontalAlignment = HorizontalAlignment.Center,
            FontSize            = 10,
            Margin              = new Thickness(0, 4, 0, 0)
        });
    }

    /// <summary>Draws a gain without touching the slider's value.</summary>
    public void ShowGain(float gain)
    {
        _gainLabel.Text = MainWindow.FormatGain(gain);

        double fillH = Math.Max(2, Math.Abs(gain) / 12.0 * MaxFillH);
        _fill.Height = fillH;
        Canvas.SetTop(_fill,  gain >= 0 ? CenterY - fillH : CenterY);
        Canvas.SetTop(_thumb, CenterY - (gain / 12.0 * MaxFillH) - 6.5);
    }

    public void SetColor(Color color) => _brush.Color = color;
}
