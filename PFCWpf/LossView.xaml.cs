using System.Windows;
using System.Windows.Controls;

namespace PFCWpf;

public partial class LossView : UserControl
{
    public LossView() => InitializeComponent();

    internal void Display(PfcConditions c, PowerLosses result)//显示损耗计算结果，c为当前工况，result为损耗计算结果
    {
        ConditionsBar.Display(c);
        Notes.ScrollToTop();
        double? sum = result.Sum;
        Ui.ShowLossTotal(result, TotalTitle, Total);
        Efficiency.Text = PfcConditions.Value(result.Efficiency, "%", "F2");
        Current.Text = PfcConditions.Value(c.InputRms, "A", "F2");
        OutputPower.Text = PfcConditions.Value(c.Watts / 1000, "kW", "G6");
        Coverage.Text = Ui.LossCoverage(result);
        Legend.Text = result.Count == 0 ? Ui.T("悬停查看缺少的参数。", "Hover for missing inputs.") :
            Ui.T($"占比按{(result.Complete ? "总损耗" : "已计算项小计")}计算，悬停查看各项依据。",
                $"Shares of the {(result.Complete ? "total" : "subtotal")}. Hover for details.");
        string[] colors = ["#1764E8", "#4584EB", "#7757CB", "#D48A26", "#E5AA4B", "#0B9589"];
        Breakdown.ItemsSource = result.Items.Select((item, i) =>
        {
            double share = sum is > 0 && item.Watts is double w ? w / sum.Value : 0;
            return new
            {
                item.Name, item.Detail, Color = colors[i], Ink = item.Watts.HasValue ? "#182334" : "#8796AB",
                Value = PfcConditions.Value(item.Watts, "W", item.Watts is > 0 and < .01 ? "G3" : "F2"),
                Percent = item.Watts.HasValue && sum > 0 ? $"{share * 100:F1}%" : "",
                Filled = new GridLength(share, GridUnitType.Star), Empty = new GridLength(1 - share, GridUnitType.Star)
            };
        }).ToArray();

        var largest = result.Items.Where(x => x.Watts.HasValue).MaxBy(x => x.Watts);
        if (largest == null || sum is not > 0)
        {
            Headline.Text = largest == null ? Ui.T("等待设计参数", "Awaiting inputs") : Ui.T("已计算项为零", "Zero subtotal");
            Summary.Text = Ui.T("填写总览工况，完成电感、电容设计并应用两路桥臂器件后，可查看总损耗和效率。", "Complete Overview, the inductor and capacitor designs, and both bridge legs to see total loss and efficiency.");
        }
        else
        {
            Headline.Text = Ui.T($"{largest.Name}占比最高", $"Largest: {largest.Name}");
            Summary.Text = Ui.T($"{largest.Watts:F2} W，占{(result.Complete ? "总损耗" : "已计算项")}的 {100 * largest.Watts / sum:F1}%。", $"{largest.Watts:F2} W, {100 * largest.Watts / sum:F1}% of the {(result.Complete ? "total" : "subtotal")}. ");
            if (result.Complete && c.LossWatts is double budget)
            {
                double margin = budget - sum.Value;
                Summary.Text += Ui.T($"目标效率 {c.Efficiency * 100:G5}%，损耗预算 {budget:F2} W，", $"Target {c.Efficiency * 100:G5}%, budget {budget:F2} W, ") +
                    (margin >= 0 ? Ui.T($"剩余 {margin:F2} W。", $"{margin:F2} W remaining.") : Ui.T($"超出 {-margin:F2} W。", $"over by {-margin:F2} W."));
            }
        }
        if (result.Complete)
        {
            NoteTitle.Text = Ui.T("按部件汇总", "Component totals");
            var items = result.Items;
            NextSteps.Text = Ui.T($"功率器件　{items.Take(3).Sum(x => x.Watts):F2} W\n", $"Devices     {items.Take(3).Sum(x => x.Watts):F2} W\n") +
                Ui.T($"电感　　　{items[3].Watts + items[4].Watts:F2} W\n电容　　　{items[5].Watts:F3} W", $"Inductor    {items[3].Watts + items[4].Watts:F2} W\nCapacitor  {items[5].Watts:F3} W");
        }
        else
        {
            NoteTitle.Text = Ui.T("待补充或检查", "Inputs to check");
            NextSteps.Text = string.Join("\n", result.Items.Where(x => !x.Watts.HasValue).Select(x => x.Detail).Distinct());
        }
        Scope.Text = c.Pulsed ? Ui.T($"{c.ModeName} · 正弦平均电流，零电流开通，仅估算关断损耗。铜损按 20 °C 直流电阻。未计残余开通、驱动、辅助电源和布线损耗。",
            $"{c.ModeName} · Sinusoidal average current. Turn-off only, DCR at 20 °C. Excludes residual turn-on, drivers, auxiliary supply and wiring.") : Ui.T("按 CCM 单相整流估算。铜损取 20 °C 直流电阻，磁芯按开关纹波估算。未计驱动、辅助电源及布线损耗。", "Single-phase CCM. Uses DC resistance at 20 °C and switching ripple for core loss. Excludes drivers, auxiliary supply and wiring.");
    }
}
