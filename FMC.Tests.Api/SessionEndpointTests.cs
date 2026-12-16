using System.Security.Claims;
using FMC.Api.Controllers;
using FMC.Application.Interfaces;
using FMC.Shared.Auth;
using FMC.Shared.DTOs.Admin;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace FMC.Tests.Api;

public sealed class SessionEndpointTests
{
    [Fact]
    public async Task GetSessions_BindsUserAndPagingToTheQuery()
    {
        var expected = new SessionLogResultDto
        {
            Items = new List<SessionLogDto>
            {
                new()
                {
                    SessionId = Guid.NewGuid(),
                    UserId = "user-1",
                    UserName = "user-1",
                    LoginAt = DateTime.UtcNow.AddHours(-2),
                    LogoutAt = DateTime.UtcNow.AddHours(-1),
                    Status = "Completed",
                    TotalAmount = 100m,
                    Changes = new List<AuditLogDto> { new() { Action = "CREDIT", Amount = 100m } }
                }
            },
            TotalCount = 1,
            Page = 2,
            PageSize = 10
        };
        AuditLogQueryDto? captured = null;
        var audit = new Mock<IAuditService>(MockBehavior.Loose);
        audit.Setup(a => a.GetSessionsAsync(It.IsAny<AuditLogQueryDto>()))
            .Callback<AuditLogQueryDto>(q => captured = q)
            .ReturnsAsync(expected);

        var from = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var controller = new AuditController(audit.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        new[] { new Claim(ClaimTypes.Role, Roles.SuperAdmin) }, "test"))
                }
            }
        };
        var response = await controller.GetSessions("user-1", from, null, 2, 10, "user", true);

        var value = response.Value ?? (response.Result as OkObjectResult)?.Value as SessionLogResultDto;
        Assert.Same(expected, value);
        Assert.NotNull(captured);
        Assert.Equal("user-1", captured!.UserId);
        Assert.Equal(from, captured.FromDate);
        Assert.Equal(2, captured.Page);
        Assert.Equal(10, captured.PageSize);
        Assert.Equal("user", captured.SortBy);
        Assert.True(captured.SortDescending);
        Assert.Equal(100m, value!.Items[0].TotalAmount); // signed net
    }
}
