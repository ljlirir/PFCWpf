using System.IO;
using System.Windows;
using System.Windows.Media;
using SkiaSharp;

namespace PFCWpf;

// A4 in PDF points. Keep each module on one page, with searchable text and vector charts.
internal sealed class ReportPdf : IDisposable
{
    private const float Width = 595.28f, Height = 841.89f, Left = 42, Right = Width - Left, Span = Right - Left;
    private static readonly SKColor Ink = new(19, 41, 69), Muted = new(76, 97, 119), Blue = new(22, 96, 211),
        Teal = new(0, 119, 105), Orange = new(172, 71, 12), Hairline = new(211, 224, 235),
        Pale = new(240, 246, 253), Light = new(194, 215, 241);
    private readonly DesignReport report;
    private readonly HashSet<char> characters = [];
    private SKTypeface? regular, bold;
    private readonly SKPaint paint = new() { IsAntialias = true };
    private SKCanvas? canvas;

    private ReportPdf(DesignReport report) => this.report = report;

    // Windows CJK font collections can add tens of MB to a PDF. Subset both weights
    // using the exact text collected in the layout pass, including dynamic values.
    private SKTypeface ReportFont(bool strong)//返回一个 SKTypeface 对象，用于报告的字体，strong 为 true 时返回粗体，false 时返回常规体
    {
        string text = new(characters.ToArray());
        foreach (var family in new[] { "Microsoft YaHei", "DengXian", "SimHei", "Noto Sans CJK SC", "SimSun" })
        {
            var face = new Typeface(new FontFamily(family), FontStyles.Normal,
                strong ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
            if (!face.TryGetGlyphTypeface(out var font) || !characters.All(ch => font.CharacterToGlyphMap.ContainsKey(ch)))
                continue;
            if (font.EmbeddingRights is FontEmbeddingRight.Installable or FontEmbeddingRight.Editable or FontEmbeddingRight.PreviewAndPrint)
            {
                var glyphs = characters.Select(ch => font.CharacterToGlyphMap[ch]).Distinct().ToArray();
                using var subset = SKData.CreateCopy(font.ComputeSubset(glyphs));
                var result = SKTypeface.FromData(subset);
                if (result == null) continue;
                using var check = new SKFont(result);
                if (check.ContainsGlyphs(text)) return result;
                result.Dispose();
            }
        }
        throw new InvalidOperationException("未找到可用于报告的中文字体。请安装微软雅黑后重试。");
    }

    public void Dispose()
    {
        regular?.Dispose();
        bold?.Dispose();
        paint.Dispose();
    }

    internal static void Save(DesignReport report, string path)//保存设计报告为 PDF 文件，路径为 path
    {
        // Finish the whole document before replacing a previous report.
        string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetRandomFileName());
        try
        {
            using var pdf = new ReportPdf(report);
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                pdf.Write(file);
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private void Write(Stream output)
    {
        Layout(null);
        regular = ReportFont(false);
        bold = ReportFont(true);
        var metadata = SKDocumentPdfMetadata.Default;
        metadata.Title = $"图腾柱 PFC 设计报告 · {report.Scheme}";
        metadata.Author = "PFC Design";
        metadata.Creation = report.Created;
        using var doc = SKDocument.CreatePdf(output, metadata) ?? throw new IOException("无法创建 PDF 文档。");
        Layout(doc);
        doc.Close();
    }

    private void Layout(SKDocument? doc)//布局设计报告的内容，doc 为 SKDocument 对象，若为 null 则仅进行布局计算
    {
        void Page(int number, string title, Action draw)
        {
            canvas = doc?.BeginPage(Width, Height);
            Frame(number, title);
            draw();
            doc?.EndPage();
        }
        Page(1, "设计总览", Overview);
        Page(2, "电感设计", () => Sections(report.Inductor, "自动偏置采用 Magnetics Kool Mµ 60μ 典型曲线，手动模式按输入值估算。窗口占用率含漆层，不含间隙。"));
        Page(3, "电容设计", () => Sections(report.Capacitor, "按并联均流和最低容量估算。母线纹波和耐压校核仅计二倍工频分量。"));
        Page(4, "器件选型", Devices);
        Page(5, "损耗分析", Losses);
    }

    private void Box(float x, float y, float w, float h, SKColor color)
    {
        if (canvas == null) return;
        paint.Color = color;
        canvas.DrawRect(x, y, w, h, paint);
    }

    private void Text(string text, float x, float y, float size, SKColor color, bool strong = false,
        float maxWidth = Span, SKTextAlign align = SKTextAlign.Left)
    {
        if (canvas == null) { characters.UnionWith(text); return; }
        using var font = new SKFont(strong ? bold : regular, size) { Subpixel = true, LinearMetrics = true };
        float width = font.MeasureText(text);
        if (width > maxWidth) font.Size *= maxWidth / width;
        paint.Color = color;
        canvas.DrawText(text, x, y, align, font, paint);
    }

    private void End(string text, float x, float y, float size, SKColor color, bool strong = false, float max = Span) =>
        Text(text, x, y, size, color, strong, max, SKTextAlign.Right);

    private void Frame(int number, string title)//绘制报告页眉和页脚，number 为页码，title 为页标题
    {
        ReadOnlySpan<float> heights = [6, 12, 18, 10];
        for (int i = 0; i < heights.Length; i++)
        {
            float h = heights[i];
            Box(Left + i * 5, 36 - h / 2, 3, h, i == 3 ? Teal : Blue);
        }
        Text("PFC Design", Left + 25, 40, 11, Ink, true);
        Text("图腾柱 PFC 设计报告", Left + 105, 40, 10, Muted);
        End($"{report.Created:yyyy-MM-dd HH:mm}", Right, 40, 9.5f, Muted);
        Box(Left, 55, Span, 1, Hairline);
        Text($"{number:00}", Left, 99, 24, Blue, true);
        Text(title, Left + 48, 99, 24, Ink, true);
        string name = report.ShortName(25);
        End($"{report.Conditions.ModeName}    /    {name}", Right, 98, 11, Blue, true, 305);
        var c = report.Conditions;
        Text($"输入 {c.Input:G8} V AC     /     输出 {c.Output:G8} V DC     /     电网 {c.Hz:G8} Hz     /     开关 {c.Wave?.Frequencies ?? Value(c.KHz, "kHz", "G8")}", Left, 122, 10.5f, Muted);
        Box(Left, 793, Span, .8f, Hairline);
        Text("图腾柱 PFC 电路参数辅助设计软件", Left, 812, 8.5f, Muted);
        End($"{number:00}   /   05", Right, 812, 9, Ink, true);
    }

    private void Highlights(params ReportField[] fields)
    {
        Box(Left, 144, Span, 76, Ink);
        float w = Span / fields.Length;
        for (int i = 0; i < fields.Length; i++)
        {
            float x = Left + i * w;
            if (i > 0) Box(x, 161, .6f, 42, Muted);
            Text(fields[i].Label, x + 16, 168, 10, Light);
            Text(fields[i].Value, x + 16, 199, 19, SKColors.White, true, w - 30);
        }
    }

    private void Fields(float top, float step, params ReportField[] fields)
    {
        const float gutter = 22, w = (Span - gutter) / 2;
        for (int i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            float x = Left + i % 2 * (w + gutter), y = top + i / 2 * step;
            Text(field.Label, x, y, 10, Muted, false, 101);
            End(field.Value, x + w, y, 10.5f, field.Ok ? Ink : Orange, true, w - 106);
            Box(x, y + 10, w, .6f, Hairline);
        }
    }

    private static string Value(double? value, string unit, string format = "F2") => PfcConditions.Value(value, unit, format);
    private string TotalLabel => report.Losses.Complete ? "估算总损耗" : "已计算项小计";
    private string Coverage => $"{report.Losses.Count} / {report.Losses.Items.Length} 项";
    private void Overview()//绘制设计总览页
    {
        var c = report.Conditions;
        var losses = report.Losses;
        Highlights(new("额定输出功率", Value(c.Watts / 1000, "kW", "G6")), new("目标效率", Value(c.Efficiency * 100, "%")),
            new("估算效率", Value(losses.Efficiency, "%")));
        Text("运行参数与计算结果", Left, 258, 14, Ink, true);
        Fields(290, 33, new("输入电压有效值", Value(c.Input, "V", "G8")), new("输出电压", Value(c.Output, "V", "G8")),
            new("电网频率", Value(c.Hz, "Hz", "G8")), new(c.Mode == "CRM" ? "最低开关频率" : "开关频率", Value(c.KHz, "kHz", "G8")),
            new("目标功率因数", c.PowerFactor?.ToString("G8") ?? "—"), new("输入功率", Value(c.InputWatts / 1000, "kW")),
            new("输入电流有效值", Value(c.InputRms, "A")), new("输出电流", Value(c.OutputAmps, "A")));
        Text("方案摘要", Left, 444, 14, Ink, true);
        void Summary(int page, string name, string detail, string status, bool ok)
        {
            float y = 480 + (page - 2) * 43;
            Text($"{page:00}", Left, y, 10, Blue, true);
            Text(name, Left + 29, y, 11, Ink, true);
            Text(detail, Left + 103, y, 10.5f, Muted, false, 273);
            End(status, Right, y, 10.5f, ok ? Teal : Orange, true, 124);
            Box(Left, y + 15, Span, .6f, Hairline);
        }
        void Passive(int page, string label, DesignSection[] sections)
        {
            var issue = sections.FirstOrDefault(s => s.Problem != "");
            var info = sections.Where(s => s.Value != null).Take(2).Select(s => $"{s.Metric} {s.Value}");
            Summary(page, label, info.Any() ? string.Join("   /   ", info) : sections[0].Problem,
                issue?.Status ?? "满足要求", issue == null);
        }
        Passive(2, "电感设计", report.Inductor);
        Passive(3, "电容设计", report.Capacitor);
        bool applied = report.High.Applied != null && report.Line.Applied != null;
        bool valid = report.High.Warning == null && report.Line.Warning == null;
        Summary(4, "器件选型", $"高频 {report.High.Applied?.Model ?? "未应用"}   /   工频 {report.Line.Applied?.Model ?? "未应用"}",
            !applied ? "待应用" : valid ? "满足筛选条件" : "请检查选型", valid);
        Summary(5, "损耗分析", $"{TotalLabel}  {Value(losses.Sum, "W")}", $"已计算 {Coverage}", losses.Complete);
        Box(Left, 657, Span, 102, Pale);
        Text("损耗预算", Left + 15, 683, 12, Blue, true);
        Text(c.LossWatts.HasValue ? $"按目标效率计算的损耗预算为 {Value(c.LossWatts, "W")}。" :
            "填写额定输出功率和目标效率后可计算损耗预算。", Left + 15, 709, 10.5f, Ink);
        string balance = "待补齐总览参数及六项损耗后，再计算估算效率与预算余量。";
        if (losses.Complete && c.LossWatts - losses.Sum is double margin)
            balance = $"六项损耗合计 {losses.Sum:F2} W，{(margin >= 0 ? "预算剩余" : "超出预算")} {Math.Abs(margin):F2} W。计算范围见第 5 页。";
        Text(balance, Left + 15, 733, 10.5f, Ink, false, Span - 30);
    }

    private void Sections(DesignSection[] sections, string note)//绘制电感或电容设计页，sections 为设计参数数组，note 为附注说明
    {
        for (int i = 0; i < sections.Length; i++)
        {
            var s = sections[i];
            float y = 161 + 205 * i;
            Text(s.Title, Left, y, 14, Ink, true);
            End(s.Status, Right, y, 10.5f, s.Problem.Length == 0 ? Teal : Orange, true);
            Box(Left, y + 13, Span, 35, Pale);
            if (s.Value == null)
            {
                Text(s.Problem, Left + 12, y + 35, 10.5f, Orange, false, Span - 24);
                continue;
            }
            Text(s.Metric, Left + 12, y + 36, 11, Blue, true);
            End(s.Value, Right - 12, y + 37, 14, Blue, true, 300);
            Fields(y + 71, 28, s.Fields);
        }
        Text(note, Left, 775, 9, Muted);
    }

    private void Devices()//绘制器件选型页
    {
        const float high = Left + 318, line = Right - 10;
        Box(Left, 144, Span, 37, Ink);
        Text("器件参数", Left + 10, 167, 11, SKColors.White, true);
        End("高频桥臂", high, 167, 11, SKColors.White, true);
        End("工频桥臂", line, 167, 11, SKColors.White, true);
        float y = 168;
        void Row(string label, Func<PowerDevice, string> read, bool status = false)
        {
            y += 34;
            Text(label, Left + 10, y, 10.5f, Muted);
            void Part(ArmReport arm, float x)
            {
                var d = arm.Applied;
                var color = status ? arm.Warning == null ? Teal : Orange : Ink;
                string value = status ? arm.Warning ?? "符合筛选条件" : d != null ? read(d) : label == "已应用型号" ? "未应用" : "—";
                End(value, x, y, 10.5f, color, true, 164);
            }
            Part(report.High, high);
            Part(report.Line, line);
            Box(Left, y + 12, Span, .6f, Hairline);
        }
        Row("已应用型号", d => d.Model);
        Row("厂家 / 类型", d => $"{d.Manufacturer ?? "英飞凌"} / {d.Family}");
        Row("封装", d => d.Package);
        Row("额定耐压", d => $"{d.Volts} V");
        Row("连续电流", d => $"{d.Amps} A");
        Row("最大导通电阻", d => d.Family == PowerDevice.Igbt ? "不适用" : d.ConductionText);
        Row("典型饱和压降", d => d.Family == PowerDevice.Igbt ? d.ConductionText : "不适用");
        Row("典型栅极电荷", d => $"{d.GateCharge} nC");
        Row("工作结温范围", d => d.JunctionText);
        Row("选型校核", _ => "", true);
        Text("选型依据", Left, 561, 14, Ink, true);
        Text($"母线 {report.Conditions.Output:G8} V、桥臂有效值 {Value(report.Conditions.PathRms, "A")} 分别加裕量后，与手动下限取较大值。", Left, 590, 10.5f, Ink);
        Text("内置器件按壳温 25 °C 的连续电流、结温 25 °C 的最大导通电阻初筛。", Left, 614, 10.5f, Ink);
        Text(report.Conditions.Wave is { } w ? $"桥臂峰值 {w.Peak:F2} A，需另核器件的脉冲额定值与热降额。" : "自定义器件采用录入值。电流初筛未计开关纹波和热降额。缺失参数以“—”表示。", Left, 638, 10.5f, Ink);
        if (report.High.Applied?.CurrentNote is string note) Text(note, Left, 664, 10, Orange);
        Box(Left, 688, Span, 85, Pale);
        Text("当前筛选条件", Left + 12, 710, 11, Blue, true);
        void Filters(string arm, ArmReport choice, float baseline)
        {
            Text(arm, Left + 12, baseline, 9.5f, Ink, true);
            Text(choice.Filters, Left + 47, baseline, 9.5f, Ink, false, Span - 152);
            End(choice.Warning ?? "已选型号匹配", Right - 12, baseline, 9.5f, choice.Warning == null ? Teal : Orange, true);
        }
        Filters("高频", report.High, 735);
        Filters("工频", report.Line, 757);
    }

    private void Losses()//绘制损耗分析页
    {
        var losses = report.Losses;
        var items = losses.Items;
        var sum = losses.Sum;
        Highlights(new(TotalLabel, Value(sum, "W")), new("估算效率", Value(losses.Efficiency, "%")), new("已计算", Coverage));
        Text("损耗构成", Left, 256, 14, Ink, true);
        End($"占比按{TotalLabel}计算", Right, 256, 9.5f, Muted);
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            float y = 289 + i * 58;
            var color = i < 3 ? Blue : i < 5 ? Teal : new SKColor(128, 88, 191);
            Text(item.Name, Left, y, 11, Ink, true);
            Box(Left + 106, y - 8, 256, 7, Pale);
            if (item.Watts is double watts && sum > 0)
            {
                double share = watts / sum.Value;
                Box(Left + 106, y - 8, 256 * (float)share, 7, color);
                End($"{share * 100:F1}%", Right, y, 10, color, true);
            }
            End(item.Watts.HasValue ? Value(item.Watts, "W", item.Watts is > 0 and < .01 ? "G3" : "F2") : "未计算",
                Right - 57, y, 11, item.Watts.HasValue ? Ink : Orange, true, 84);
            Text(item.Detail, Left, y + 21, 9.3f, item.Watts.HasValue ? Muted : Orange);
            Box(Left, y + 34, Span, .6f, Hairline);
        }
        if (losses.Complete)
        {
            Text("按部件汇总", Left, 652, 13, Ink, true);
            Text($"功率器件  {items.Take(3).Sum(i => i.Watts):F2} W          电感  {items[3].Watts + items[4].Watts:F2} W          电容  {items[5].Watts:F3} W", Left, 680, 11, Ink);
        }
        else
        {
            Text("损耗数据不完整", Left, 652, 13, Orange, true);
            Text("缺少的项目不按零计入。全部项目计算完成后，才会显示估算总损耗和效率。", Left, 680, 10.5f, Ink);
        }
        Box(Left, 707, Span, 56, Pale);
        Text(report.Conditions.Pulsed ? $"单相 {report.Conditions.ModeName}：正弦平均电流，按零电流开通仅估关断损耗；铜损按 20 °C 直流电阻。" : "估算范围：单相 CCM 整流。铜损按 20 °C 直流电阻计算，磁芯损耗按开关纹波估算。", Left + 12, 730, 10, Ink);
        Text("未计入驱动、辅助电源和布线损耗。分项独立四舍五入，合计使用未取整数值。", Left + 12, 750, 10, Ink);
    }
}
