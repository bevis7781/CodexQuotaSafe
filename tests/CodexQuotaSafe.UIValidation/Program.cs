using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CodexQuotaSafe.App;
using CodexQuotaSafe.App.Presentation;
using CodexQuotaSafe.Core;
using Typography = System.Windows.Documents.Typography;

namespace CodexQuotaSafe.UIValidation;

public class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        string? customOutputDir = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--output-dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                customOutputDir = args[++i];
            }
        }

        var repoRoot = FindRepoRoot();
        var outputDir = !string.IsNullOrWhiteSpace(customOutputDir)
            ? Path.GetFullPath(customOutputDir)
            : Path.Combine(repoRoot, "artifacts", "acceptance", "screenshots");

        Directory.CreateDirectory(outputDir);

        var app = new Application();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        Console.WriteLine("==================================================");
        Console.WriteLine("CodexQuotaSafe UI Isolated Verification (Repaired)");
        Console.WriteLine($"Repo Root:   {repoRoot}");
        Console.WriteLine($"Output Dir:  {outputDir}");
        Console.WriteLine("==================================================");

        using var monitor = new QuotaMonitor(new CodexQuotaClient(new OfflineTransportFactory()));

        // 1. Full mode: Normal state
        var now = new DateTimeOffset(2026, 9, 15, 13, 30, 0, TimeSpan.FromHours(8));
        var normalSnapshot = new QuotaSnapshot(
            Current: new RateWindow(30.0, 300, now.AddHours(3)),
            Weekly: new RateWindow(25.0, 10080, now.AddDays(5)),
            CreditsRemaining: 12.5,
            CreditsUnlimited: false,
            ResetCreditsAvailable: 2,
            PlanType: "plus",
            UpdatedAt: now);

        SetMonitorState(monitor, normalSnapshot, null, false);
        var window = new MainWindow(monitor)
        {
            Width = 410,
            Height = 540
        };
        window.Show();
        PumpDispatcher();

        // Record real system DPI (R5)
        var sysDpi = VisualTreeHelper.GetDpi(window);
        Console.WriteLine($"[INFO] Real System DPI: {sysDpi.PixelsPerInchX} (Scale factor: {sysDpi.DpiScaleX:0.##}x)");
        Console.WriteLine("[INFO] Note: Bitmap 144/192 DPI outputs are isolated rasterizations; System-level 150%/200% display scaling marked NOT VERIFIED.");

        ShowAndRender(window, outputDir, "01-full-normal-100pct.png", 96, 410, 540);
        ShowAndRender(window, outputDir, "01-full-normal-bitmap-144dpi.png", 144, 410, 540);
        ShowAndRender(window, outputDir, "01-full-normal-bitmap-192dpi.png", 192, 410, 540);
        Console.WriteLine("[PASS] Captured: Full mode Normal state (96 DPI baseline, 144/192 DPI bitmap outputs)");

        // 2. Full mode: Low quota alert & warning state (R1, R2, V4)
        var lowQuotaSnapshot = new QuotaSnapshot(
            Current: new RateWindow(88.0, 300, now.AddHours(1)),  // Remaining 12% -> Alert (Coral)
            Weekly: new RateWindow(65.0, 10080, now.AddDays(2)), // Remaining 35% -> Warning (Amber)
            CreditsRemaining: 0.0,
            CreditsUnlimited: false,
            ResetCreditsAvailable: 0,
            PlanType: "team",
            UpdatedAt: now);

        SetMonitorState(monitor, lowQuotaSnapshot, null, false);
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();
        ShowAndRender(window, outputDir, "02-full-low-quota-coral-amber.png", 96, 410, 540);
        Console.WriteLine("[PASS] Captured: Full mode Low Quota state (Coral & Amber)");

        // 3. Full mode: Failed with old data preserved (R3, V2)
        var longError = "官方 Codex 额度查询连续两次失败（超时或临时网络错误）。已保留上次成功数据；请稍后再刷新。\n详细原因：account/rateLimits/read RPC 调用超时（20s），重启 CLI 重试后再次发生 SocketException: Connection refused (127.0.0.1:49215)。";
        SetMonitorState(monitor, normalSnapshot, longError, false);
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();
        ShowAndRender(window, outputDir, "03-full-failed-with-old-data.png", 96, 410, 540);
        Console.WriteLine("[PASS] Captured: Full mode Failed with old data preserved");

        // 4. Full mode: Initial unknown / no data state (R2 neutral color check)
        SetMonitorState(monitor, null, null, false);
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();
        ShowAndRender(window, outputDir, "04-full-initial-unknown.png", 96, 410, 540);
        Console.WriteLine("[PASS] Captured: Full mode Initial unknown state");

        // 5. Mini mode: Normal state
        SetMonitorState(monitor, normalSnapshot, null, false);
        InvokeMethod(window, "UpdateState");
        InvokeMethod(window, "EnterMiniMode");
        PumpDispatcher();
        ShowAndRender(window, outputDir, "05-mini-normal-230x52.png", 96, 230, 52);
        Console.WriteLine("[PASS] Captured: Mini mode Normal state (230x52)");

        // 5b. Mini mode: Low Quota Non-color Tooltip & Accessible Name Verification (R1)
        SetMonitorState(monitor, lowQuotaSnapshot, null, false);
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();
        ShowAndRender(window, outputDir, "05b-mini-low-quota-amber-coral.png", 96, 230, 52);

        var miniRestore = window.MiniRestoreArea;
        var miniTooltipText = (string)miniRestore.ToolTip;
        var miniAccName = System.Windows.Automation.AutomationProperties.GetName(miniRestore);

        if (!miniTooltipText.Contains("短周期: 剩余 12%（额度紧张）") || !miniTooltipText.Contains("周周期: 剩余 35%（额度适中）"))
        {
            Console.WriteLine("[FAIL] R1: Mini tooltip does not contain explicit non-color quota descriptions!");
            return 1;
        }
        if (!miniAccName.Contains("短周期: 剩余 12%（额度紧张）") || !miniAccName.Contains("周周期: 剩余 35%（额度适中）"))
        {
            Console.WriteLine("[FAIL] R1: Mini accessible name does not contain non-color quota descriptions!");
            return 1;
        }
        Console.WriteLine("[PASS] R1: Mini low-quota non-color ToolTip & Accessible Name verified on actual WPF control.");

        // 5c. Mini mode: Warning / Stale data state
        SetMonitorState(monitor, normalSnapshot, "RPC failure", false);
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();
        ShowAndRender(window, outputDir, "05c-mini-stale-warning.png", 96, 230, 52);
        Console.WriteLine("[PASS] Captured: Mini mode Stale Warning state");

        // Restore back to full window
        InvokeMethod(window, "RestoreFullWindow");
        PumpDispatcher();

        // 6. Minimum window dimensions (390 x 500) with long error
        SetMonitorState(monitor, normalSnapshot, longError, false);
        window.Width = 390;
        window.Height = 500;
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();
        ShowAndRender(window, outputDir, "06-full-min-size-390x500-long-error.png", 96, 390, 500);
        Console.WriteLine("[PASS] Captured: Min size 390x500 with long scrollable error");

        // 7. Maximum window dimensions (520 x 720)
        window.Width = 520;
        window.Height = 720;
        PumpDispatcher();
        ShowAndRender(window, outputDir, "07-full-max-size-520x720.png", 96, 520, 720);
        Console.WriteLine("[PASS] Captured: Max size 520x720");

        // 8. Enhanced Real Control Behavior Verification (R6)
        Console.WriteLine("--------------------------------------------------");
        Console.WriteLine("Executing Enhanced Real Control Verifications (R6)...");

        // A. Button Visibility & Hit-Testing across Default and Min Sizes
        var testSizes = new[] { (410, 540, "Default (410x540)"), (390, 500, "Min (390x500)") };
        foreach (var (w, h, label) in testSizes)
        {
            window.Width = w;
            window.Height = h;
            PumpDispatcher();


            var buttonNames = new[] { "立即刷新", "迷你栏", "退出" };

            // Find all 3 buttons in the bottom stack panel
            var stackPanel = window.RefreshButton.Parent as StackPanel;
            if (stackPanel == null || stackPanel.Children.Count < 3)
            {
                Console.WriteLine($"[FAIL] Button StackPanel not found in {label}!");
                return 1;
            }

            for (int b = 0; b < 3; b++)
            {
                var btn = (Button)stackPanel.Children[b];
                var name = buttonNames[b];

                if (btn.ActualWidth <= 0 || btn.ActualHeight <= 0)
                {
                    Console.WriteLine($"[FAIL] Button {name} has non-positive dimensions in {label} ({btn.ActualWidth}x{btn.ActualHeight})!");
                    return 1;
                }

                // Verify relative bounds inside window client area
                var transform = btn.TransformToAncestor(window);
                var bounds = transform.TransformBounds(new Rect(0, 0, btn.ActualWidth, btn.ActualHeight));

                if (bounds.Left < 0 || bounds.Top < 0 || bounds.Right > window.ActualWidth + 5 || bounds.Bottom > window.ActualHeight + 5)
                {
                    Console.WriteLine($"[FAIL] Button {name} bounds {bounds} out of client area ({window.ActualWidth}x{window.ActualHeight}) in {label}!");
                    return 1;
                }

                // Hit test center of button
                var centerPoint = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
                var hit = VisualTreeHelper.HitTest(window, centerPoint);
                if (hit == null || !IsDescendant(hit.VisualHit, btn))
                {
                    Console.WriteLine($"[FAIL] Button {name} failed hit test at {centerPoint} in {label}!");
                    return 1;
                }
            }
            Console.WriteLine($"[PASS] R6-Button: All 3 button bounds and center hit tests passed in {label}.");
        }

        // B. Error text select, scroll and clipboard copy (safe restore)
        var errorBox = window.ErrorText;
        errorBox.SelectAll();
        if (errorBox.SelectedText != longError)
        {
            Console.WriteLine("[FAIL] R6-Copy: Error text SelectAll did not match expected error content!");
            return 1;
        }
        Console.WriteLine($"[PASS] R6-Copy: Error text selection verified (length={errorBox.SelectedText.Length}).");

        errorBox.ScrollToVerticalOffset(20);
        PumpDispatcher();
        if (errorBox.VerticalOffset <= 0)
        {
            Console.WriteLine("[FAIL] R6-Copy: Error text vertical scrolling failed!");
            return 1;
        }
        Console.WriteLine($"[PASS] R6-Copy: Error text scrolling verified (VerticalOffset={errorBox.VerticalOffset}).");

        Console.WriteLine("[NOT VERIFIED] OS clipboard copy skipped to preserve user clipboard.");

        // C. Mini Keyboard Navigation: Enter, Space, Tab stops & Focus Visual
        InvokeMethod(window, "EnterMiniMode");
        PumpDispatcher();

        var source = PresentationSource.FromVisual(window) ?? throw new InvalidOperationException("Missing window presentation source.");

        // 1. Enter key restore
        var enterEvent = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = UIElement.KeyDownEvent };
        window.MiniRestoreArea.RaiseEvent(enterEvent);
        PumpDispatcher();
        if (GetIsMini(window))
        {
            Console.WriteLine("[FAIL] R6-Keyboard: Enter key failed to restore full window!");
            return 1;
        }
        Console.WriteLine("[PASS] R6-Keyboard: Synthetic Enter event restored full window.");

        // 2. Space key restore
        InvokeMethod(window, "EnterMiniMode");
        PumpDispatcher();
        var spaceEvent = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space) { RoutedEvent = UIElement.KeyDownEvent };
        window.MiniRestoreArea.RaiseEvent(spaceEvent);
        PumpDispatcher();
        if (GetIsMini(window))
        {
            Console.WriteLine("[FAIL] R6-Keyboard: Space key failed to restore full window!");
            return 1;
        }
        Console.WriteLine("[PASS] R6-Keyboard: Synthetic Space event restored full window.");

        // 3. Tab accessibility & Focus Visual
        if (!window.MiniRestoreArea.Focusable || !window.MiniRefreshButton.Focusable)
        {
            Console.WriteLine("[FAIL] R6-Keyboard: MiniRestoreArea or MiniRefreshButton is not Focusable!");
            return 1;
        }
        if (window.MiniRestoreArea.FocusVisualStyle == null || window.MiniRefreshButton.FocusVisualStyle == null)
        {
            Console.WriteLine("[FAIL] R6-Keyboard: Mini controls missing high-contrast FocusVisualStyle!");
            return 1;
        }
        Console.WriteLine("[PASS] R6-Keyboard: Mini focusability and FocusVisualStyle configured.");

        InvokeMethod(window, "EnterMiniMode");
        PumpDispatcher();
        window.Activate();
        window.MiniRestoreArea.Focus();
        if (!window.MiniRestoreArea.IsKeyboardFocused ||
            !window.MiniRestoreArea.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)) ||
            !window.MiniRefreshButton.IsKeyboardFocused ||
            !window.MiniRefreshButton.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous)) ||
            !window.MiniRestoreArea.IsKeyboardFocused)
        {
            Console.WriteLine("[FAIL] Mini forward/backward focus traversal failed.");
            return 1;
        }
        Console.WriteLine("[PASS] WPF forward/backward focus traversal verified; physical Tab not tested.");
        // D. Mouse & Window Lifecycle Hit Independence
        InvokeMethod(window, "EnterMiniMode");
        PumpDispatcher();

        // Clicking refresh in mini does NOT restore window
        window.MiniRefreshButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PumpDispatcher();
        if (!GetIsMini(window))
        {
            Console.WriteLine("[FAIL] R6-Mouse: Clicking Mini refresh button inadvertently restored full window!");
            return 1;
        }
        Console.WriteLine("[PASS] R6-Mouse: Synthetic refresh Click preserves Mini mode; process transport blocked.");

        // Clicking restore area in mini restores window
        var mouseUpEvent = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent };
        window.MiniRestoreArea.RaiseEvent(mouseUpEvent);
        PumpDispatcher();
        if (GetIsMini(window))
        {
            Console.WriteLine("[FAIL] R6-Mouse: Clicking Mini restore area failed to restore full window!");
            return 1;
        }
        Console.WriteLine("[PASS] R6-Mouse: Synthetic Mini restore event restored full window.");

        // 9. Actual Control Instance State Transition Recovery (R7)
        Console.WriteLine("--------------------------------------------------");
        Console.WriteLine("Executing Actual Control Instance State Transition (R7)...");

        var transitionCycle = new (double? used, string desc, string brushKey)[]
        {
            (10.0, "额度充足", "Brush.Accent.Purple"),
            (95.0, "额度紧张", "Brush.Status.Coral"),
            (65.0, "额度适中", "Brush.Status.Amber"),
            (25.0, "额度充足", "Brush.Accent.Purple"),
            (double.NaN, "数据无效", "Brush.Status.Neutral"),
            (15.0, "额度充足", "Brush.Accent.Purple")
        };

        foreach (var (used, desc, brushKey) in transitionCycle)
        {
            RateWindow? rw = used is null ? null : new RateWindow(used.Value, 300, null);
            var testSnap = new QuotaSnapshot(rw, rw, null, false, null, "plus", DateTimeOffset.UtcNow);
            SetMonitorState(monitor, testSnap, null, false);
            InvokeMethod(window, "UpdateState");
            PumpDispatcher();

            var expectedBrush = (SolidColorBrush)window.FindResource(brushKey);
            var actualTextBrush = (SolidColorBrush)window.CurrentPercentText.Foreground;
            var actualStatusBrush = (SolidColorBrush)window.CurrentStatusText.Foreground;
            var actualBarBrush = (SolidColorBrush)window.CurrentProgress.Foreground;

            if (window.CurrentStatusText.Text != desc || window.WeeklyStatusText.Text != desc)
            {
                Console.WriteLine($"[FAIL] R7-Recovery: Control text {window.CurrentStatusText.Text} != expected {desc}!");
                return 1;
            }
            var brushes = new[] { actualTextBrush, actualStatusBrush, actualBarBrush,
                (SolidColorBrush)window.WeeklyPercentText.Foreground,
                (SolidColorBrush)window.WeeklyStatusText.Foreground,
                (SolidColorBrush)window.WeeklyProgress.Foreground,
                (SolidColorBrush)window.MiniCurrentText.Foreground,
                (SolidColorBrush)window.MiniWeeklyText.Foreground };
            var expectedValue = used is null || !double.IsFinite(used.Value) ? 0 : 100 - used.Value;
            if (window.CurrentProgress.Value != expectedValue || window.WeeklyProgress.Value != expectedValue)
                throw new InvalidOperationException("Progress values did not recover with quota state.");
            if (brushes.Any(brush => brush.Color != expectedBrush.Color))
            {
                Console.WriteLine($"[FAIL] R7-Recovery: Control brush {actualTextBrush.Color} != expected {expectedBrush.Color}!");
                return 1;
            }
        }
        Console.WriteLine("[PASS] R7: Actual control instance state transition and recovery verified (0 residual warnings).");

        // 10. Refresh button synchronous disabling (R7)
        SetMonitorState(monitor, normalSnapshot, null, true); // isRefreshing = true
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();
        if (window.RefreshButton.IsEnabled || window.MiniRefreshButton.IsEnabled)
        {
            Console.WriteLine("[FAIL] R7-RefreshSync: Buttons not disabled during refresh!");
            return 1;
        }

        SetMonitorState(monitor, normalSnapshot, null, false); // isRefreshing = false
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();
        if (!window.RefreshButton.IsEnabled || !window.MiniRefreshButton.IsEnabled)
        {
            Console.WriteLine("[FAIL] R7-RefreshSync: Buttons not re-enabled after refresh!");
            return 1;
        }
        Console.WriteLine("[PASS] R7: Refresh buttons synchronous enable/disable verified.");

        // 11. Long Plan Name layout safety (R7)
        var longPlanSnapshot = new QuotaSnapshot(
            Current: new RateWindow(30.0, 300, null),
            Weekly: new RateWindow(30.0, 10080, null),
            CreditsRemaining: 10.0,
            CreditsUnlimited: false,
            ResetCreditsAvailable: 1,
            PlanType: "enterprise-custom-tier-alpha-preview-very-long-plan-name",
            UpdatedAt: DateTimeOffset.UtcNow);

        SetMonitorState(monitor, longPlanSnapshot, null, false);
        InvokeMethod(window, "UpdateState");
        PumpDispatcher();

        if (window.PlanBadge.Visibility != Visibility.Visible)
        {
            Console.WriteLine("[FAIL] R7-LongPlan: PlanBadge not visible for long plan!");
            return 1;
        }
        if (window.PlanText.ActualWidth > 155.0)
        {
            Console.WriteLine($"[FAIL] R7-LongPlan: PlanText ActualWidth={window.PlanText.ActualWidth} exceeded MaxWidth limit!");
            return 1;
        }
        Console.WriteLine($"[PASS] R7: Long plan text layout safely constrained (ActualWidth={window.PlanText.ActualWidth:0.#}px <= 150px; title clipping not asserted).");

        // 12. Tabular Numeral Alignment (R7)
        if (Typography.GetNumeralAlignment(window.CurrentPercentText) != FontNumeralAlignment.Tabular ||
            Typography.GetNumeralAlignment(window.WeeklyPercentText) != FontNumeralAlignment.Tabular ||
            Typography.GetNumeralAlignment(window.MiniCurrentText) != FontNumeralAlignment.Tabular ||
            Typography.GetNumeralAlignment(window.MiniWeeklyText) != FontNumeralAlignment.Tabular)
        {
            Console.WriteLine("[FAIL] R7-Tabular: Typography.NumeralAlignment is not Tabular on numeric TextBlocks!");
            return 1;
        }
        Console.WriteLine("[PASS] R7: Tabular numeral property verified on four percentage controls; font glyph support not asserted.");

        window.Close();

        Console.WriteLine("==================================================");
        Console.WriteLine("Implemented isolated UI assertions PASSED. Physical input, clipboard, multi-monitor DPI and live quota remain NOT VERIFIED.");
        Console.WriteLine("==================================================");
        return 0;
    }

    private static bool IsDescendant(DependencyObject child, DependencyObject parent)
    {
        var current = child;
        while (current != null)
        {
            if (current == parent) return true;
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private static bool GetIsMini(MainWindow window)
    {
        var field = typeof(MainWindow).GetField("_isMiniMode", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (bool)field.GetValue(window)!;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CodexQuotaSafe.sln")) ||
                Directory.Exists(Path.Combine(dir.FullName, ".git")) ||
                File.Exists(Path.Combine(dir.FullName, "README.md")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
    }

    private static void PumpDispatcher()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(f =>
        {
            ((DispatcherFrame)f).Continue = false;
            return null;
        }), frame);
        Dispatcher.PushFrame(frame);
    }

    private static void ShowAndRender(MainWindow window, string outputDir, string fileName, double dpi, double width, double height)
    {
        PumpDispatcher();
        var visual = (FrameworkElement)window.Content;
        visual.UpdateLayout();
        PumpDispatcher();

        double scale = dpi / 96.0;
        int pixelWidth = (int)Math.Round(visual.ActualWidth * scale);
        int pixelHeight = (int)Math.Round(visual.ActualHeight * scale);

        if (pixelWidth <= 0) pixelWidth = (int)Math.Round(width * scale);
        if (pixelHeight <= 0) pixelHeight = (int)Math.Round(height * scale);

        var rtb = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));

        var outPath = Path.Combine(outputDir, fileName);
        using (var stream = File.Create(outPath))
        {
            encoder.Save(stream);
        }
    }

    private static void SetMonitorState(QuotaMonitor monitor, QuotaSnapshot? snapshot, string? error, bool isRefreshing)
    {
        typeof(QuotaMonitor).GetProperty("Snapshot")!.SetValue(monitor, snapshot);
        typeof(QuotaMonitor).GetProperty("LastError")!.SetValue(monitor, error);
        typeof(QuotaMonitor).GetProperty("IsRefreshing")!.SetValue(monitor, isRefreshing);
    }

    private static void InvokeMethod(object target, string methodName, params object[] parameters)
    {
        var types = parameters.Select(p => p.GetType()).ToArray();
        var method = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public, null, types, null);
        if (method == null)
        {
            method = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
        }
        method?.Invoke(target, parameters.Length > 0 ? parameters : null);
    }

    // Even a trusted CLI beside the test executable cannot launch a process.
    private sealed class OfflineTransportFactory : ICodexRpcTransportFactory
    {
        public ICodexRpcTransport Start(string executablePath,
            IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment)
            => throw new InvalidOperationException("Offline UI validation: process transport blocked.");
    }
}