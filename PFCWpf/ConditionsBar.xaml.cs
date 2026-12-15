using System.Windows.Controls;

namespace PFCWpf;

public partial class ConditionsBar : UserControl
{
    public ConditionsBar() => InitializeComponent();

    internal void Display(PfcConditions c)
    {
        InputLabel.Text = PfcConditions.Value(c.Input, "V");
        OutputLabel.Text = PfcConditions.Value(c.Output, "V");
        GridFrequencyLabel.Text = PfcConditions.Value(c.Hz, "Hz");
        SwitchingFrequencyLabel.Text = PfcConditions.Value(c.KHz, "kHz");
    }
}
