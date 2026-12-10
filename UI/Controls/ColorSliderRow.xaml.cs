using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace OnyxColor.UI.Controls;

public partial class ColorSliderRow : System.Windows.Controls.UserControl
{
    private bool _suppressEvent;

    public event Action<double>? ValueChanged;

    public string Label
    {
        get => TitleText.Text;
        set => TitleText.Text = value;
    }

    public double Minimum
    {
        get => ValueSlider.Minimum;
        set => ValueSlider.Minimum = value;
    }

    public double Maximum
    {
        get => ValueSlider.Maximum;
        set => ValueSlider.Maximum = value;
    }

    public double DefaultValue { get; set; }

    public double TickStep
    {
        get => ValueSlider.SmallChange;
        set
        {
            ValueSlider.SmallChange = value;
            ValueSlider.TickFrequency = value;
            ValueSlider.IsSnapToTickEnabled = value > 0;
        }
    }

    public Func<double, string>? ValueFormatter { get; set; }

    public System.Windows.Media.Brush? ChannelAccent
    {
        get => AccentDot.Fill;
        set
        {
            if (value is not null)
            {
                AccentDot.Fill = value;
                AccentDot.Visibility = Visibility.Visible;
                ValueSlider.Foreground = value;
            }
            else
            {
                AccentDot.Visibility = Visibility.Collapsed;
            }
        }
    }

    public double Value
    {
        get => ValueSlider.Value;
        set => SetValueSilent(value);
    }

    public ColorSliderRow()
    {
        InitializeComponent();
    }

    public void SetValueSilent(double val)
    {
        _suppressEvent = true;
        ValueSlider.Value = Math.Clamp(val, ValueSlider.Minimum, ValueSlider.Maximum);
        UpdateValueText(ValueSlider.Value);
        _suppressEvent = false;
    }

    private void OnSliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateValueText(e.NewValue);
        if (!_suppressEvent)
        {
            ValueChanged?.Invoke(e.NewValue);
        }
    }

    private void OnRowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ValueSlider.Value = DefaultValue;
            e.Handled = true;
        }
    }

    private void UpdateValueText(double val)
    {
        ValueText.Text = ValueFormatter is not null
            ? ValueFormatter(val)
            : val.ToString("0");
    }
}
