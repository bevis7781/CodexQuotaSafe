using System.Text.Json;
using System.Text.Json.Nodes;

namespace CodexQuotaSafe.Core;

public sealed class CodexRpcClient : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ICodexRpcTransport _transport;
    private readonly TimeSpan _initializeTimeout;
    private readonly TimeSpan _requestTimeout;
    private int _nextId = 1;

    public CodexRpcClient(
        ICodexRpcTransport transport,
        TimeSpan initializeTimeout,
        TimeSpan requestTimeout)
    {
        _transport = transport;
        _initializeTimeout = initializeTimeout;
        _requestTimeout = requestTimeout;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        _ = await RequestAsync(
            "initialize",
            new JsonObject
            {
                ["clientInfo"] = new JsonObject
                {
                    ["name"] = "codex-quota-safe",
                    ["version"] = typeof(CodexRpcClient).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"
                }
            },
            _initializeTimeout,
            cancellationToken).ConfigureAwait(false);

        await SendAsync(
            new JsonObject
            {
                ["method"] = "initialized",
                ["params"] = new JsonObject()
            },
            cancellationToken).ConfigureAwait(false);
    }

    public Task<JsonElement> ReadRateLimitsAsync(CancellationToken cancellationToken) =>
        RequestAsync("account/rateLimits/read", null, _requestTimeout, cancellationToken);

    private async Task<JsonElement> RequestAsync(
        string method,
        JsonObject? parameters,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var id = _nextId++;
        await SendAsync(
            new JsonObject
            {
                ["id"] = id,
                ["method"] = method,
                ["params"] = parameters ?? new JsonObject()
            },
            cancellationToken).ConfigureAwait(false);

        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCancellation.CancelAfter(timeout);
        try
        {
            while (true)
            {
                var line = await _transport.ReadLineAsync(timeoutCancellation.Token).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("Codex app-server 已关闭输出流。");
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                using var message = JsonDocument.Parse(line);
                var root = message.RootElement;
                if (!root.TryGetProperty("id", out var responseId)
                    || !responseId.TryGetInt32(out var responseIdValue)
                    || responseIdValue != id)
                {
                    continue;
                }

                if (root.TryGetProperty("error", out var error))
                {
                    var text = error.TryGetProperty("message", out var messageNode)
                        ? messageNode.GetString()
                        : null;
                    throw new CodexRpcException(method, text ?? "Codex RPC 请求失败。");
                }

                if (!root.TryGetProperty("result", out var result))
                {
                    throw new InvalidOperationException("Codex RPC 响应缺少 result。");
                }

                return result.Clone();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _transport.Kill();
            throw new TimeoutException($"Codex RPC 调用 {method} 超时。");
        }
        catch (JsonException error)
        {
            throw new InvalidOperationException("Codex 返回了无效 JSON。", error);
        }
    }

    private Task SendAsync(JsonObject payload, CancellationToken cancellationToken) =>
        _transport.WriteLineAsync(payload.ToJsonString(JsonOptions), cancellationToken);

    public ValueTask DisposeAsync() => _transport.DisposeAsync();
}
