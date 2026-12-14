using System.Text.Json;
using FMC.Shared.DTOs.Admin;

namespace FMC.Components.Shared;

/// <summary>
/// One grouping model for bulk-upload audit events. Used by the Bulk Upload
/// Manager's Upload History and the Audit Trail so the two surfaces cannot
/// drift on which events belong to the same upload.
/// </summary>
public sealed class BulkAuditGroup
{
    public string Key { get; init; } = "";
    public AuditLogDto? Upload { get; set; }
    public List<AuditLogDto> Events { get; } = new();

    public string FileName => Upload?.EntityName ?? Events.FirstOrDefault()?.EntityName ?? "Upload";
    public string? Uploader => Upload?.PerformedBy ?? Events.FirstOrDefault()?.PerformedBy;
    public DateTime CreatedAt => Upload?.CreatedAt ?? Events.FirstOrDefault()?.CreatedAt ?? DateTime.MinValue;
    public int ChangeCount => Events.Count;
    public decimal Magnitude => Events.Sum(e => e.Amount ?? 0m);

    /// <summary>All events in chronological order, upload stage first.</summary>
    public IEnumerable<AuditLogDto> Timeline =>
        Events.OrderBy(e => e.CreatedAt);
}

public sealed record BulkDiffLine(string Label, string Before, string After);

public static class BulkAuditGrouper
{
    /// <summary>Groups bulk events by their shared correlation id (EntityId).</summary>
    public static List<BulkAuditGroup> GroupLogs(IEnumerable<AuditLogDto> logs)
    {
        var groups = new List<BulkAuditGroup>();
        foreach (var log in logs.OrderByDescending(l => l.CreatedAt))
        {
            var key = !string.IsNullOrWhiteSpace(log.EntityId)
                ? log.EntityId
                : (GetCorrelation(log.Details) ?? log.EntityName ?? "unknown");
            var group = groups.FirstOrDefault(g => g.Key == key);
            if (group == null) { group = new BulkAuditGroup { Key = key }; groups.Add(group); }
            if (log.Action == "BULK_FILE_UPLOADED" || log.Action == "BULK_FILE_UNLOCK_FAILED") group.Upload = log;
            else group.Events.Add(log);
        }
        return groups.OrderByDescending(g => g.CreatedAt).ToList();
    }

    /// <summary>
    /// Returns the JSON portion of audit Details, skipping any "Recorded: … | "
    /// prefix added by the financial audit formatter. Returns null when the
    /// details contain no JSON object.
    /// </summary>
    public static string? ExtractJson(string? details)
    {
        if (string.IsNullOrWhiteSpace(details)) return null;
        var jsonStart = details.IndexOf('{');
        return jsonStart < 0 ? null : details[jsonStart..];
    }

    /// <summary>
    /// Reads a field from audit Details JSON. Bulk events serialize PascalCase keys while
    /// callers use camelCase names, and financial events prefix the JSON with
    /// "Recorded: … | ". Lookup is case-insensitive and starts at the first brace.
    /// </summary>
    public static string? GetField(string? details, string name)
    {
        var json = ExtractJson(details);
        if (json == null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    return property.Value.ToString();
            }
            return null;
        }
        catch (JsonException) { return null; }
    }

    public static string? GetCorrelation(string? details)
    {
        if (string.IsNullOrWhiteSpace(details)) return null;
        try
        {
            return GetField(details, "UploadCorrelationId");
        }
        catch { return null; }
    }

    public static (string? Before, string? After) GetRowSnapshots(string? details)
    {
        if (string.IsNullOrWhiteSpace(details)) return (null, null);
        try
        {
            return (GetField(details, "RowBefore"), GetField(details, "RowAfter"));
        }
        catch { return (null, null); }
    }

    private sealed class RowSnapshot
    {
        public int RowNumber { get; set; }
        public string Subscriber { get; set; } = "";
        public string CardNumber { get; set; } = "";
        public decimal Amount { get; set; }
        public string? ValidationError { get; set; }
    }

    private static RowSnapshot? ParseSnapshot(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return new RowSnapshot
            {
                RowNumber = root.TryGetProperty("RowNumber", out var rn) && rn.TryGetInt32(out var n) ? n : 0,
                Subscriber = root.TryGetProperty("Subscriber", out var s) ? s.GetString() ?? "" : "",
                CardNumber = root.TryGetProperty("CardNumber", out var c) ? c.GetString() ?? "" : "",
                Amount = root.TryGetProperty("Amount", out var a) && a.TryGetDecimal(out var m) ? m : 0m,
                ValidationError = root.TryGetProperty("ValidationError", out var v) ? v.GetString() : null
            };
        }
        catch { return null; }
    }

    /// <summary>FROM → TO lines for a row edit, added/removed row, etc.</summary>
    public static List<BulkDiffLine> DiffLines(AuditLogDto log)
    {
        var result = new List<BulkDiffLine>();
        var (beforeJson, afterJson) = GetRowSnapshots(log.Details);
        var before = ParseSnapshot(beforeJson);
        var after = ParseSnapshot(afterJson);
        if (before == null && after == null) return result;

        var label = (before ?? after)!.RowNumber > 0 ? $"Row #{(before ?? after)!.RowNumber}" : "Row";
        if (before != null && after != null)
        {
            if (before.Subscriber != after.Subscriber) result.Add(new BulkDiffLine($"{label} · Subscriber", before.Subscriber, after.Subscriber));
            if (before.CardNumber != after.CardNumber) result.Add(new BulkDiffLine($"{label} · Card", before.CardNumber, after.CardNumber));
            if (before.Amount != after.Amount) result.Add(new BulkDiffLine($"{label} · Amount", $"₱{before.Amount:N2}", $"₱{after.Amount:N2}"));
            if (before.ValidationError != after.ValidationError) result.Add(new BulkDiffLine($"{label} · Validation", before.ValidationError ?? "READY", after.ValidationError ?? "READY"));
        }
        else if (after != null)
        {
            result.Add(new BulkDiffLine($"{label} · Added", "—", $"{after.Subscriber} · ₱{after.Amount:N2}"));
        }
        else if (before != null)
        {
            result.Add(new BulkDiffLine($"{label} · Removed", $"{before.Subscriber} · ₱{before.Amount:N2}", "—"));
        }
        return result;
    }
}
