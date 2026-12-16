namespace PFCWpf;

// Step order matches the tabs (or the rows of the loss breakdown). A missing
// input is pending; only a failed check calls for a correction.
internal sealed record DesignStep(string Name, bool Passed, string? Issue = null, string? Hint = null)
{
    public bool Failed => Issue != null;
    public string Description => Passed ? $"✓  {Name}" : $"{(Failed ? "!" : "○")}  {Name}" +
        ((Hint ?? Issue) is string reason ? $" · {reason}" : "");
}

internal sealed record ModuleProgress(bool Started, string Result, params DesignStep[] Steps)
{
    public int Done => Steps.Count(step => step.Passed);
    public string Count => $"{Done} / {Steps.Length}";
    public bool Complete => Done == Steps.Length && !NeedsReview;
    public bool NeedsReview => Warning != null || Steps.Any(step => step.Failed);
    public string? Warning { get; init; }
    public string? PendingText { get; init; }
    public int? SuggestedStep { get; init; }
    public string Status => NeedsReview ? Ui.T("需调整", "Review") : Complete ? Ui.T("已完成", "Complete") :
        Started ? Ui.T("进行中", "In progress") : Ui.T("未开始", "Not started");
    public int NextStep
    {
        get
        {
            int failed = Array.FindIndex(Steps, step => step.Failed);
            return failed >= 0 ? failed : SuggestedStep ?? Array.FindIndex(Steps, step => !step.Passed);
        }
    }
    public string Summary
    {
        get
        {
            if (Warning != null) return Warning;
            int next = NextStep;
            if (next < 0) return Result;
            var step = Steps[next];
            return step.Issue ?? PendingText ?? Ui.T($"待完成：{step.Name}", step.Name);
        }
    }
    public string Details => string.Join("\n", Steps.Select(step => step.Description)) +
        (Warning == null ? "" : $"\n!  {Warning}");

    internal static ModuleProgress FromLosses(PowerLosses losses, double? budget)
    {
        var steps = losses.Items.Select(item => new DesignStep(item.Name, item.Watts.HasValue,
            Hint: item.Watts.HasValue ? null : item.Detail)).ToArray();
        double? excess = losses.Sum - budget;
        return new(losses.Count > 0, Ui.T($"总损耗 {losses.Sum:F2} W", $"Total {losses.Sum:F2} W"), steps)
        {
            PendingText = losses.Count == 0 ? Ui.T("等待设计参数", "Awaiting inputs") :
                Ui.T($"待计算 {steps.Length - losses.Count} 项损耗", $"{steps.Length - losses.Count} pending"),
            Warning = losses.Complete && excess > 0 ? Ui.T($"超出预算 {excess:F2} W", $"{excess:F2} W over budget") : null
        };
    }
}
