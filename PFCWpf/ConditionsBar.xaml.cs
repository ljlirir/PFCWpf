using System.Windows.Controls;

namespace PFCWpf;

public partial class ConditionsBar : UserControl
{
    public ConditionsBar()
    {
        InitializeComponent();//加载初始空间
        SizeChanged += (_, _) => Heading.Orientation = ActualWidth < 750 ? Orientation.Vertical : Orientation.Horizontal;
    }

    internal void Display(PfcConditions c)//显示 PFC 输入、输出、电网频率、工作模式、开关频率等状态
    {
        InputLabel.Text = PfcConditions.Value(c.Input, "V");
        OutputLabel.Text = PfcConditions.Value(c.Output, "V");
        GridFrequencyLabel.Text = PfcConditions.Value(c.Hz, "Hz");
        ModeLabel.Text = string.IsNullOrEmpty(c.ModeName) ? "—" : c.ModeName;
        SwitchingFrequencyLabel.Text = c.Wave?.Frequencies ?? PfcConditions.Value(c.KHz, "kHz");
        SwitchingFrequencyLabel.ToolTip = c.WaveError ?? (c.Wave is { } w
            ? $"{(c.Wound ? Ui.T("绕制电感", "Wound L") : Ui.T("选用电感", "Selected L"))} {w.ActualUh:G6} μH · {w.Rms:F2} A RMS · {w.Peak:F2} A pk" : null);
    }
}
