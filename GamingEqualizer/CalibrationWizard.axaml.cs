using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace GamingEqualizer;

public partial class CalibrationWizard : Window
{
    private static readonly int[] CalFrequencies = { 125, 250, 500, 1000, 2000, 4000, 8000 };
    private static readonly int[] CalBandIndices = { 2, 3, 4, 5, 6, 7, 8 };
    private const int   FreqCount    = 7;
    private const float ReferenceDb  = -20f;
    private const float StartDb      = -30f;

    // Quietest level a healthy ear hears at each frequency (ISO 226, dB SPL). Everyone needs
    // more level at 125 Hz than at 4 kHz; without subtracting this, normal hearing would look
    // like a loss in the bass.
    private static readonly float[] NormalThresholds = { 22.1f, 11.4f, 4.4f, 2.4f, -1.3f, -5.4f, 12.6f };

    // What the Next button does. One handler that looks at this, rather than swapping handlers:
    // the XAML-attached one was never removed, so Apply also ran the "record a threshold" step
    // and overwrote the right ear's 125 Hz result.
    private enum Mode { Test, Results, Retest }
    private Mode _mode = Mode.Test;

    // Phase -1 = reference step, 0 = left ear, 1 = right ear
    private int _phase = -1;
    private int _step  = 0;

    private readonly float[] _leftThresholds  = new float[FreqCount];
    private readonly float[] _rightThresholds = new float[FreqCount];

    private int _retestStep  = 0;
    private int _retestPhase = 0;

    private WaveOutEvent?    _waveOut;
    private SignalGenerator? _signalGen;

    public float[]? ResultGainsLeft  { get; private set; }
    public float[]? ResultGainsRight { get; private set; }
    public float[]? ResultGains      { get; private set; }

    public CalibrationWizard(AppSettings settings)
    {
        InitializeComponent();
        ThresholdSlider.ValueChanged += ThresholdSlider_ValueChanged;
        UpdateStep();
    }

    private void UpdateStep()
    {
        if (_phase == -1)
        {
            ShowReferenceStep();
            return;
        }

        bool finished = _phase >= 2;
        if (finished) { ShowResults(); return; }

        bool isLeft    = _phase == 0;
        int  localStep = _step;
        int  totalStep = _phase * FreqCount + localStep + 1;
        int  totalSteps = FreqCount * 2;

        StepTitle.Text    = "Calibration Wizard";
        StepSubtitle.Text = $"{(isLeft ? "Left" : "Right")} ear — Step {totalStep} of {totalSteps}";

        InstructionText.Text = isLeft
            ? "A tone will play in your LEFT ear only.\nDrag the slider until you can just barely hear it, then click Next."
            : "A tone will play in your RIGHT ear only.\nDrag the slider until you can just barely hear it, then click Next.";

        FrequencyLabel.Text      = $"{CalFrequencies[localStep]} Hz";
        ThresholdSlider.Value    = StartDb;
        ThresholdValueLabel.Text = $"{StartDb:F0} dB";

        bool isLastOverall = (_phase == 1 && localStep == FreqCount - 1);
        NextButton.Content = isLastOverall ? "Finish" : "Next →";

        ThresholdSlider.IsVisible     = true;
        ThresholdValueLabel.IsVisible = true;
        LeftEarPill.IsVisible         = true;
        RightEarPill.IsVisible        = true;

        UpdateEarPills(isLeft);
        PlayTone(CalFrequencies[localStep], isLeft ? -1f : 1f);
    }

    private void ShowReferenceStep()
    {
        StepTitle.Text    = "Set Your Volume";
        StepSubtitle.Text = "Step 0 of 14 — Reference level";

        InstructionText.Text =
            "A reference tone is playing through both ears at a fixed level.\n\n" +
            "Adjust your system volume until the tone is clear and comfortable — " +
            "not too loud, not too quiet. Keep this volume for the entire calibration.\n\n" +
            "Click Next when you're ready.";

        FrequencyLabel.Text = "1000 Hz  ·  Reference";
        NextButton.Content  = "Next →";

        ThresholdSlider.IsVisible     = false;
        ThresholdValueLabel.IsVisible = false;
        LeftEarPill.IsVisible         = false;
        RightEarPill.IsVisible        = false;

        PlayReferenceTone();
    }

    private void PlayReferenceTone()
    {
        StopTone();
        try
        {
            _signalGen = new SignalGenerator(44100, 1)
            {
                Gain      = Math.Pow(10, ReferenceDb / 20.0),
                Frequency = 1000,
                Type      = SignalGeneratorType.Sin
            };
            var panned = new PanningSampleProvider(_signalGen) { Pan = 0f };
            _waveOut = new WaveOutEvent { DesiredLatency = 50 };
            _waveOut.Init(panned);
            _waveOut.Play();
            ErrorBanner.IsVisible = false;
        }
        catch (Exception ex)
        {
            StopTone();
            ErrorText.Text        = $"Audio device error: {ex.Message}. Calibration cancelled.";
            ErrorBanner.IsVisible = true;
            NextButton.IsEnabled  = false;
        }
    }

    private void UpdateEarPills(bool leftActive)
    {
        var activeBg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint   = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.FromRgb(0x7c, 0x3a, 0xed), 0),
                new GradientStop(Color.FromRgb(0xa8, 0x55, 0xf7), 1)
            }
        };
        var inactiveBg     = new SolidColorBrush(Color.FromRgb(0x1a, 0x1a, 0x2e));
        var inactiveBorder = new SolidColorBrush(Color.FromRgb(0x25, 0x25, 0x38));
        var dimFg          = new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x5a));

        if (leftActive)
        {
            LeftEarPill.Background    = activeBg;
            LeftEarPill.BorderBrush   = null;
            LeftEarPill.BorderThickness = new Thickness(0);
            LeftEarLabel.Foreground   = Brushes.White;

            RightEarPill.Background      = inactiveBg;
            RightEarPill.BorderBrush     = inactiveBorder;
            RightEarPill.BorderThickness  = new Thickness(1);
            RightEarLabel.Foreground     = dimFg;
        }
        else
        {
            RightEarPill.Background      = activeBg;
            RightEarPill.BorderBrush     = null;
            RightEarPill.BorderThickness  = new Thickness(0);
            RightEarLabel.Foreground     = Brushes.White;

            LeftEarPill.Background    = inactiveBg;
            LeftEarPill.BorderBrush   = inactiveBorder;
            LeftEarPill.BorderThickness = new Thickness(1);
            LeftEarLabel.Foreground   = dimFg;
        }
    }

    private void PlayTone(int frequency, float pan)
    {
        StopTone();
        try
        {
            _signalGen = new SignalGenerator(44100, 1)
            {
                Gain      = Math.Pow(10, ThresholdSlider.Value / 20.0),   // match what the slider shows
                Frequency = frequency,
                Type      = SignalGeneratorType.Sin
            };
            var panned = new PanningSampleProvider(_signalGen) { Pan = pan };
            _waveOut = new WaveOutEvent { DesiredLatency = 50 };
            _waveOut.Init(panned);
            _waveOut.Play();
            ErrorBanner.IsVisible = false;
        }
        catch (Exception ex)
        {
            StopTone();
            ErrorText.Text        = $"Audio device error: {ex.Message}. Calibration cancelled.";
            ErrorBanner.IsVisible = true;
            NextButton.IsEnabled  = false;
        }
    }

    private void StopTone()
    {
        _waveOut?.Stop();
        _waveOut?.Dispose();
        _waveOut   = null;
        _signalGen = null;
    }

    private void ThresholdSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        ThresholdValueLabel.Text = $"{ThresholdSlider.Value:F0} dB";
        if (_signalGen != null)
            _signalGen.Gain = Math.Pow(10, ThresholdSlider.Value / 20.0);
    }

    private void NextButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_mode == Mode.Results) { Close(true); return; }
        if (_mode == Mode.Retest)  { FinishRetest(); return; }

        if (_phase == -1)
        {
            _phase = 0;
            UpdateStep();
            return;
        }

        float val = (float)ThresholdSlider.Value;
        if (_phase == 0) _leftThresholds[_step]  = val;
        else             _rightThresholds[_step] = val;

        _step++;
        if (_step >= FreqCount)
        {
            _step = 0;
            _phase++;
        }
        UpdateStep();
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        // During a re-test, Cancel returns to results screen
        if (_mode == Mode.Retest)
        {
            ShowResults();
            return;
        }

        StopTone();
        Close(false);
    }

    private void ShowResults()
    {
        StopTone();

        (ResultGainsLeft, ResultGainsRight) =
            ComputeGains(_leftThresholds, _rightThresholds, (float)ThresholdSlider.Minimum);

        ResultGains = new float[10];
        for (int i = 0; i < 10; i++)
            ResultGains[i] = (ResultGainsLeft[i] + ResultGainsRight[i]) / 2f;

        StepTitle.Text    = "Calibration Complete";
        StepSubtitle.Text = "Review your results below. Re-test any band you want to redo.";

        LeftEarPill.IsVisible     = false;
        RightEarPill.IsVisible    = false;
        WizardPanel.IsVisible     = false;
        ResultsPanel.IsVisible    = true;

        BuildResultsGrid();

        NextButton.Content = "Apply";
        _mode = Mode.Results;
    }

    private void BuildResultsGrid()
    {
        ResultsStack.Children.Clear();

        // Header
        var header = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });

        void AddHeader(string text, int col)
        {
            var tb = new TextBlock
            {
                Text       = text,
                FontSize   = 10,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#2a2a44")),
                HorizontalAlignment = col == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Center
            };
            Grid.SetColumn(tb, col);
            header.Children.Add(tb);
        }
        AddHeader("FREQ", 0); AddHeader("LEFT", 1); AddHeader("", 2); AddHeader("RIGHT", 3); AddHeader("", 4);
        ResultsStack.Children.Add(header);

        for (int i = 0; i < FreqCount; i++)
        {
            int capturedI = i;
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });

            var freqLabel = new TextBlock
            {
                Text       = $"{CalFrequencies[i]} Hz",
                FontSize   = 13,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#7c3aed")),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(freqLabel, 0); row.Children.Add(freqLabel);

            var leftVal = new TextBlock
            {
                Text       = $"{_leftThresholds[i]:F0} dB",
                FontSize   = 12,
                Foreground = new SolidColorBrush(Color.Parse("#c4c4d0")),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center
            };
            Grid.SetColumn(leftVal, 1); row.Children.Add(leftVal);

            var retestL = new Button
            {
                Content             = "↻ L",
                FontSize            = 11,
                Padding             = new Thickness(6, 3, 6, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center
            };
            retestL.Click += (_, _) => StartRetest(capturedI, isLeft: true);
            Grid.SetColumn(retestL, 2); row.Children.Add(retestL);

            var rightVal = new TextBlock
            {
                Text       = $"{_rightThresholds[i]:F0} dB",
                FontSize   = 12,
                Foreground = new SolidColorBrush(Color.Parse("#c4c4d0")),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center
            };
            Grid.SetColumn(rightVal, 3); row.Children.Add(rightVal);

            var retestR = new Button
            {
                Content             = "↻ R",
                FontSize            = 11,
                Padding             = new Thickness(6, 3, 6, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center
            };
            retestR.Click += (_, _) => StartRetest(capturedI, isLeft: false);
            Grid.SetColumn(retestR, 4); row.Children.Add(retestR);

            ResultsStack.Children.Add(row);
        }
    }

    private void StartRetest(int freqIndex, bool isLeft)
    {
        _retestStep  = freqIndex;
        _retestPhase = isLeft ? 0 : 1;

        ResultsPanel.IsVisible = false;
        WizardPanel.IsVisible  = true;
        LeftEarPill.IsVisible  = true;
        RightEarPill.IsVisible = true;

        StepTitle.Text    = "Re-test";
        StepSubtitle.Text = $"{(isLeft ? "Left" : "Right")} ear — {CalFrequencies[freqIndex]} Hz";
        InstructionText.Text = isLeft
            ? "A tone will play in your LEFT ear only.\nDrag the slider until you can just barely hear it, then click Done."
            : "A tone will play in your RIGHT ear only.\nDrag the slider until you can just barely hear it, then click Done.";

        FrequencyLabel.Text      = $"{CalFrequencies[freqIndex]} Hz";
        ThresholdSlider.Value    = isLeft ? _leftThresholds[freqIndex] : _rightThresholds[freqIndex];
        ThresholdValueLabel.Text = $"{ThresholdSlider.Value:F0} dB";

        ThresholdSlider.IsVisible     = true;
        ThresholdValueLabel.IsVisible = true;
        UpdateEarPills(isLeft);
        PlayTone(CalFrequencies[freqIndex], isLeft ? -1f : 1f);

        NextButton.Content = "Done";
        _mode = Mode.Retest;
    }

    private void FinishRetest()
    {
        float val = (float)ThresholdSlider.Value;
        if (_retestPhase == 0) _leftThresholds[_retestStep]  = val;
        else                   _rightThresholds[_retestStep] = val;

        ShowResults();
    }

    /// <summary>
    /// Turns thresholds into EQ gains: a frequency the listener needs louder than normal,
    /// compared with the rest of their own hearing, is boosted, and one they hear unusually
    /// well is cut. Both ears share one baseline so a weaker ear is actually lifted.
    ///
    /// A threshold at the slider's minimum only says "at least this good", so it gets no gain.
    /// </summary>
    internal static (float[] Left, float[] Right) ComputeGains(float[] left, float[] right, float minimumDb)
    {
        float? Loss(float threshold, int i) =>
            threshold <= minimumDb + 0.5f ? null : threshold - NormalThresholds[i];

        var losses = left.Select(Loss).Concat(right.Select(Loss))
            .Where(l => l.HasValue).Select(l => l!.Value).OrderBy(l => l).ToArray();
        float baseline = losses.Length == 0
            ? 0f
            : (losses[(losses.Length - 1) / 2] + losses[losses.Length / 2]) / 2f;

        float[] Gains(float[] thresholds)
        {
            var result = new float[10];
            for (int i = 0; i < FreqCount; i++)
                if (Loss(thresholds[i], i) is float loss)
                    result[CalBandIndices[i]] = Math.Clamp(loss - baseline, -12f, 12f);
            return result;
        }

        return (Gains(left), Gains(right));
    }

    protected override void OnClosed(EventArgs e)
    {
        StopTone();
        base.OnClosed(e);
    }
}
