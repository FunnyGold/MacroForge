using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MacroForge.Controls;

public partial class NumberBox : UserControl
{
    private bool _editing;

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(NumberBox),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnValueChanged, CoerceValue));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(NumberBox), new PropertyMetadata(0.0));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(NumberBox), new PropertyMetadata(1000000.0));

    public static readonly DependencyProperty StepProperty = DependencyProperty.Register(
        nameof(Step), typeof(double), typeof(NumberBox), new PropertyMetadata(1.0));

    public static readonly DependencyProperty DecimalsProperty = DependencyProperty.Register(
        nameof(Decimals), typeof(int), typeof(NumberBox), new PropertyMetadata(0, OnFormatChanged));

    public static readonly DependencyProperty SuffixProperty = DependencyProperty.Register(
        nameof(Suffix), typeof(string), typeof(NumberBox), new PropertyMetadata("", OnFormatChanged));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Step
    {
        get => (double)GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    public int Decimals
    {
        get => (int)GetValue(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    public string Suffix
    {
        get => (string)GetValue(SuffixProperty);
        set => SetValue(SuffixProperty, value);
    }

    public event EventHandler? ValueChanged;

    public NumberBox()
    {
        InitializeComponent();
        Input.Text = Format(Value);
        UpdateSuffix();
    }

    private static object CoerceValue(DependencyObject d, object baseValue)
    {
        var box = (NumberBox)d;
        double v = (double)baseValue;
        if (double.IsNaN(v)) v = box.Minimum;
        return Math.Max(box.Minimum, Math.Min(box.Maximum, v));
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var box = (NumberBox)d;
        if (!box._editing)
        {
            box.Input.Text = box.Format((double)e.NewValue);
        }
        box.ValueChanged?.Invoke(box, EventArgs.Empty);
    }

    private static void OnFormatChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var box = (NumberBox)d;
        box.UpdateSuffix();
        if (!box._editing) box.Input.Text = box.Format(box.Value);
    }

    private void UpdateSuffix()
    {
        SuffixText.Text = Suffix ?? "";
        SuffixText.Visibility = string.IsNullOrEmpty(Suffix) ? Visibility.Collapsed : Visibility.Visible;
    }

    private string Format(double v)
    {
        if (Decimals <= 0) return ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
        return v.ToString("0." + new string('#', Math.Clamp(Decimals, 1, 6)), CultureInfo.InvariantCulture);
    }

    private void Commit()
    {
        _editing = false;
        string raw = (Input.Text ?? "").Trim();
        if (!string.IsNullOrEmpty(Suffix))
        {
            raw = raw.Replace(Suffix, "").Trim();
        }
        raw = raw.Replace(" ", "").Replace("，", "").Replace("。", "");

        if (double.TryParse(raw, NumberStyles.Any, CultureInfo.CurrentCulture, out double v) ||
            double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out v))
        {
            Value = v;
        }
        Input.Text = Format(Value);
    }

    private void Input_GotFocus(object sender, RoutedEventArgs e)
    {
        _editing = true;
        Input.SelectAll();
    }

    private void Input_LostFocus(object sender, RoutedEventArgs e)
    {
        Commit();
    }

    private void Input_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Commit();
            Input.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            Value += Step;
            Input.Text = Format(Value);
            Input.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            Value -= Step;
            Input.Text = Format(Value);
            Input.SelectAll();
            e.Handled = true;
        }
    }

    private void Input_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!Input.IsKeyboardFocusWithin) return;
        Value += e.Delta > 0 ? Step : -Step;
        Input.Text = Format(Value);
        e.Handled = true;
    }

    private void Up_Click(object sender, RoutedEventArgs e)
    {
        Value += Step;
        Input.Text = Format(Value);
    }

    private void Down_Click(object sender, RoutedEventArgs e)
    {
        Value -= Step;
        Input.Text = Format(Value);
    }
}
