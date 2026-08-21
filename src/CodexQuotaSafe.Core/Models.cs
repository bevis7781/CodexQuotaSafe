namespace CodexQuotaSafe.Core;

public sealed record RateWindow(
    double UsedPercent,
    int? WindowMinutes,
    DateTimeOffset? ResetsAt)
{
    public double RemainingPercent => Math.Clamp(100d - UsedPercent, 0d, 100d);
}

public sealed record QuotaSnapshot(
    RateWindow? Current,
    RateWindow? Weekly,
    double? CreditsRemaining,
    bool CreditsUnlimited,
    long? ResetCreditsAvailable,
    string? PlanType,
    DateTimeOffset UpdatedAt);
