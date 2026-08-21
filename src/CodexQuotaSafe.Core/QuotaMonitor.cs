namespace CodexQuotaSafe.Core;

public sealed class QuotaMonitor : IDisposable
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);
    private readonly CodexQuotaClient _client;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly CancellationTokenSource _lifetimeCancellation = new();
    private Task? _backgroundTask;

    public QuotaMonitor(CodexQuotaClient? client = null)
    {
        _client = client ?? new CodexQuotaClient();
    }

    public QuotaSnapshot? Snapshot { get; private set; }
    public string? LastError { get; private set; }
    public bool IsRefreshing { get; private set; }

    public event EventHandler? Changed;

    public void Start()
    {
        _backgroundTask ??= Task.Run(() => RunAsync(_lifetimeCancellation.Token));
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!await _refreshGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            IsRefreshing = true;
            OnChanged();
            Snapshot = await _client.FetchAsync(cancellationToken).ConfigureAwait(false);
            LastError = null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            LastError = SafeError(error);
        }
        finally
        {
            IsRefreshing = false;
            OnChanged();
            _refreshGate.Release();
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
            using var timer = new PeriodicTimer(RefreshInterval);
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                await RefreshAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private static string SafeError(Exception error)
    {
        var text = error.Message.Replace(Environment.UserName, "<user>", StringComparison.OrdinalIgnoreCase);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrWhiteSpace(profile)
            ? text
            : text.Replace(profile, "<profile>", StringComparison.OrdinalIgnoreCase);
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        _lifetimeCancellation.Cancel();
        try
        {
            _backgroundTask?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        _lifetimeCancellation.Dispose();
        _refreshGate.Dispose();
    }
}
