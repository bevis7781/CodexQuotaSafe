namespace CodexQuotaSafe.Core;

public sealed class CodexQuotaClient
{
    private const string RateLimitsMethod = "account/rateLimits/read";
    private static readonly string[] AppServerArguments = ["-s", "read-only", "-a", "untrusted", "app-server"];
    private static readonly QueryAttempt[] QueryAttempts =
    [
        new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)),
        new(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30))
    ];
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(800);
    private readonly ICodexRpcTransportFactory _transportFactory;

    public CodexQuotaClient(ICodexRpcTransportFactory? transportFactory = null)
    {
        _transportFactory = transportFactory ?? new ProcessCodexRpcTransportFactory();
    }

    public async Task<QuotaSnapshot> FetchAsync(CancellationToken cancellationToken = default)
    {
        var environment = Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(
                entry => (string)entry.Key,
                entry => (string)(entry.Value ?? string.Empty),
                StringComparer.OrdinalIgnoreCase);
        var executable = OfficialCodexLocator.Resolve(environment);

        for (var index = 0; index < QueryAttempts.Length; index++)
        {
            try
            {
                return await FetchOnceAsync(
                    executable,
                    environment,
                    QueryAttempts[index],
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (IsRetryable(error) && index < QueryAttempts.Length - 1)
            {
                await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (IsRetryable(error))
            {
                throw new InvalidOperationException(
                    "官方 Codex 额度查询连续两次失败（超时或临时网络错误）。已保留上次成功数据；请稍后再刷新。",
                    error);
            }
        }

        throw new InvalidOperationException("Codex 额度查询未能启动。");
    }

    private async Task<QuotaSnapshot> FetchOnceAsync(
        string executable,
        IReadOnlyDictionary<string, string> environment,
        QueryAttempt attempt,
        CancellationToken cancellationToken)
    {
        await using var transport = _transportFactory.Start(executable, AppServerArguments, environment);
        await using var client = new CodexRpcClient(
            transport,
            initializeTimeout: attempt.InitializeTimeout,
            requestTimeout: attempt.RequestTimeout);
        await client.InitializeAsync(cancellationToken).ConfigureAwait(false);
        var result = await client.ReadRateLimitsAsync(cancellationToken).ConfigureAwait(false);
        return CodexQuotaParser.Parse(result, DateTimeOffset.Now);
    }

    private static bool IsRetryable(Exception error) =>
        error is TimeoutException
        || error is CodexRpcException { Method: RateLimitsMethod };

    private sealed record QueryAttempt(TimeSpan InitializeTimeout, TimeSpan RequestTimeout);
}
