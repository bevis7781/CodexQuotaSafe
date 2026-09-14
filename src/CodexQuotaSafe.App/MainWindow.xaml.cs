using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using CodexQuotaSafe.App.Presentation;
using CodexQuotaSafe.Core;
using Brush = System.Windows.Media.Brush;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Application = System.Windows.Application;
using SystemColors = System.Windows.SystemColors;

namespace CodexQuotaSafe.App;

public partial class MainWindow : Window
{
    private const double FullMinWidth = 390;
    private const double FullMinHeight = 500;
    private const double FullMaxWidth = 520;
    private const double FullMaxHeight = 720;
    private const double MiniWidth = 230;
    private const double MiniHeight = 52;

    private readonly QuotaMonitor _monitor;
    private bool _isMiniMode;
    private Rect _fullBounds;

    public MainWindow(QuotaMonitor monitor)
    {
        InitializeComponent();
        _monitor = monitor;
        _monitor.Changed += OnMonitorChanged;
        Loaded += OnLoaded;
        Closing += OnClosing;

        AutomationProperties.SetName(MiniRestoreArea, "恢复完整窗口");
        AutomationProperties.SetName(MiniRefreshButton, "立即刷新");

        UpdateState();
    }

    private void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        PositionFullWindow();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
    }

    private void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
        if (Application.Current is CodexQuotaSafe.App.App { IsShuttingDown: false })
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
        var model = QuotaPresentationModel.Create(snapshot, _monitor.IsRefreshing, _monitor.LastError);

        ApplyPresentationModel(model);
        UpdateTaskbar(snapshot, model);
    }

    private void ApplyPresentationModel(QuotaPresentationModel model)
    {
        // Short-cycle Quota
        var currentBrush = GetBrush(model.Current.VisualDecision.BrushKey);
        CurrentPercentText.Text = model.Current.FormattedRemaining;
        CurrentPercentText.Foreground = currentBrush;
        CurrentProgress.Value = model.Current.ProgressBarValue;
        CurrentProgress.Foreground = currentBrush;
        CurrentStatusText.Text = model.Current.StatusDescription;
        CurrentStatusText.Foreground = currentBrush;
        CurrentDetailText.Text = model.Current.FormattedDetail;

        // Weekly Quota
        var weeklyBrush = GetBrush(model.Weekly.VisualDecision.BrushKey);
        WeeklyPercentText.Text = model.Weekly.FormattedRemaining;
        WeeklyPercentText.Foreground = weeklyBrush;
        WeeklyProgress.Value = model.Weekly.ProgressBarValue;
        WeeklyProgress.Foreground = weeklyBrush;
        WeeklyStatusText.Text = model.Weekly.StatusDescription;
        WeeklyStatusText.Foreground = weeklyBrush;
        WeeklyDetailText.Text = model.Weekly.FormattedDetail;

        // Plan
        if (model.HasPlan)
        {
            PlanBadge.Visibility = Visibility.Visible;
            PlanText.Text = model.PlanText!;
        }
        else
        {
            PlanBadge.Visibility = Visibility.Collapsed;
            PlanText.Text = string.Empty;
        }

        // Auxiliary Data
        CreditsText.Text = model.CreditsText;
        ResetCreditsText.Text = model.ResetCreditsText;

        // Status Message & Error
        StatusText.Text = model.StatusMessage;
        if (model.HasError)
        {
            ErrorBorder.Visibility = Visibility.Visible;
            ErrorText.Text = model.ErrorMessage!;
        }
        else
        {
            ErrorBorder.Visibility = Visibility.Collapsed;
            ErrorText.Text = string.Empty;
        }

        // Action Buttons
        RefreshButton.IsEnabled = model.CanRefresh;
        MiniRefreshButton.IsEnabled = model.CanRefresh;

        // Mini Mode Elements
        MiniCurrentText.Text = model.Current.FormattedMiniText;
        MiniCurrentText.Foreground = currentBrush;
        MiniWeeklyText.Text = model.Weekly.FormattedMiniText;
        MiniWeeklyText.Foreground = weeklyBrush;
        MiniRestoreArea.ToolTip = model.MiniTooltip;
        AutomationProperties.SetName(MiniRestoreArea, model.MiniAccessibleName);
        AutomationProperties.SetHelpText(MiniRestoreArea, model.MiniTooltip);

        if (model.MiniWarningBadge is not null)
        {
            MiniStaleBadge.Visibility = Visibility.Visible;
            MiniStaleBadgeText.Text = model.MiniWarningBadge;
        }
        else
        {
            MiniStaleBadge.Visibility = Visibility.Collapsed;
        }
    }

    private Brush GetBrush(string resourceKey) =>
        TryFindResource(resourceKey) as Brush ?? SystemColors.ControlTextBrush;

    private void UpdateTaskbar(QuotaSnapshot? snapshot, QuotaPresentationModel model)
    {
        var current = snapshot?.Current?.RemainingPercent;
        Title = snapshot is null
            ? "Codex 额度 - 等待数据"
            : $"Codex 额度｜{model.Current.FormattedMiniText} · {model.Weekly.FormattedMiniText}";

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
        _fullBounds = new Rect(Left, Top, width, height);
        _isMiniMode = true;

        WindowState = WindowState.Normal;
        FullPanel.Visibility = Visibility.Collapsed;
        MiniPanel.Visibility = Visibility.Visible;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        MinWidth = MiniWidth;
        MaxWidth = MiniWidth;
        MinHeight = MiniHeight;
        MaxHeight = MiniHeight;
        Width = MiniWidth;
        Height = MiniHeight;
        PositionMiniWindow();

        var snapshot = _monitor.Snapshot;
        var model = QuotaPresentationModel.Create(snapshot, _monitor.IsRefreshing, _monitor.LastError);
        UpdateTaskbar(snapshot, model);
    }

    private void RestoreFullWindow()
    {
        if (!_isMiniMode)
        {
            WindowState = WindowState.Normal;
            Activate();
            return;
        }

        _isMiniMode = false;
        MiniPanel.Visibility = Visibility.Collapsed;
        FullPanel.Visibility = Visibility.Visible;
        MinWidth = FullMinWidth;
        MinHeight = FullMinHeight;
        MaxWidth = FullMaxWidth;
        MaxHeight = FullMaxHeight;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;

        var width = _fullBounds.Width is >= FullMinWidth and <= FullMaxWidth ? _fullBounds.Width : 410;
        var height = _fullBounds.Height is >= FullMinHeight and <= FullMaxHeight ? _fullBounds.Height : 540;
        Width = width;
        Height = height;
        PositionWithinWorkArea(_fullBounds.Left, _fullBounds.Top);

        var snapshot = _monitor.Snapshot;
        var model = QuotaPresentationModel.Create(snapshot, _monitor.IsRefreshing, _monitor.LastError);
        UpdateTaskbar(snapshot, model);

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

    private async void RefreshButton_Click(object sender, RoutedEventArgs eventArgs) =>
        await _monitor.RefreshAsync();

    private async void MiniRefreshButton_Click(object sender, RoutedEventArgs eventArgs) =>
        await _monitor.RefreshAsync();

    private void MiniButton_Click(object sender, RoutedEventArgs eventArgs) => EnterMiniMode();

    private void MiniRestoreArea_MouseLeftButtonUp(object sender, MouseButtonEventArgs eventArgs)
    {
        if (eventArgs.ChangedButton == MouseButton.Left)
        {
            RestoreFullWindow();
        }
    }

    private void MiniRestoreArea_KeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key is Key.Enter or Key.Space)
        {
            eventArgs.Handled = true;
            RestoreFullWindow();
        }
    }

    private void QuitButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        if (Application.Current is CodexQuotaSafe.App.App app)
        {
            app.ShutdownSafely();
        }
        else
        {
            Application.Current?.Shutdown();
        }
    }
}
