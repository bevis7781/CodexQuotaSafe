using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Shell;
using CodexQuotaSafe.Core;

namespace CodexQuotaSafe.App;

public partial class MainWindow : System.Windows.Window
{
    private const double FullMinWidth = 390;
    private const double FullMinHeight = 500;
    private const double FullMaxWidth = 520;
    private const double FullMaxHeight = 720;
    private const double MiniWidth = 230;
    private const double MiniHeight = 52;

    private readonly QuotaMonitor _monitor;
    private bool _isMiniMode;
    private System.Windows.Rect _fullBounds;

    public MainWindow(QuotaMonitor monitor)
    {
        InitializeComponent();
        _monitor = monitor;
        _monitor.Changed += OnMonitorChanged;
        Loaded += OnLoaded;
        Closing += OnClosing;
        UpdateState();
    }

    private void OnLoaded(object sender, System.Windows.RoutedEventArgs eventArgs)
    {
        PositionFullWindow();
        ShowInTaskbar = true;
        WindowState = System.Windows.WindowState.Normal;
    }

    private void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
        if (System.Windows.Application.Current is App { IsShuttingDown: false })
        {
            eventArgs.Cancel = true;
            EnterMiniMode();
        }
    }

    private void OnMonitorChanged(object? sender, EventArgs eventArgs) =>
        Dispatcher.BeginInvoke(UpdateState);

    private void UpdateState()
    {
        var snapshot = _monitor.Snapshot;
        BindWindow(snapshot?.Current, CurrentProgress, CurrentPercentText, CurrentDetailText);
        BindWindow(snapshot?.Weekly, WeeklyProgress, WeeklyPercentText, WeeklyDetailText);
        PlanText.Text = string.IsNullOrWhiteSpace(snapshot?.PlanType) ? string.Empty : snapshot.PlanType;
        CreditsText.Text = snapshot switch
        {
            { CreditsUnlimited: true } => "不限量",
            { CreditsRemaining: { } credits } => credits.ToString("0.##", CultureInfo.InvariantCulture),
            _ => "未提供"
        };
        ResetCreditsText.Text = snapshot?.ResetCreditsAvailable is { } resets
            ? resets.ToString(CultureInfo.InvariantCulture)
            : "未提供";
        StatusText.Text = _monitor.IsRefreshing
            ? "正在通过官方 Codex 刷新…"
            : snapshot is null
                ? "尚未取得额度数据"
                : $"上次更新：{snapshot.UpdatedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
        ErrorText.Text = _monitor.LastError ?? string.Empty;
        RefreshButton.IsEnabled = !_monitor.IsRefreshing;

        var current = snapshot?.Current?.RemainingPercent;
        var weekly = snapshot?.Weekly?.RemainingPercent;
        MiniCurrentText.Text = $"短 {FormatPercent(current)}";
        MiniWeeklyText.Text = $"周 {FormatPercent(weekly)}";
        UpdateTaskbar(snapshot);
    }

    private void UpdateTaskbar(QuotaSnapshot? snapshot)
    {
        var current = snapshot?.Current?.RemainingPercent;
        var weekly = snapshot?.Weekly?.RemainingPercent;
        Title = snapshot is null
            ? "Codex 额度 - 等待数据"
            : $"Codex 额度｜短 {FormatPercent(current)} · 周 {FormatPercent(weekly)}";

        if (TaskbarItemInfo is null)
        {
            return;
        }

        TaskbarItemInfo.ProgressValue = Math.Clamp((current ?? 0) / 100d, 0, 1);
        TaskbarItemInfo.ProgressState = _isMiniMode
            ? TaskbarItemProgressState.None
            : _monitor.IsRefreshing
                ? TaskbarItemProgressState.Indeterminate
                : current is not null
                    ? TaskbarItemProgressState.Normal
                    : _monitor.LastError is not null
                        ? TaskbarItemProgressState.Error
                        : TaskbarItemProgressState.None;
    }

    private void EnterMiniMode()
    {
        if (_isMiniMode)
        {
            return;
        }

        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : Height;
        _fullBounds = new System.Windows.Rect(Left, Top, width, height);
        _isMiniMode = true;

        WindowState = System.Windows.WindowState.Normal;
        FullPanel.Visibility = System.Windows.Visibility.Collapsed;
        MiniPanel.Visibility = System.Windows.Visibility.Visible;
        ShowInTaskbar = false;
        ResizeMode = System.Windows.ResizeMode.NoResize;
        WindowStyle = System.Windows.WindowStyle.None;
        MinWidth = MiniWidth;
        MaxWidth = MiniWidth;
        MinHeight = MiniHeight;
        MaxHeight = MiniHeight;
        Width = MiniWidth;
        Height = MiniHeight;
        PositionMiniWindow();
        UpdateTaskbar(_monitor.Snapshot);
    }

    private void RestoreFullWindow()
    {
        if (!_isMiniMode)
        {
            WindowState = System.Windows.WindowState.Normal;
            Activate();
            return;
        }

        _isMiniMode = false;
        MiniPanel.Visibility = System.Windows.Visibility.Collapsed;
        FullPanel.Visibility = System.Windows.Visibility.Visible;
        MinWidth = FullMinWidth;
        MinHeight = FullMinHeight;
        MaxWidth = FullMaxWidth;
        MaxHeight = FullMaxHeight;
        ResizeMode = System.Windows.ResizeMode.CanResizeWithGrip;
        WindowStyle = System.Windows.WindowStyle.SingleBorderWindow;
        ShowInTaskbar = true;
        WindowState = System.Windows.WindowState.Normal;

        var width = _fullBounds.Width is >= FullMinWidth and <= FullMaxWidth ? _fullBounds.Width : 410;
        var height = _fullBounds.Height is >= FullMinHeight and <= FullMaxHeight ? _fullBounds.Height : 540;
        Width = width;
        Height = height;
        PositionWithinWorkArea(_fullBounds.Left, _fullBounds.Top);
        UpdateTaskbar(_monitor.Snapshot);
        Activate();
        Focus();
    }

    private void PositionFullWindow()
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, area.Right - Width - 14);
        Top = Math.Max(area.Top, area.Bottom - Height - 14);
    }

    private void PositionMiniWindow()
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, area.Right - Width - 14);
        Top = Math.Max(area.Top, area.Bottom - Height - 8);
    }

    private void PositionWithinWorkArea(double preferredLeft, double preferredTop)
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Clamp(preferredLeft, area.Left, Math.Max(area.Left, area.Right - Width));
        Top = Math.Clamp(preferredTop, area.Top, Math.Max(area.Top, area.Bottom - Height));
    }

    private static string FormatPercent(double? value) =>
        value is null ? "未知" : $"{value:0.#}%";

    private static void BindWindow(
        RateWindow? window,
        System.Windows.Controls.ProgressBar progress,
        System.Windows.Controls.TextBlock percent,
        System.Windows.Controls.TextBlock detail)
    {
        if (window is null)
        {
            progress.Value = 0;
            percent.Text = "未知";
            detail.Text = "Codex 未返回该时间窗口";
            return;
        }

        progress.Value = window.RemainingPercent;
        percent.Text = $"剩余 {window.RemainingPercent:0.#}%";
        var resetText = window.ResetsAt is null
            ? "重置时间未提供"
            : $"重置：{window.ResetsAt.Value.ToLocalTime():MM-dd HH:mm}";
        detail.Text = $"已用 {window.UsedPercent:0.#}% · {resetText}";
    }

    private async void RefreshButton_Click(object sender, System.Windows.RoutedEventArgs eventArgs) =>
        await _monitor.RefreshAsync();

    private async void MiniRefreshButton_Click(object sender, System.Windows.RoutedEventArgs eventArgs) =>
        await _monitor.RefreshAsync();

    private void MiniButton_Click(object sender, System.Windows.RoutedEventArgs eventArgs) => EnterMiniMode();

    private void MiniRestoreArea_MouseLeftButtonUp(object sender, MouseButtonEventArgs eventArgs)
    {
        if (eventArgs.ChangedButton == MouseButton.Left)
        {
            RestoreFullWindow();
        }
    }

    private void QuitButton_Click(object sender, System.Windows.RoutedEventArgs eventArgs) =>
        ((App)System.Windows.Application.Current).ShutdownSafely();
}
