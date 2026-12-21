using System.IO;
using System.Text.Json;

namespace PFCWpf;

// Store editable inputs once; derived currents, inductances and losses are recalculated on load.
internal sealed record DesignScheme(int Version, DashboardView.Inputs Overview, InductorView.Design Inductor,
    CapacitorView.Design Capacitor, DeviceView.Plan Devices)
{
    internal const int CurrentVersion = 1;
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
    };

    // Changing the visible arm or highlighting a candidate does not edit the design.
    internal bool HasChangesSince(DesignScheme saved) =>
        Overview != saved.Overview || Inductor != saved.Inductor || Capacitor != saved.Capacitor ||
        !Devices.Additions.SequenceEqual(saved.Devices.Additions) ||
        Devices.High with { Preview = null } != saved.Devices.High with { Preview = null } ||
        Devices.Line with { Preview = null } != saved.Devices.Line with { Preview = null };

    internal void Save(string path)//保存方案文件路径
    {
        Validate();
        string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetRandomFileName());
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, this, Options);//将当前方案对象序列化为 JSON 格式并写入临时文件
            File.Move(temp, path, overwrite: true);//将临时文件移动到指定路径，覆盖原有文件
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static DesignScheme Read(string path)//读取方案文件路径
    {
        using var stream = File.OpenRead(path);
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException();
        var scheme = root.TryGetProperty(nameof(Version), out _)
            ? root.Deserialize<DesignScheme>(Options) ?? throw new JsonException()
            : ImportLegacy(root);
        scheme.Validate();
        return scheme;
    }

    // Earlier versions wrote each editor separately. Never fill missing pages from the preceding file.
    private static DesignScheme ImportLegacy(JsonElement root)//读取旧版方案文件
    {
        var overview = new DashboardView.Inputs();
        var inductor = InductorView.Default;
        var capacitor = CapacitorView.Default;
        var devices = DeviceView.Blank;
        bool Has(params string[] keys) => keys.All(k => root.TryGetProperty(k, out _));
        if (Has("Input", "Output", "Grid", "Switching", "Power", "Mode"))
            overview = root.Deserialize<DashboardView.Inputs>(Options)!;
        else
        {
            if (Has("Core", "Count", "Retention", "Method")) inductor = root.Deserialize<InductorView.Design>(Options)!;
            else if (Has("Cap", "Count", "Hold", "Floor", "HighEsr")) capacitor = root.Deserialize<CapacitorView.Design>(Options)!;
            else if (Has("High", "Line", "IsHigh")) devices = root.Deserialize<DeviceView.Plan>(Options)!;
            else throw new JsonException();

            if (root.TryGetProperty("Supply", out var supply) && supply.Deserialize<PfcConditions>(Options) is { } c)
                overview = new($"{c.Watts}", $"{c.Input}", $"{c.Hz}", $"{c.Output}", $"{c.KHz}",
                    $"{c.Efficiency}", $"{c.PowerFactor}", c.Mode switch { "CCM" => 0, "DCM" => 1, "CRM" => 2, _ => -1 },
                    PowerUnit: 1, EfficiencyUnit: 1);
        }
        return new(CurrentVersion, overview, inductor, capacitor, devices);//返回一个新的方案对象，包含当前版本号、总览参数、电感设计、电容设计和器件计划等信息
    }

    private void Validate()//检查方案文件的有效性
    {
        if (Version != CurrentVersion) throw new ArgumentException(Ui.T("当前软件不支持此方案文件版本。", "Unsupported design file version."));
        var d = Overview;
        if (d.Mode is < 0 or > 2 || new[] { d.PowerUnit, d.InputUnit, d.GridUnit, d.OutputUnit,
                d.SwitchingUnit, d.EfficiencyUnit }.Any(i => i is < 0 or > 1))
            throw new ArgumentException(Ui.T("方案中的工作模式或总览单位无效。", "Invalid operating mode or overview units."));
        if (!InductorView.IsValid(Inductor)) throw new ArgumentException(Ui.T("方案中的磁芯、计算方式或电感单位无效。", "Invalid core, calculation method or inductance unit."));
        if (Capacitor.VoltUnit is < 0 or > 1 || Capacitor.TimeUnit is < 0 or > 1 ||
            Capacitor.FloorUnit is < 0 or > 1 || Capacitor.CapUnit is < 0 or > 3)
            throw new ArgumentException(Ui.T("方案中的电容单位无效。", "Invalid capacitor units."));
        DeviceView.Validate(Devices);
    }
}
