using CodexQuotaSafe.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace CodexQuotaSafe.App;

internal sealed class TrayIconService : IDisposable
{
    private readonly MainWindow _window;
    private readonly QuotaMonitor _monitor;
    private readonly SettingsStore _settings;
    private readonly Action _quit;
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Drawing.Icon _icon;
    private readonly Forms.ToolStripMenuItem _startupItem;

    public TrayIconService(
        MainWindow window,
        QuotaMonitor monitor,
        SettingsStore settings,
        Action quit)
    {
        _window = window;
        _monitor = monitor;
        _settings = settings;
        _quit = quit;
        _icon = (Drawing.Icon)Drawing.SystemIcons.Information.Clone();
        _startupItem = new Forms.ToolStripMenuItem("开机启动")
        {
            Checked = settings.StartWithWindows,
            CheckOnClick = true
        };
        _startupItem.CheckedChanged += OnStartupChanged;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("显示额度", null, (_, _) => ShowWindow());
        menu.Items.Add("立即刷新", null, async (_, _) => await _monitor.RefreshAsync());
        menu.Items.Add(_startupItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => _quit());

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _icon,
            Text = "Codex 额度安全版",
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.MouseClick += OnMouseClick;
        _monitor.Changed += OnMonitorChanged;
        UpdateTooltip();
    }

    private void OnMouseClick(object? sender, Forms.MouseEventArgs eventArgs)
    {
        if (eventArgs.Button == Forms.MouseButtons.Left)
        {
            ShowWindow();
        }
    }

    private void ShowWindow()
    {
        _window.Dispatcher.Invoke(() =>
        {
            _window.Show();
            _window.WindowState = System.Windows.WindowState.Normal;
            _window.Activate();
        });
    }

    private void OnStartupChanged(object? sender, EventArgs eventArgs)
    {
        _settings.SetStartWithWindows(_startupItem.Checked);
        StartupShortcutService.Apply(_startupItem.Checked);
    }

    private void OnMonitorChanged(object? sender, EventArgs eventArgs) => UpdateTooltip();

    private void UpdateTooltip()
    {
        var snapshot = _monitor.Snapshot;
        var text = snapshot is null
            ? "Codex 额度安全版 - 等待数据"
            : $"Codex：短周期 {snapshot.Current?.RemainingPercent:0.#}% / 周周期 {snapshot.Weekly?.RemainingPercent:0.#}%";
        _notifyIcon.Text = text.Length <= 63 ? text : text[..63];
    }

    public void Dispose()
    {
        _monitor.Changed -= OnMonitorChanged;
        _startupItem.CheckedChanged -= OnStartupChanged;
        _notifyIcon.MouseClick -= OnMouseClick;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
