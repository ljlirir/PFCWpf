using System.Windows;
using System.Windows.Controls;

namespace PFCWpf;

internal static class Ui
{
    internal static bool English { get; private set; }
    private static ResourceDictionary? translation;

    internal static void SetLanguage(bool english)//设置界面语言，english 为 true 则切换为英文，否则为中文
    {
        if (English == english) return;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        translation ??= new ResourceDictionary { Source = new Uri("/PFCWpf;component/English.xaml", UriKind.Relative) };
        if (english) dictionaries.Add(translation);
        else dictionaries.Remove(translation);
        English = english;
    }

    internal static void ShowLossTotal(PowerLosses losses, TextBlock title, TextBlock value, TextBlock? unit = null)//显示总损耗，losses 为损耗对象，title 为标题文本框，value 为数值文本框，unit 为单位文本框
    {
        title.SetResourceReference(TextBlock.TextProperty, losses.Complete ? "Text.TotalLoss" : "Text.LossSubtotal");
        var sum = losses.Sum;
        string watts = sum.HasValue ? " W" : "";
        value.Text = (sum?.ToString("F2") ?? "—") + (unit == null ? watts : "");
        if (unit != null) unit.Text = watts;
    }

    internal static string LossCoverage(PowerLosses losses) =>
        T($"已计算 {losses.Count} / {losses.Items.Length} 项", $"{losses.Count} / {losses.Items.Length} calculated");//显示已计算损耗项数，losses 为损耗对象

    internal static string DeviceLabel(string key) => key switch
    {
        PowerDevice.Si => T(key, "Si MOSFET"),
        DeviceArm.AllPackages => T(key, "All packages"),
        _ => key
    };

    internal static string Section(string name) => name switch
    {
        "电感量计算" => "Inductance", "磁芯选型" => "Core", "绕组设计" => "Winding",
        "电容量计算" => "Capacitance", "纹波分析" => "Ripple", "电容选型" => "Selection",
        _ => "Operating point"
    };

    // The same checks feed the Chinese report. Localize only their on-screen presentation.
    internal static string Metric(string value) => !English ? value : value switch
    {
        "设计电感上限" => "Design L limit", "峰值 / 绕组有效值" => "Peak / winding RMS",
        "实际开关频率" => "Switching range", "平均开关频率" => "Mean frequency",
        "最小零电流占比" => "Min. idle time", "零流时间不足" => "Idle too short",
        "低于最低频率" => "Below min. f", "全程限频" => "Fully capped",
        "最小电感量" => "Minimum L", "选用电感量" => "Selected L",
        "允许纹波峰峰值" => "Ripple limit (p-p)", "最大纹波峰峰值" => "Peak ripple (p-p)",
        "纹波超限" => "High ripple", "建议绕制匝数" => "Suggested turns",
        "偏置过深" => "High DC bias", "待填磁密上限" => "Set flux limit", "待填占用率上限" => "Set fill limit",
        "外推匝数" => "Extrapolated turns", "窗口占用率" => "Window fill",
        "磁密超限" => "High flux", "取整后电感量" => "Actual inductance",
        "峰值电流上界" => "Peak current limit", "估算峰值磁密 / 上限" => "Peak flux / limit",
        "有效截面积" => "Effective area", "两项超限" => "Both over limit",
        "电流密度超限" => "High current density", "窗口超限" => "High fill",
        "总铜截面积" => "Copper area", "绕制匝数" => "Turns",
        "电流密度 / 上限" => "Current density / limit", "窗口占用率 / 上限" => "Fill / limit",
        "按电流密度所需股数" => "Required strands",
        "纹波所需容量" => "C for ripple", "保持所需容量" => "C for hold-up",
        "决定容量的条件" => "Governing limit", "所需容量对应储能" => "Energy at required C",
        "两项相同" => "Both", "允许纹波" => "Ripple", "保持时间" => "Hold-up time",
        "待补充参数" => "Incomplete", "高频电流有效值" => "HF RMS current",
        "低频 / 高频损耗" => "LF / HF loss", "按单只估算" => "One-part estimate",
        "单只 ESR 损耗估算" => "ESR loss (1 part)", "保持时间不足" => "Short hold-up",
        "建议方案 · 待应用" => "Preview only", "单只最低容量" => "Minimum C per part",
        "允许母线峰值" => "Bus peak limit", "按容量至少需要" => "Min. for capacitance",
        "按电流至少需要" => "Min. for current", "保持时间 / 要求" => "Hold-up / target",
        "所需有效容量" => "Required C", "容量不足" => "Low capacity",
        "计入偏差后容量" => "Effective C", "母线纹波峰峰值" => "Bus ripple (p-p)",
        "掉电保持时间" => "Hold-up time", "母线储能" => "Stored energy",
        "总纹波电流" => "Total ripple", "电流超限" => "High current",
        "电压纹波超限" => "High voltage ripple", "低频电流有效值" => "LF RMS current",
        "低频纹波 / 上限" => "LF ripple / limit", "单只电流 / 上限" => "Current each / limit",
        "整组 ESR 损耗" => "Bank ESR loss", "建议并联数量" => "Suggested count",
        "预估并联数量" => "Estimated count", "未计低频 ESR" => "LF ESR omitted",
        "提高耐压" => "Raise rating", "超过 999 只" => "> 999 pcs",
        "耐压余量不足" => "Low margin", "标称总容量" => "Nominal C",
        "有效容量 / 需求" => "Effective / required C", "母线峰值 / 允许值" => "Bus peak / limit",
        _ => value.Replace(" 匝", " turns").Replace(" 股", " strands").Replace(" 只", " pcs")
    };

    internal static string T(string chinese, string english) => English ? english : chinese;
}
