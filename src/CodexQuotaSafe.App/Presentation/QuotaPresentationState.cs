using System.Globalization;
using CodexQuotaSafe.Core;

namespace CodexQuotaSafe.App.Presentation;

public enum RateWindowStatus
{
    Normal,          // > 50%
    Warning,         // 20% <= x <= 50%
    Alert,           // < 20%
    UnknownOrInvalid // null or invalid
}

public enum LifecycleState
{
    InitialNoData,
    RefreshingNoData,
    RefreshingWithOldData,
    Success,
    FailedWithOldData,
    FailedNoData
}

public readonly record struct VisualColorDecision(
    string BrushKey,
    string ColorHex,
    byte R,
    byte G,
    byte B)
{
    public static readonly VisualColorDecision Purple = new("Brush.Accent.Purple", "#A78BFA", 167, 139, 250);
    public static readonly VisualColorDecision Amber = new("Brush.Status.Amber", "#FBBF24", 251, 191, 36);
    public static readonly VisualColorDecision Coral = new("Brush.Status.Coral", "#F87171", 248, 113, 113);
    public static readonly VisualColorDecision Neutral = new("Brush.Status.Neutral", "#9C95A6", 156, 149, 166);
}

public sealed record RateWindowPresentationState
{
    public RateWindow? RawWindow { get; init; }
    public bool IsValid { get; init; }
    public double? RemainingPercent { get; init; }
    public double? UsedPercent { get; init; }
    public double ProgressBarValue { get; init; }
    public RateWindowStatus Status { get; init; }
    public string StatusDescription { get; init; } = string.Empty;
    public string FormattedRemaining { get; init; } = string.Empty;
    public string FormattedDetail { get; init; } = string.Empty;
    public string FormattedMiniText { get; init; } = string.Empty;
    public VisualColorDecision VisualDecision { get; init; }

    public static RateWindowPresentationState FromRateWindow(RateWindow? window, string windowLabel)
    {
        if (window is null)
        {
            return new RateWindowPresentationState
            {
                RawWindow = null,
                IsValid = false,
                RemainingPercent = null,
                UsedPercent = null,
                ProgressBarValue = 0d,
                Status = RateWindowStatus.UnknownOrInvalid,
                StatusDescription = "数据未知",
                FormattedRemaining = "未知",
                FormattedDetail = "Codex 未返回该时间窗口",
                FormattedMiniText = $"{windowLabel} 未知",
                VisualDecision = VisualColorDecision.Neutral
            };
        }

        // Validate raw UsedPercent: NaN, Infinity, < 0, > 100
        if (double.IsNaN(window.UsedPercent) ||
            double.IsInfinity(window.UsedPercent) ||
            window.UsedPercent < 0d ||
            window.UsedPercent > 100d)
        {
            return new RateWindowPresentationState
            {
                RawWindow = window,
                IsValid = false,
                RemainingPercent = null,
                UsedPercent = null,
                ProgressBarValue = 0d,
                Status = RateWindowStatus.UnknownOrInvalid,
                StatusDescription = "数据无效",
                FormattedRemaining = "未知",
                FormattedDetail = "额度数据无效",
                FormattedMiniText = $"{windowLabel} 未知",
                VisualDecision = VisualColorDecision.Neutral
            };
        }

        var used = window.UsedPercent;
        var remaining = Math.Clamp(100d - used, 0d, 100d);

        RateWindowStatus status;
        string statusDesc;
        VisualColorDecision visual;

        if (remaining > 50d)
        {
            status = RateWindowStatus.Normal;
            statusDesc = "额度充足";
            visual = VisualColorDecision.Purple;
        }
        else if (remaining >= 20d)
        {
            status = RateWindowStatus.Warning;
            statusDesc = "额度适中";
            visual = VisualColorDecision.Amber;
        }
        else
        {
            status = RateWindowStatus.Alert;
            statusDesc = "额度紧张";
            visual = VisualColorDecision.Coral;
        }

        var resetText = window.ResetsAt is null
            ? "重置时间未提供"
            : $"重置：{window.ResetsAt.Value.ToLocalTime():MM-dd HH:mm}";

        return new RateWindowPresentationState
        {
            RawWindow = window,
            IsValid = true,
            RemainingPercent = remaining,
            UsedPercent = used,
            ProgressBarValue = remaining,
            Status = status,
            StatusDescription = statusDesc,
            FormattedRemaining = $"剩余 {remaining:0.#}%",
            FormattedDetail = $"已用 {used:0.#}% · {resetText}",
            FormattedMiniText = $"{windowLabel} {remaining:0.#}%",
            VisualDecision = visual
        };
    }
}

public sealed record QuotaPresentationModel
{
    public RateWindowPresentationState Current { get; init; } = null!;
    public RateWindowPresentationState Weekly { get; init; } = null!;
    public string CreditsText { get; init; } = string.Empty;
    public string ResetCreditsText { get; init; } = string.Empty;
    public string? PlanText { get; init; }
    public bool HasPlan => !string.IsNullOrWhiteSpace(PlanText);

    public LifecycleState Lifecycle { get; init; }
    public string StatusMessage { get; init; } = string.Empty;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public string? ErrorMessage { get; init; }
    public bool CanRefresh { get; init; }
    public bool IsStaleData { get; init; }

    public string MiniTooltip { get; init; } = string.Empty;
    public string MiniAccessibleName { get; init; } = string.Empty;
    public string? MiniWarningBadge { get; init; }

    public static QuotaPresentationModel Create(QuotaSnapshot? snapshot, bool isRefreshing, string? lastError)
    {
        var current = RateWindowPresentationState.FromRateWindow(snapshot?.Current, "短");
        var weekly = RateWindowPresentationState.FromRateWindow(snapshot?.Weekly, "周");

        var creditsText = snapshot switch
        {
            null => "未提供",
            { CreditsUnlimited: true } => "不限量",
            { CreditsRemaining: { } credits } => credits.ToString("0.##", CultureInfo.InvariantCulture),
            _ => "未提供"
        };

        var resetCreditsText = snapshot?.ResetCreditsAvailable is { } resets
            ? resets.ToString(CultureInfo.InvariantCulture)
            : "未提供";

        var planText = string.IsNullOrWhiteSpace(snapshot?.PlanType)
            ? null
            : snapshot.PlanType.Trim();

        LifecycleState lifecycle;
        string statusMessage;
        bool isStale = false;
        string? miniWarning = null;

        if (snapshot is null)
        {
            if (isRefreshing)
            {
                lifecycle = LifecycleState.RefreshingNoData;
                statusMessage = "正在通过官方 Codex 刷新…";
            }
            else if (lastError is not null)
            {
                lifecycle = LifecycleState.FailedNoData;
                statusMessage = "刷新失败，尚未取得数据";
            }
            else
            {
                lifecycle = LifecycleState.InitialNoData;
                statusMessage = "尚未取得额度数据";
            }
        }
        else
        {
            var updateTimeStr = snapshot.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            var shortTimeStr = snapshot.UpdatedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            if (isRefreshing)
            {
                lifecycle = LifecycleState.RefreshingWithOldData;
                statusMessage = $"正在刷新…（保留上次更新：{shortTimeStr}）";
                isStale = true;
            }
            else if (lastError is not null)
            {
                lifecycle = LifecycleState.FailedWithOldData;
                statusMessage = $"刷新失败（保留上次结果：{updateTimeStr}）";
                isStale = true;
                miniWarning = "旧数据";
            }
            else
            {
                lifecycle = LifecycleState.Success;
                statusMessage = $"上次更新：{updateTimeStr}";
            }
        }

        // Detailed quota summary for non-color presentation (R1)
        var currentSummary = current.IsValid
            ? $"短周期: 剩余 {current.RemainingPercent:0.#}%（{current.StatusDescription}）"
            : $"短周期: {current.FormattedRemaining}（{current.StatusDescription}）";

        var weeklySummary = weekly.IsValid
            ? $"周周期: 剩余 {weekly.RemainingPercent:0.#}%（{weekly.StatusDescription}）"
            : $"周周期: {weekly.FormattedRemaining}（{weekly.StatusDescription}）";

        var quotaSummary = $"{currentSummary} · {weeklySummary}";
        var miniAccessible = $"Codex 额度：{currentSummary}，{weeklySummary}";

        string miniTooltip;
        if (lifecycle == LifecycleState.FailedWithOldData && snapshot is not null)
        {
            var timeStr = snapshot.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            miniTooltip = $"{quotaSummary}\n显示上次成功结果（{timeStr}）\n刷新失败：{lastError}\n点击恢复完整窗口查看详情";
        }
        else if (isRefreshing)
        {
            if (snapshot is not null)
            {
                var shortTimeStr = snapshot.UpdatedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                miniTooltip = $"{quotaSummary}\n正在通过官方 Codex 刷新…（保留上次更新：{shortTimeStr}）\n点击恢复完整窗口";
            }
            else
            {
                miniTooltip = $"{quotaSummary}\n正在通过官方 Codex 刷新…\n点击恢复完整窗口";
            }
        }
        else if (snapshot is not null)
        {
            var timeStr = snapshot.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            miniTooltip = $"{quotaSummary}\n上次更新：{timeStr}\n点击恢复完整窗口";
        }
        else if (lastError is not null)
        {
            miniTooltip = $"{quotaSummary}\n刷新失败：{lastError}\n点击恢复完整窗口";
        }
        else
        {
            miniTooltip = $"{quotaSummary}\n尚未取得额度数据，点击恢复完整窗口";
        }

        return new QuotaPresentationModel
        {
            Current = current,
            Weekly = weekly,
            CreditsText = creditsText,
            ResetCreditsText = resetCreditsText,
            PlanText = planText,
            Lifecycle = lifecycle,
            StatusMessage = statusMessage,
            ErrorMessage = lastError,
            CanRefresh = !isRefreshing,
            IsStaleData = isStale,
            MiniTooltip = miniTooltip,
            MiniAccessibleName = miniAccessible,
            MiniWarningBadge = miniWarning
        };
    }
}
