using System.Globalization;
using System.Text.Json;

namespace CodexQuotaSafe.Core;

public static class CodexQuotaParser
{
    public static QuotaSnapshot Parse(JsonElement result, DateTimeOffset now)
    {
        if (!result.TryGetProperty("rateLimits", out var rootLimits)
            || rootLimits.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("Codex 响应中没有 rateLimits。");
        }

        var selectedLimits = SelectCodexLimits(result, rootLimits);
        var windows = new[]
            {
                ReadWindow(selectedLimits, "primary"),
                ReadWindow(selectedLimits, "secondary")
            }
            .Where(window => window is not null)
            .Cast<RateWindow>()
            .OrderBy(window => window.WindowMinutes ?? int.MaxValue)
            .ToArray();

        var current = windows.FirstOrDefault();
        var weekly = windows.FirstOrDefault(window => window.WindowMinutes is >= 10000 and <= 10200)
            ?? windows.LastOrDefault(window => !ReferenceEquals(window, current));

        var credits = ReadCredits(selectedLimits);
        long? resetCredits = result.TryGetProperty("rateLimitResetCredits", out var resetNode)
            && TryReadInt64(resetNode, "availableCount", out var resetCount)
                ? Math.Max(0, resetCount)
                : null;

        return new QuotaSnapshot(
            current,
            weekly,
            credits.Remaining,
            credits.Unlimited,
            resetCredits,
            ReadString(selectedLimits, "planType") ?? ReadString(rootLimits, "planType"),
            now);
    }

    private static JsonElement SelectCodexLimits(JsonElement result, JsonElement fallback)
    {
        if (!result.TryGetProperty("rateLimitsByLimitId", out var buckets)
            || buckets.ValueKind != JsonValueKind.Object)
        {
            return fallback;
        }

        foreach (var bucket in buckets.EnumerateObject())
        {
            if (string.Equals(bucket.Name, "codex", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ReadString(bucket.Value, "limitId"), "codex", StringComparison.OrdinalIgnoreCase))
            {
                return bucket.Value;
            }
        }

        return fallback;
    }

    private static RateWindow? ReadWindow(JsonElement limits, string name)
    {
        if (!limits.TryGetProperty(name, out var node)
            || node.ValueKind != JsonValueKind.Object
            || !TryReadDouble(node, "usedPercent", out var usedPercent))
        {
            return null;
        }

        int? windowMinutes = TryReadInt64(node, "windowDurationMins", out var minutes)
            && minutes is >= 0 and <= int.MaxValue
                ? (int)minutes
                : null;
        DateTimeOffset? resetsAt = null;
        if (TryReadInt64(node, "resetsAt", out var resetSeconds))
        {
            try
            {
                resetsAt = DateTimeOffset.FromUnixTimeSeconds(resetSeconds);
            }
            catch (ArgumentOutOfRangeException)
            {
            }
        }

        return new RateWindow(usedPercent, windowMinutes, resetsAt);
    }

    private static (double? Remaining, bool Unlimited) ReadCredits(JsonElement limits)
    {
        if (!limits.TryGetProperty("credits", out var credits)
            || credits.ValueKind != JsonValueKind.Object)
        {
            return (null, false);
        }

        var unlimited = credits.TryGetProperty("unlimited", out var unlimitedNode)
            && unlimitedNode.ValueKind == JsonValueKind.True;
        if (!credits.TryGetProperty("balance", out var balanceNode))
        {
            return (null, unlimited);
        }

        var text = balanceNode.ValueKind == JsonValueKind.String
            ? balanceNode.GetString()
            : balanceNode.GetRawText();
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? (value, unlimited)
            : (null, unlimited);
    }

    private static string? ReadString(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object
        && node.TryGetProperty(name, out var property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static bool TryReadDouble(JsonElement node, string name, out double value)
    {
        value = 0;
        if (!node.TryGetProperty(name, out var property))
        {
            return false;
        }

        return property.ValueKind == JsonValueKind.Number
            ? property.TryGetDouble(out value)
            : property.ValueKind == JsonValueKind.String
              && double.TryParse(property.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryReadInt64(JsonElement node, string name, out long value)
    {
        value = 0;
        if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(name, out var property))
        {
            return false;
        }

        return property.ValueKind == JsonValueKind.Number
            ? property.TryGetInt64(out value)
            : property.ValueKind == JsonValueKind.String
              && long.TryParse(property.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
