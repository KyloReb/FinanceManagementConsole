using FMC.Shared.DTOs.Admin;

namespace FMC.Application.Audit;

/// <summary>A login/logout pair derived from audit events.</summary>
public sealed class SessionWindow
{
    public Guid? SessionId { get; init; }
    public string UserId { get; init; } = "";
    public string UserName { get; init; } = "";
    public DateTime LoginAt { get; init; }
    public DateTime? LogoutAt { get; set; }
    public string Status { get; set; } = "Active";
    public string? IpAddress { get; init; }
    public string? Device { get; init; }
    public int DurationMinutes { get; set; }
}

/// <summary>
/// Pure pairing logic shared by the audit sessions query. Explicit SessionIds
/// win; legacy rows fall back to the most recent unmatched login for the same
/// user, preferring the same IP and device.
/// </summary>
public static class AuditSessionGrouper
{
    private static readonly HashSet<string> LoginActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "Login Success", "Login", "Step-Up Verification Success"
    };

    public static List<SessionWindow> Group(IEnumerable<AuditLogDto> authLogs, DateTime now, TimeSpan expiry)
    {
        var windows = new List<SessionWindow>();
        var open = new List<SessionWindow>();

        foreach (var log in authLogs.Where(l => l != null).OrderBy(l => l.CreatedAt))
        {
            var userId = log.UserId ?? "";
            if (LoginActions.Contains(log.Action))
            {
                var window = new SessionWindow
                {
                    SessionId = log.SessionId,
                    UserId = userId,
                    UserName = log.UserName ?? log.PerformedBy ?? userId,
                    LoginAt = log.CreatedAt,
                    IpAddress = log.IpAddress,
                    Device = log.Device
                };
                windows.Add(window);
                open.Add(window);
                continue;
            }

            if (!string.Equals(log.Action, "Logout", StringComparison.OrdinalIgnoreCase)) continue;

            var candidate = open
                .Where(w => string.Equals(w.UserId, userId, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(w => w.SessionId.HasValue && log.SessionId.HasValue && w.SessionId == log.SessionId)
                .ThenByDescending(w => string.Equals(w.IpAddress, log.IpAddress, StringComparison.OrdinalIgnoreCase)
                                       && string.Equals(w.Device, log.Device, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(w => w.LoginAt)
                .FirstOrDefault();

            if (candidate == null) continue;
            candidate.LogoutAt = log.CreatedAt;
            candidate.Status = "Completed";
            open.Remove(candidate);
        }

        foreach (var window in open)
        {
            window.Status = now - window.LoginAt > expiry ? "Expired" : "Active";
        }

        foreach (var window in windows)
        {
            var end = window.LogoutAt ?? (window.Status == "Expired" ? window.LoginAt.Add(expiry) : now);
            window.DurationMinutes = Math.Max(0, (int)(end - window.LoginAt).TotalMinutes);
        }

        return windows.OrderByDescending(w => w.LoginAt).ToList();
    }
}
