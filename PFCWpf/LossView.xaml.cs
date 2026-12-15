using System.Windows;
using System.Windows.Controls;

namespace PFCWpf;

public partial class LossView : UserControl
{
    public LossView() => InitializeComponent();

    private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e) => SchemeFolderService.OpenSchemeFolder();

    internal void Display(PfcConditions c, PowerLosses result)
    {
        ConditionsBar.Display(c);
        Notes.ScrollToTop();
        double? sum = result.Sum;
        TotalTitle.Text = result.Complete ? "估算总损耗" : "已计算项小计";
        Total.Text = PfcConditions.Value(sum, "W", "F2");
        Efficiency.Text = PfcConditions.Value(result.Efficiency, "%", "F2");
        Current.Text = PfcConditions.Value(c.InputRms, "A", "F2");
        OutputPower.Text = PfcConditions.Value(c.Watts / 1000, "kW", "G6");
        Coverage.Text = $"已计算 {result.Count} / {result.Items.Length} 项";
        Legend.Text = result.Count == 0 ? "悬停查看缺少的参数。" :
            $"占比按{(result.Complete ? "总损耗" : "已计算项小计")}计算，悬停查看各项依据。";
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
            Headline.Text = largest == null ? "等待设计参数" : "已计算项为零";
            Summary.Text = "填写总览工况，完成电感、电容设计并应用两路桥臂器件后，可查看总损耗和效率。";
        }
        else
        {
            Headline.Text = $"{largest.Name}占比最高";
            Summary.Text = $"{largest.Watts:F2} W，占{(result.Complete ? "总损耗" : "已计算项")}的 {100 * largest.Watts / sum:F1}%。";
            if (result.Complete && c.LossWatts is double budget)
            {
                double margin = budget - sum.Value;
                Summary.Text += $"目标效率 {c.Efficiency * 100:G5}%，损耗预算 {budget:F2} W，" +
                    (margin >= 0 ? $"剩余 {margin:F2} W。" : $"超出 {-margin:F2} W。");
            }
        }
        if (result.Complete)
        {
            NoteTitle.Text = "按部件汇总";
            var items = result.Items;
            NextSteps.Text = $"功率器件　{items.Take(3).Sum(x => x.Watts):F2} W\n" +
                $"电感　　　{items[3].Watts + items[4].Watts:F2} W\n电容　　　{items[5].Watts:F3} W";
        }
        else
        {
            NoteTitle.Text = "待补充或检查";
            NextSteps.Text = string.Join("\n", result.Items.Where(x => !x.Watts.HasValue).Select(x => x.Detail).Distinct());
        }
        Scope.Text = "按 CCM 单相整流估算。铜损取 20 °C 直流电阻，磁芯按开关纹波估算。未计驱动、辅助电源及布线损耗。";
    }
}
