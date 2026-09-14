using System.Globalization;
using CodexQuotaSafe.App.Presentation;
using CodexQuotaSafe.Core;
using Xunit;

namespace CodexQuotaSafe.Core.Tests;

public sealed class PresentationTests
{
    [Theory]
    [InlineData(100.0, 0.0, RateWindowStatus.Alert, "Brush.Status.Coral", "#F87171", "额度紧张")]
    [InlineData(80.1, 19.9, RateWindowStatus.Alert, "Brush.Status.Coral", "#F87171", "额度紧张")]
    [InlineData(80.0, 20.0, RateWindowStatus.Warning, "Brush.Status.Amber", "#FBBF24", "额度适中")]
    [InlineData(50.0, 50.0, RateWindowStatus.Warning, "Brush.Status.Amber", "#FBBF24", "额度适中")]
    [InlineData(49.9, 50.1, RateWindowStatus.Normal, "Brush.Accent.Purple", "#A78BFA", "额度充足")]
    [InlineData(0.0, 100.0, RateWindowStatus.Normal, "Brush.Accent.Purple", "#A78BFA", "额度充足")]
    public void RateWindow_RemainingThresholds_MapCorrectly(
        double usedPercent,
        double expectedRemaining,
        RateWindowStatus expectedStatus,
        string expectedBrushKey,
        string expectedColorHex,
        string expectedDescription)
    {
        var window = new RateWindow(usedPercent, 300, DateTimeOffset.UtcNow.AddHours(2));
        var state = RateWindowPresentationState.FromRateWindow(window, "短");

        Assert.True(state.IsValid);
        Assert.NotNull(state.RemainingPercent);
        Assert.Equal(expectedRemaining, state.RemainingPercent.Value, precision: 1);
        Assert.Equal(expectedRemaining, state.ProgressBarValue, precision: 1);
        Assert.Equal(expectedStatus, state.Status);
        Assert.Equal(expectedBrushKey, state.VisualDecision.BrushKey);
        Assert.Equal(expectedColorHex, state.VisualDecision.ColorHex);
        Assert.Equal(expectedDescription, state.StatusDescription);
        Assert.Equal($"短 {expectedRemaining:0.#}%", state.FormattedMiniText);
        Assert.Equal($"剩余 {expectedRemaining:0.#}%", state.FormattedRemaining);
    }

    [Fact]
    public void RateWindow_NullWindow_IsClassifiedAsUnknown()
    {
        var state = RateWindowPresentationState.FromRateWindow(null, "周");

        Assert.False(state.IsValid);
        Assert.Null(state.RemainingPercent);
        Assert.Null(state.UsedPercent);
        Assert.Equal(0d, state.ProgressBarValue);
        Assert.Equal(RateWindowStatus.UnknownOrInvalid, state.Status);
        Assert.Equal("Brush.Status.Neutral", state.VisualDecision.BrushKey);
        Assert.Equal("#9C95A6", state.VisualDecision.ColorHex);
        Assert.Equal("未知", state.FormattedRemaining);
        Assert.Equal("周 未知", state.FormattedMiniText);
        Assert.Equal("数据未知", state.StatusDescription);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-0.1)]
    [InlineData(-50.0)]
    [InlineData(100.1)]
    [InlineData(250.0)]
    public void RateWindow_InvalidRawUsedPercent_IsClassifiedAsInvalidWithoutTriggeringAlert(double invalidUsedPercent)
    {
        var window = new RateWindow(invalidUsedPercent, 300, null);
        var state = RateWindowPresentationState.FromRateWindow(window, "短");

        Assert.False(state.IsValid);
        Assert.Null(state.RemainingPercent);
        Assert.Null(state.UsedPercent);
        Assert.Equal(0d, state.ProgressBarValue);
        Assert.Equal(RateWindowStatus.UnknownOrInvalid, state.Status);
        Assert.Equal("Brush.Status.Neutral", state.VisualDecision.BrushKey);
        Assert.Equal("#9C95A6", state.VisualDecision.ColorHex);
        Assert.Equal("数据无效", state.StatusDescription);
        Assert.Equal("未知", state.FormattedRemaining);
        Assert.Equal("短 未知", state.FormattedMiniText);
    }

    [Fact]
    public void RateWindow_CurrentAndWeekly_EvaluateIndependentlyWithOppositeStates()
    {
        var now = DateTimeOffset.UtcNow;
        var currentWindow = new RateWindow(85.0, 300, now.AddHours(1)); // Remaining 15% -> Alert
        var weeklyWindow = new RateWindow(20.0, 10080, now.AddDays(4)); // Remaining 80% -> Normal

        var snapshot = new QuotaSnapshot(
            Current: currentWindow,
            Weekly: weeklyWindow,
            CreditsRemaining: 5.0,
            CreditsUnlimited: false,
            ResetCreditsAvailable: 1,
            PlanType: "plus",
            UpdatedAt: now);

        var model = QuotaPresentationModel.Create(snapshot, isRefreshing: false, lastError: null);

        Assert.Equal(RateWindowStatus.Alert, model.Current.Status);
        Assert.Equal("Brush.Status.Coral", model.Current.VisualDecision.BrushKey);
        Assert.Equal(15.0, model.Current.ProgressBarValue);

        Assert.Equal(RateWindowStatus.Normal, model.Weekly.Status);
        Assert.Equal("Brush.Accent.Purple", model.Weekly.VisualDecision.BrushKey);
        Assert.Equal(80.0, model.Weekly.ProgressBarValue);
    }

    [Fact]
    public void RateWindow_StateTransitionCycle_ClearsOldWarningOnRecovery()
    {
        // Sequence: Normal -> Coral -> Amber -> Normal -> Unknown/Invalid -> Normal
        var sequence = new (double? usedPercent, RateWindowStatus expectedStatus, string expectedBrushKey, string expectedColorHex)[]
        {
            (10.0, RateWindowStatus.Normal, "Brush.Accent.Purple", "#A78BFA"),
            (95.0, RateWindowStatus.Alert, "Brush.Status.Coral", "#F87171"),
            (65.0, RateWindowStatus.Warning, "Brush.Status.Amber", "#FBBF24"),
            (25.0, RateWindowStatus.Normal, "Brush.Accent.Purple", "#A78BFA"),
            (double.NaN, RateWindowStatus.UnknownOrInvalid, "Brush.Status.Neutral", "#9C95A6"),
            (5.0, RateWindowStatus.Normal, "Brush.Accent.Purple", "#A78BFA"),
        };

        foreach (var (usedPercent, expectedStatus, expectedBrushKey, expectedColorHex) in sequence)
        {
            RateWindow? window = usedPercent is null
                ? null
                : new RateWindow(usedPercent.Value, 300, null);

            var state = RateWindowPresentationState.FromRateWindow(window, "短");

            Assert.Equal(expectedStatus, state.Status);
            Assert.Equal(expectedBrushKey, state.VisualDecision.BrushKey);
            Assert.Equal(expectedColorHex, state.VisualDecision.ColorHex);

            if (expectedStatus == RateWindowStatus.Normal)
            {
                Assert.NotEqual("Brush.Status.Coral", state.VisualDecision.BrushKey);
                Assert.NotEqual("Brush.Status.Amber", state.VisualDecision.BrushKey);
                Assert.Equal("额度充足", state.StatusDescription);
            }
        }
    }

    [Fact]
    public void QuotaPresentationModel_FullAndMini_ShareIdenticalValuesAndSources()
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = new QuotaSnapshot(
            Current: new RateWindow(35.0, 300, now.AddHours(2)),
            Weekly: new RateWindow(75.0, 10080, now.AddDays(2)),
            CreditsRemaining: 10.0,
            CreditsUnlimited: false,
            ResetCreditsAvailable: 0,
            PlanType: "team",
            UpdatedAt: now);

        var model = QuotaPresentationModel.Create(snapshot, isRefreshing: false, lastError: null);

        // Current: Used 35%, Remaining 65% (Normal, Purple)
        Assert.Equal("剩余 65%", model.Current.FormattedRemaining);
        Assert.Equal("短 65%", model.Current.FormattedMiniText);
        Assert.Equal("Brush.Accent.Purple", model.Current.VisualDecision.BrushKey);

        // Weekly: Used 75%, Remaining 25% (Warning, Amber)
        Assert.Equal("剩余 25%", model.Weekly.FormattedRemaining);
        Assert.Equal("周 25%", model.Weekly.FormattedMiniText);
        Assert.Equal("Brush.Status.Amber", model.Weekly.VisualDecision.BrushKey);
    }

    [Fact]
    public void QuotaPresentationModel_LifecycleStates_CoversAllCombinations()
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = new QuotaSnapshot(
            Current: new RateWindow(40.0, 300, null),
            Weekly: new RateWindow(30.0, 10080, null),
            CreditsRemaining: null,
            CreditsUnlimited: true,
            ResetCreditsAvailable: 2,
            PlanType: "pro",
            UpdatedAt: now);

        // 1. InitialNoData
        var m1 = QuotaPresentationModel.Create(null, isRefreshing: false, lastError: null);
        Assert.Equal(LifecycleState.InitialNoData, m1.Lifecycle);
        Assert.Equal("尚未取得额度数据", m1.StatusMessage);
        Assert.False(m1.HasError);
        Assert.False(m1.IsStaleData);
        Assert.True(m1.CanRefresh);

        // 2. RefreshingNoData
        var m2 = QuotaPresentationModel.Create(null, isRefreshing: true, lastError: null);
        Assert.Equal(LifecycleState.RefreshingNoData, m2.Lifecycle);
        Assert.Equal("正在通过官方 Codex 刷新…", m2.StatusMessage);
        Assert.False(m2.CanRefresh);

        // 3. RefreshingWithOldData (R3: Local timezone dynamic formatting)
        var m3 = QuotaPresentationModel.Create(snapshot, isRefreshing: true, lastError: null);
        Assert.Equal(LifecycleState.RefreshingWithOldData, m3.Lifecycle);
        Assert.Contains("正在刷新…", m3.StatusMessage);
        var expectedShortTime = now.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Assert.Contains(expectedShortTime, m3.StatusMessage);
        Assert.True(m3.IsStaleData);
        Assert.False(m3.CanRefresh);

        // 4. Success (R3: Local timezone dynamic formatting)
        var m4 = QuotaPresentationModel.Create(snapshot, isRefreshing: false, lastError: null);
        Assert.Equal(LifecycleState.Success, m4.Lifecycle);
        var expectedFullTime = now.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        Assert.Equal($"上次更新：{expectedFullTime}", m4.StatusMessage);
        Assert.False(m4.HasError);
        Assert.False(m4.IsStaleData);
        Assert.True(m4.CanRefresh);

        // 5. FailedWithOldData (R3: Local timezone dynamic formatting, retains old quota, does not fake time)
        var m5 = QuotaPresentationModel.Create(snapshot, isRefreshing: false, lastError: "RPC timeout after 30s");
        Assert.Equal(LifecycleState.FailedWithOldData, m5.Lifecycle);
        Assert.Contains("刷新失败（保留上次结果：", m5.StatusMessage);
        Assert.Contains(expectedFullTime, m5.StatusMessage);
        Assert.True(m5.HasError);
        Assert.Equal("RPC timeout after 30s", m5.ErrorMessage);
        Assert.True(m5.IsStaleData);
        Assert.Equal("旧数据", m5.MiniWarningBadge);
        Assert.Contains("显示上次成功结果", m5.MiniTooltip);
        Assert.Contains(expectedFullTime, m5.MiniTooltip);
        Assert.True(m5.CanRefresh);

        // 6. FailedNoData
        var m6 = QuotaPresentationModel.Create(null, isRefreshing: false, lastError: "Official CLI not found");
        Assert.Equal(LifecycleState.FailedNoData, m6.Lifecycle);
        Assert.Equal("刷新失败，尚未取得数据", m6.StatusMessage);
        Assert.True(m6.HasError);
        Assert.Equal("Official CLI not found", m6.ErrorMessage);
        Assert.False(m6.IsStaleData);
        Assert.True(m6.CanRefresh);
    }

    [Fact]
    public void MiniMode_NonColorStatus_CoversAllRequiredScenarios()
    {
        var now = DateTimeOffset.UtcNow;
        var fullTimeStr = now.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        // Scenario 1: Short 12% (Alert), Weekly 80% (Normal)
        var s1 = new QuotaSnapshot(
            Current: new RateWindow(88.0, 300, null),
            Weekly: new RateWindow(20.0, 10080, null),
            CreditsRemaining: null,
            CreditsUnlimited: false,
            ResetCreditsAvailable: null,
            PlanType: null,
            UpdatedAt: now);
        var m1 = QuotaPresentationModel.Create(s1, false, null);
        Assert.Contains("短周期: 剩余 12%（额度紧张）", m1.MiniTooltip);
        Assert.Contains("周周期: 剩余 80%（额度充足）", m1.MiniTooltip);
        Assert.Contains(fullTimeStr, m1.MiniTooltip);
        Assert.Contains("短周期: 剩余 12%（额度紧张）", m1.MiniAccessibleName);
        Assert.Contains("周周期: 剩余 80%（额度充足）", m1.MiniAccessibleName);

        // Scenario 2: Short 80% (Normal), Weekly 12% (Alert)
        var s2 = new QuotaSnapshot(
            Current: new RateWindow(20.0, 300, null),
            Weekly: new RateWindow(88.0, 10080, null),
            CreditsRemaining: null,
            CreditsUnlimited: false,
            ResetCreditsAvailable: null,
            PlanType: null,
            UpdatedAt: now);
        var m2 = QuotaPresentationModel.Create(s2, false, null);
        Assert.Contains("短周期: 剩余 80%（额度充足）", m2.MiniTooltip);
        Assert.Contains("周周期: 剩余 12%（额度紧张）", m2.MiniTooltip);
        Assert.Contains("短周期: 剩余 80%（额度充足）", m2.MiniAccessibleName);
        Assert.Contains("周周期: 剩余 12%（额度紧张）", m2.MiniAccessibleName);

        // Scenario 3: Amber (35%) and Coral (15%)
        var s3 = new QuotaSnapshot(
            Current: new RateWindow(65.0, 300, null), // 35% -> Amber (额度适中)
            Weekly: new RateWindow(85.0, 10080, null), // 15% -> Coral (额度紧张)
            CreditsRemaining: null,
            CreditsUnlimited: false,
            ResetCreditsAvailable: null,
            PlanType: null,
            UpdatedAt: now);
        var m3 = QuotaPresentationModel.Create(s3, false, null);
        Assert.Contains("短周期: 剩余 35%（额度适中）", m3.MiniTooltip);
        Assert.Contains("周周期: 剩余 15%（额度紧张）", m3.MiniTooltip);

        // Scenario 4: One window unknown or invalid (never described as "额度充足")
        var s4 = new QuotaSnapshot(
            Current: null,
            Weekly: new RateWindow(double.NaN, 10080, null),
            CreditsRemaining: null,
            CreditsUnlimited: false,
            ResetCreditsAvailable: null,
            PlanType: null,
            UpdatedAt: now);
        var m4 = QuotaPresentationModel.Create(s4, false, null);
        Assert.Contains("短周期: 未知（数据未知）", m4.MiniTooltip);
        Assert.Contains("周周期: 未知（数据无效）", m4.MiniTooltip);
        Assert.DoesNotContain("额度充足", m4.MiniTooltip);

        // Scenario 5: Low quota with refresh failure retaining old data
        var s5 = new QuotaSnapshot(
            Current: new RateWindow(85.0, 300, null),
            Weekly: new RateWindow(70.0, 10080, null),
            CreditsRemaining: null,
            CreditsUnlimited: false,
            ResetCreditsAvailable: null,
            PlanType: null,
            UpdatedAt: now);
        var m5 = QuotaPresentationModel.Create(s5, false, "网络中断连接被拒绝");
        Assert.Contains("短周期: 剩余 15%（额度紧张）", m5.MiniTooltip);
        Assert.Contains("周周期: 剩余 30%（额度适中）", m5.MiniTooltip);
        Assert.Contains("显示上次成功结果", m5.MiniTooltip);
        Assert.Contains(fullTimeStr, m5.MiniTooltip);
        Assert.Contains("刷新失败：网络中断连接被拒绝", m5.MiniTooltip);

        // Scenario 6: Recovery to normal clears old warning descriptions
        var s6 = new QuotaSnapshot(
            Current: new RateWindow(10.0, 300, null),
            Weekly: new RateWindow(15.0, 10080, null),
            CreditsRemaining: null,
            CreditsUnlimited: false,
            ResetCreditsAvailable: null,
            PlanType: null,
            UpdatedAt: now);
        var m6 = QuotaPresentationModel.Create(s6, false, null);
        Assert.Contains("短周期: 剩余 90%（额度充足）", m6.MiniTooltip);
        Assert.Contains("周周期: 剩余 85%（额度充足）", m6.MiniTooltip);
        Assert.DoesNotContain("额度紧张", m6.MiniTooltip);
        Assert.DoesNotContain("额度适中", m6.MiniTooltip);
    }

    [Fact]
    public void QuotaPresentationModel_CreditsAndResetCoupons_DistinguishesZeroUnlimitedAndMissing()
    {
        var now = DateTimeOffset.UtcNow;

        // Case A: Credits unlimited, reset coupons 0
        var s1 = new QuotaSnapshot(null, null, CreditsRemaining: null, CreditsUnlimited: true, ResetCreditsAvailable: 0, PlanType: null, UpdatedAt: now);
        var m1 = QuotaPresentationModel.Create(s1, false, null);
        Assert.Equal("不限量", m1.CreditsText);
        Assert.Equal("0", m1.ResetCreditsText);
        Assert.False(m1.HasPlan);

        // Case B: Credits 0, reset coupons 3, plan "plus"
        var s2 = new QuotaSnapshot(null, null, CreditsRemaining: 0.0, CreditsUnlimited: false, ResetCreditsAvailable: 3, PlanType: "plus", UpdatedAt: now);
        var m2 = QuotaPresentationModel.Create(s2, false, null);
        Assert.Equal("0", m2.CreditsText);
        Assert.Equal("3", m2.ResetCreditsText);
        Assert.True(m2.HasPlan);
        Assert.Equal("plus", m2.PlanText);

        // Case C: Credits missing (null), reset coupons missing (null), plan whitespace
        var s3 = new QuotaSnapshot(null, null, CreditsRemaining: null, CreditsUnlimited: false, ResetCreditsAvailable: null, PlanType: "   ", UpdatedAt: now);
        var m3 = QuotaPresentationModel.Create(s3, false, null);
        Assert.Equal("未提供", m3.CreditsText);
        Assert.Equal("未提供", m3.ResetCreditsText);
        Assert.False(m3.HasPlan);
    }
}
