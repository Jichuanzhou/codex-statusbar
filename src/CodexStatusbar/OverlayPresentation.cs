using System.Globalization;

namespace CodexStatusbar;

internal sealed record OverlayMetric(
    DisplayField Field,
    string CompactLabel,
    string ExpandedLabel,
    string Value,
    bool HasValue);

internal sealed record StripMetric(string Label, string Value, bool IsContext = false)
{
    public string Text => IsContext ? "◔ " + Value : Label.Length > 0 ? Label + " " + Value : Value;
}

internal sealed record StripVariant(params StripMetric[] Metrics)
{
    public string Text => string.Join(" · ", Metrics.Select(metric => metric.Text));
}

internal sealed record OverlayPresentation(
    OverlayMetric Primary,
    OverlayMetric Secondary,
    IReadOnlyList<OverlayMetric> ExpandedRows,
    double ContextPercent,
    bool ShowContextProgress,
    string? StatusText,
    IReadOnlyList<StripVariant> Variants)
{
    public string CapsuleText => Variants[0].Text;
}

internal static class OverlayPresentationBuilder
{
    private const string NoValue = "—";

    private static string Percent(double? value, string format = "0") =>
        value is double number ? number.ToString(format, CultureInfo.InvariantCulture) + "%" : "--";

    // Full toolbar first. Narrower widths keep the context gauge and token count.
    internal static IReadOnlyList<StripVariant> BuildCapsuleVariants(TokenSnapshot? snapshot)
    {
        var fiveHour = new StripMetric("5h", Percent(snapshot?.FiveHourRemaining));
        var week = new StripMetric("周", Percent(snapshot?.WeeklyRemaining));
        var tokenText = snapshot is { HasUsage: true }
            ? MetricFormat.CompactTokens(snapshot.TotalTokens > 0
                ? snapshot.TotalTokens : snapshot.InputTokens + snapshot.OutputTokens)
            : "--";
        var total = new StripMetric("", tokenText);
        var cache = new StripMetric("缓存", Percent(
            snapshot?.BaselineSource == "state-db" && snapshot.OutputTokens == 0
                ? null : snapshot?.CacheHitPercent, "0.0"));
        var context = new StripMetric("", Percent(snapshot?.HasContext == true
            ? snapshot.ContextPercent : null), IsContext: true);
        StripVariant WithHistory(params StripMetric[] metrics) =>
            snapshot is { CompactionCount: > 0 }
                ? new([.. metrics, new StripMetric("压缩", $"{snapshot.CompactionCount}次")])
                : new(metrics);
        return
        [
            WithHistory(fiveHour, week, new("", tokenText + " tok"), cache, context),
            WithHistory(fiveHour, week, total, context),
            WithHistory(total, cache, context),
            new(total, context)
        ];
    }

    public static OverlayPresentation CreateWaiting(
        string statusText,
        DisplayField primaryField,
        DisplayField secondaryField,
        DisplayField visibleFields)
    {
        ValidateHighlightedFields(primaryField, secondaryField);
        return new OverlayPresentation(
            CreateWaitingMetric(primaryField),
            CreateWaitingMetric(secondaryField),
            CreateExpandedRows(visibleFields, primaryField, secondaryField, CreateWaitingMetric),
            0,
            false,
            SanitizeSingleLine(statusText),
            BuildCapsuleVariants(null));
    }

    public static OverlayPresentation Create(
        TokenSnapshot snapshot,
        DisplayField primaryField,
        DisplayField secondaryField,
        DisplayField visibleFields)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ValidateHighlightedFields(primaryField, secondaryField);
        var contextPercent = snapshot.ContextPercent;
        var rows = CreateExpandedRows(visibleFields, primaryField, secondaryField,
            field => CreateMetric(snapshot, field, contextPercent)).ToList();
        if ((visibleFields & (DisplayField.Context | DisplayField.ContextPercent)) != 0)
        {
            rows.Add(new(DisplayField.Context, "剩余", "窗口剩余",
                snapshot.HasContext ? FormatTokenCount(snapshot.RemainingContextTokens) + " tok" : "--",
                snapshot.HasContext));
            rows.Add(new(DisplayField.ContextPercent, "峰值", "对话历史峰值",
                snapshot.PeakContextPercent > 0 ? Percent(snapshot.PeakContextPercent, "0.0") : "--",
                snapshot.PeakContextPercent > 0));
            rows.Add(new(DisplayField.Context, "压缩", "上下文压缩",
                snapshot.RolloutOffset > 0 ? $"{snapshot.CompactionCount} 次" : "--", snapshot.RolloutOffset > 0));
        }

        return new OverlayPresentation(
            CreateMetric(snapshot, primaryField, contextPercent),
            CreateMetric(snapshot, secondaryField, contextPercent),
            rows,
            contextPercent,
            (visibleFields & DisplayField.ContextPercent) != 0 && snapshot.HasContext,
            null,
            BuildCapsuleVariants(snapshot));
    }

    public static string FormatTokenCount(long value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000d).ToString("0.00", CultureInfo.InvariantCulture) + "M",
        >= 1_000 => (value / 1_000d).ToString("0.0", CultureInfo.InvariantCulture) + "k",
        _ => value.ToString("N0", CultureInfo.InvariantCulture)
    };

    public static string ShortThreadId(string threadId, int maximumLength = 12)
    {
        var singleLineThreadId = SanitizeSingleLine(threadId);
        if (singleLineThreadId.Length <= maximumLength)
        {
            return singleLineThreadId;
        }

        if (maximumLength <= 1)
        {
            return maximumLength == 1 ? "…" : string.Empty;
        }

        var prefixLength = Math.Min(4, maximumLength - 1);
        var suffixLength = Math.Min(6, maximumLength - prefixLength - 1);
        return string.Concat(
            singleLineThreadId.AsSpan(0, prefixLength),
            "…",
            singleLineThreadId.AsSpan(singleLineThreadId.Length - suffixLength, suffixLength));
    }

    public static string GetFieldMenuText(DisplayField field)
    {
        return field switch
        {
            DisplayField.Total => "总 token",
            DisplayField.Input => "输入 token",
            DisplayField.Output => "输出 token",
            DisplayField.CacheHit => "缓存命中",
            DisplayField.CacheHitRate => "缓存命中率",
            DisplayField.CacheMiss => "缓存未命中（推导）",
            DisplayField.Context => "上下文用量",
            DisplayField.ContextPercent => "上下文百分比",
            DisplayField.Reasoning => "推理输出",
            DisplayField.Thread => "会话 ID",
            DisplayField.Tps => "输出速度 TPS",
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "不支持的展示字段。")
        };
    }

    private static void ValidateHighlightedFields(DisplayField primaryField, DisplayField secondaryField)
    {
        if (!DisplayFieldRules.IsSingleSupported(primaryField)
            || !DisplayFieldRules.IsSingleSupported(secondaryField))
        {
            throw new ArgumentException("收起指标必须是受支持的单个字段。");
        }
    }

    private static IReadOnlyList<OverlayMetric> CreateExpandedRows(
        DisplayField visibleFields,
        DisplayField primaryField,
        DisplayField secondaryField,
        Func<DisplayField, OverlayMetric> createMetric)
    {
        return DisplayFieldRules.Ordered
            .Where(field => (visibleFields & field) != 0)
            .Where(field => field != primaryField && field != secondaryField)
            .Select(createMetric)
            .ToArray();
    }

    private static OverlayMetric CreateWaitingMetric(DisplayField field)
    {
        var labels = GetLabels(field);
        return new OverlayMetric(field, labels.Compact, labels.Expanded, NoValue, false);
    }

    private static OverlayMetric CreateMetric(
        TokenSnapshot snapshot,
        DisplayField field,
        double contextPercent)
    {
        var labels = GetLabels(field);
        var value = field switch
        {
            DisplayField.Total => FormatTokenCount(snapshot.TotalTokens),
            DisplayField.Input => FormatTokenCount(snapshot.InputTokens),
            DisplayField.Output => FormatTokenCount(snapshot.OutputTokens),
            DisplayField.CacheHit => FormatTokenCount(snapshot.CachedInputTokens),
            DisplayField.CacheHitRate => Percent(snapshot.CacheHitPercent, "0.0"),
            DisplayField.CacheMiss => FormatTokenCount(snapshot.UncachedInputTokens),
            DisplayField.Context => snapshot.HasContext
                ? $"{FormatTokenCount(snapshot.ContextUsedTokens)} / {FormatTokenCount(snapshot.ContextWindowTokens)}" : "--",
            DisplayField.ContextPercent => snapshot.HasContext ? Percent(contextPercent) : "--",
            DisplayField.Reasoning => FormatTokenCount(snapshot.ReasoningOutputTokens),
            DisplayField.Thread => ShortThreadId(snapshot.ThreadId),
            DisplayField.Tps => FormatTpsValue(snapshot),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "不支持的展示字段。")
        };
        var hasValue = field != DisplayField.Thread || !string.IsNullOrWhiteSpace(snapshot.ThreadId);
        return new OverlayMetric(field, labels.Compact, labels.Expanded, value, hasValue);
    }

    private static (string Compact, string Expanded) GetLabels(DisplayField field)
    {
        return field switch
        {
            DisplayField.Total => ("总", "总 Token"),
            DisplayField.Input => ("入", "输入"),
            DisplayField.Output => ("出", "输出"),
            DisplayField.CacheHit => ("命中", "缓存命中"),
            DisplayField.CacheHitRate => ("命中率", "缓存命中率"),
            DisplayField.CacheMiss => ("未中", "缓存未命中"),
            DisplayField.Context => ("上下文", "上下文用量"),
            DisplayField.ContextPercent => ("上下文", "上下文占用"),
            DisplayField.Reasoning => ("推理", "推理输出"),
            DisplayField.Thread => ("会话", "会话"),
            DisplayField.Tps => ("⚡", "输出速度"),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "不支持的展示字段。")
        };
    }

    /// <summary>TPS cell used by the expanded panel and the tray menu: e.g. "243 tok/s", "-- tok/s".</summary>
    private static string FormatTpsValue(TokenSnapshot snapshot) =>
        MetricFormat.FormatTps(snapshot.Tps, snapshot.TpsHeld) + " tok/s";

    private static string SanitizeSingleLine(string value)
    {
        return value.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal);
    }
}

internal sealed class PresentationProbeRequest
{
    public List<PresentationProbeCase> Cases { get; set; } = new();
}

internal sealed class PresentationProbeCase
{
    public string Name { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public TokenSnapshot? Snapshot { get; set; }
    public int? PrimaryField { get; set; }
    public int? SecondaryField { get; set; }
    public int? VisibleFields { get; set; }
    public string? StatusText { get; set; }
}

internal sealed record PresentationProbeCaseResult(string Name, OverlayPresentation Presentation);

internal sealed record PresentationProbeResult(IReadOnlyList<PresentationProbeCaseResult> Cases);

internal static class PresentationProbe
{
    public static PresentationProbeResult Execute(PresentationProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var results = new List<PresentationProbeCaseResult>();
        foreach (var probeCase in request.Cases)
        {
            var primaryField = RequireField(probeCase.PrimaryField, nameof(probeCase.PrimaryField));
            var secondaryField = RequireField(probeCase.SecondaryField, nameof(probeCase.SecondaryField));
            var visibleFields = (DisplayField)(probeCase.VisibleFields ?? 0);
            var presentation = probeCase.Operation switch
            {
                "Create" => OverlayPresentationBuilder.Create(
                    probeCase.Snapshot ?? throw new ArgumentException("Create 操作需要 Snapshot。", nameof(probeCase)),
                    primaryField,
                    secondaryField,
                    visibleFields),
                "Waiting" => OverlayPresentationBuilder.CreateWaiting(
                    probeCase.StatusText ?? string.Empty,
                    primaryField,
                    secondaryField,
                    visibleFields),
                _ => throw new ArgumentException($"不支持的展示探针操作：{probeCase.Operation}", nameof(probeCase))
            };
            results.Add(new PresentationProbeCaseResult(probeCase.Name, presentation));
        }

        return new PresentationProbeResult(results);
    }

    private static DisplayField RequireField(int? value, string parameterName)
    {
        if (!value.HasValue)
        {
            throw new ArgumentException("展示探针需要字段。", parameterName);
        }

        return (DisplayField)value.Value;
    }
}
