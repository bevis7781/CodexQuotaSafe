using System.Text.Json;
using CodexQuotaSafe.Core;

namespace CodexQuotaSafe.Core.Tests;

public sealed class QuotaTests
{
    [Fact]
    public void ParserClassifiesWindowsByDurationInsteadOfPropertyOrder()
    {
        using var document = JsonDocument.Parse(
            """
            {
              "rateLimits": {
                "primary": { "usedPercent": 40, "windowDurationMins": 10080, "resetsAt": 1800000000 },
                "secondary": { "usedPercent": 25, "windowDurationMins": 300, "resetsAt": 1700000000 },
                "credits": { "hasCredits": true, "unlimited": false, "balance": "12.5" },
                "planType": "plus"
              },
              "rateLimitResetCredits": { "availableCount": 2 }
            }
            """);

        var snapshot = CodexQuotaParser.Parse(document.RootElement, DateTimeOffset.UnixEpoch);

        Assert.Equal(300, snapshot.Current?.WindowMinutes);
        Assert.Equal(75, snapshot.Current?.RemainingPercent);
        Assert.Equal(10080, snapshot.Weekly?.WindowMinutes);
        Assert.Equal(12.5, snapshot.CreditsRemaining);
        Assert.Equal(2, snapshot.ResetCreditsAvailable);
        Assert.Equal("plus", snapshot.PlanType);
    }

    [Fact]
    public void ParserPrefersCodexBucketAndToleratesMissingOptionalFields()
    {
        using var document = JsonDocument.Parse(
            """
            {
              "rateLimits": { "primary": { "usedPercent": 99, "windowDurationMins": 60 } },
              "rateLimitsByLimitId": {
                "codex": {
                  "limitId": "codex",
                  "primary": { "usedPercent": "10", "windowDurationMins": "300" },
                  "secondary": { "usedPercent": 20, "windowDurationMins": 10080 }
                }
              }
            }
            """);

        var snapshot = CodexQuotaParser.Parse(document.RootElement, DateTimeOffset.UnixEpoch);

        Assert.Equal(90, snapshot.Current?.RemainingPercent);
        Assert.Equal(80, snapshot.Weekly?.RemainingPercent);
        Assert.Null(snapshot.CreditsRemaining);
        Assert.Null(snapshot.ResetCreditsAvailable);
    }

    [Fact]
    public async Task RpcClientCallsOnlyInitializeAndRateLimits()
    {
        var transport = new FakeTransport(
            "{\"id\":1,\"result\":{}}",
            "{\"id\":2,\"result\":{\"rateLimits\":{}}}");
        await using var client = new CodexRpcClient(transport, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

        await client.InitializeAsync(CancellationToken.None);
        _ = await client.ReadRateLimitsAsync(CancellationToken.None);

        var methods = transport.Writes.Select(ReadMethod).ToArray();
        Assert.Equal(["initialize", "initialized", "account/rateLimits/read"], methods);
        Assert.DoesNotContain(methods, method => method is "account/read" or "thread/list");
    }

    [Fact]
    public void LocatorRejectsUntrustedOrMissingSidecar()
    {
        Assert.False(OfficialCodexLocator.IsTrustedBundledCli("C:\\Temp\\codex-cli.exe"));
        Assert.Equal(64, OfficialCodexLocator.BundledCliSha256.Length);
    }

    private static string ReadMethod(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("method").GetString()!;
    }

    private sealed class FakeTransport(params string[] responses) : ICodexRpcTransport
    {
        private readonly Queue<string> _responses = new(responses);

        public List<string> Writes { get; } = [];

        public Task WriteLineAsync(string line, CancellationToken cancellationToken)
        {
            Writes.Add(line);
            return Task.CompletedTask;
        }

        public Task<string?> ReadLineAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_responses.TryDequeue(out var response) ? response : null);

        public void Kill()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
