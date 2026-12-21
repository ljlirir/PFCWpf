using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf;

public partial class DeviceEditor : Window
{
    private readonly DeviceView.Plan original;
    private static readonly string[] Families = [.. PowerDevice.HighTypes, PowerDevice.Igbt];
    internal DeviceView.Plan Updated { get; private set; }
    internal PowerDevice? Edited { get; private set; }
    private string TypeKey => Families[Family.SelectedIndex];
    private bool Igbt => TypeKey == PowerDevice.Igbt;

    internal DeviceEditor(DeviceView.Plan plan, PowerDevice? edit)//编辑器窗口，plan为当前方案的器件计划，edit为要编辑的器件
    {
        original = Updated = plan;
        InitializeComponent();
        Family.ItemsSource = Families.Select(Ui.DeviceLabel).ToArray();
        Family.SelectionChanged += (_, _) =>
        {
            if (Family.SelectedIndex < 0) return;
            Conduct.Clear();
            ConductLabel.Text = Igbt ? "VCE(sat) (V)" : "RDS(on) (mΩ)";
            FallGroup.Visibility = RiseGroup.Visibility = Igbt ? Visibility.Collapsed : Visibility.Visible;
            VfGroup.Visibility = Igbt ? Visibility.Visible : Visibility.Collapsed;
            Advice.Text = Igbt ? Ui.T("工频整流损耗需要反并联二极管压降。", "Enter diode VF for line rectification loss.") :
                Ui.T("高频开关损耗需要 tr 和 tf。两项留空时，预计高频损耗显示为“—”。", "HF loss needs both tr and tf. Leave both blank to show —.");
        };
        Library.ItemsSource = new[] { $"＋ {FindResource("Text.AddPart")}" }
            .Concat(plan.Additions.Select(d => $"{d.Manufacturer} · {d.Model}")).ToArray();
        Library.SelectionChanged += (_, _) => LoadDevice(Library.SelectedIndex > 0 ? original.Additions[Library.SelectedIndex - 1] : null);
        Library.SelectedIndex = edit == null ? 0 : Array.IndexOf(plan.Additions, edit) + 1;
    }

    private void LoadDevice(PowerDevice? d)//加载器件参数到编辑器界面
    {
        string family = d?.Family ?? (original.IsHigh ? original.High : original.Line).Family;
        Family.SelectedIndex = Array.IndexOf(Families, family);
        Family.IsEnabled = d == null || (d.Model != original.High.Applied && d.Model != original.Line.Applied);
        Maker.Text = d?.Manufacturer ?? "";
        Model.Text = d?.Model ?? "";
        Package.Text = d?.Package ?? "";
        Volts.Text = $"{d?.Volts}";
        Amps.Text = $"{d?.Amps}";
        Conduct.Text = $"{d?.Conduction}";
        Charge.Text = $"{d?.GateCharge}";
        Rise.Text = $"{d?.RiseNs}";
        Fall.Text = $"{d?.FallNs}";
        Vf.Text = $"{d?.DiodeVf}";
        Low.Text = $"{d?.MinTj}";
        TjMax.Text = $"{d?.MaxTj}";
        Message.Foreground = (Brush)FindResource("MutedBrush");
        Message.Text = d == null ? (string)FindResource("Text.CatalogNote") :
            Ui.T("修改会同步到当前方案中使用此型号的桥臂。", "Changes affect both legs using this device.");
        Commit.Content = d == null ? (string)FindResource("Text.CommitPart") : Ui.T("保存修改", "Update device");//设置提交按钮的文本内容
    }

    private static decimal? Number(TextBox field, TextBlock label, bool optional = false, bool temperature = false)//读取编辑器界面中器件参数输入框的数值，若输入为空且optional为false，则抛出异常
    {
        var value = DeviceArm.Read(field.Text, label.Text, temperature);
        if (!optional && value == null) throw new ArgumentException(Ui.T($"请填写{label.Text}。", $"Enter {label.Text}."));
        return value;
    }

    internal bool TryCommit()//尝试提交修改，若输入有误则显示错误信息
    {
        try
        {
            var part = new PowerDevice(Model.Text.Trim(), TypeKey, Package.Text.Trim(),
                Number(Volts, VoltsLabel)!.Value, Number(Amps, AmpsLabel)!.Value,
                Number(Conduct, ConductLabel)!.Value, Number(Charge, ChargeLabel)!.Value, Maker.Text.Trim(),
                Igbt ? null : Number(Rise, RiseLabel, true), Igbt ? null : Number(Fall, FallLabel, true),
                Igbt ? Number(Vf, VfLabel, true) : null, Number(Low, LowLabel, true, true), Number(TjMax, TopLabel, true, true));
            part.ValidateCustom();
            var updated = original.WithPart(Library.SelectedIndex - 1, part);
            DeviceView.Validate(updated);
            Updated = updated;
            Edited = part;
            return true;
        }
        catch (ArgumentException ex)
        {
            Message.Foreground = Brushes.Firebrick;
            Message.Text = ex.Message;
            return false;
        }
    }

    private void Commit_Click(object sender, RoutedEventArgs e)//提交修改按钮点击事件
    {
        if (TryCommit()) DialogResult = true;
    }
}
