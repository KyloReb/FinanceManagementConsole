using FMC.Application.Audit;
using FMC.Shared.DTOs.Admin;

namespace FMC.Tests.Unit;

public sealed class AuditSessionGrouperTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Expiry = TimeSpan.FromHours(12);

    [Fact]
    public void Group_PairsLoginAndLogoutBySessionId()
    {
        var sessionId = Guid.NewGuid();
        var login = Auth("user-1", "Login Success", Now.AddHours(-2), sessionId, "1.1.1.1", "Chrome");
        var logout = Auth("user-1", "Logout", Now.AddHours(-1), sessionId, "1.1.1.1", "Chrome");

        var windows = AuditSessionGrouper.Group(new[] { logout, login }, Now, Expiry);

        var window = Assert.Single(windows);
        Assert.Equal(sessionId, window.SessionId);
        Assert.Equal("Completed", window.Status);
        Assert.Equal(login.CreatedAt, window.LoginAt);
        Assert.Equal(logout.CreatedAt, window.LogoutAt);
        Assert.Equal(60, window.DurationMinutes);
    }

    [Fact]
    public void Group_MarksUnclosedSessionExpiredAfterTwelveHours()
    {
        var login = Auth("user-2", "Login Success", Now.AddHours(-13), Guid.NewGuid(), "2.2.2.2", "Edge");
        var recent = Auth("user-3", "Login Success", Now.AddMinutes(-10), Guid.NewGuid(), "3.3.3.3", "Edge");

        var windows = AuditSessionGrouper.Group(new[] { login, recent }, Now, Expiry);

        Assert.Equal(2, windows.Count);
        Assert.Equal("Expired", windows.Single(w => w.UserId == "user-2").Status);
        Assert.Equal(720, windows.Single(w => w.UserId == "user-2").DurationMinutes);
        Assert.Equal("Active", windows.Single(w => w.UserId == "user-3").Status);
    }

    [Fact]
    public void Group_UsesMostRecentUnmatchedLoginWithSameDeviceForLegacyRows()
    {
        var first = Auth("user-4", "Login Success", Now.AddHours(-5), null, "4.4.4.4", "Chrome");
        var second = Auth("user-4", "Login Success", Now.AddHours(-2), null, "5.5.5.5", "Firefox");
        var logout = Auth("user-4", "Logout", Now.AddHours(-1), null, "5.5.5.5", "Firefox");

        var windows = AuditSessionGrouper.Group(new[] { first, second, logout }, Now, Expiry);

        Assert.Equal(2, windows.Count);
        Assert.Equal("Completed", windows.Single(w => w.LoginAt == second.CreatedAt).Status);
        Assert.Equal("Active", windows.Single(w => w.LoginAt == first.CreatedAt).Status);
    }

    private static AuditLogDto Auth(string userId, string action, DateTime createdAt,
        Guid? sessionId, string ip, string device) => new()
    {
        UserId = userId,
        UserName = userId,
        PerformedBy = userId,
        SessionId = sessionId,
        Action = action,
        CreatedAt = createdAt,
        IpAddress = ip,
        Device = device
    };
}
