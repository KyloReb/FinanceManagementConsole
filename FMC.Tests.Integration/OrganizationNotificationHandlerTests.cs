using System.Linq.Expressions;
using FMC.Application.Interfaces;
using FMC.Application.Organizations.Events;
using FMC.Infrastructure.BackgroundJobs;
using FMC.Infrastructure.Services;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace FMC.Tests.Integration;

/// <summary>
/// Pure unit tests for the real MediatR notification handler. No database or Docker needed:
/// they verify the expression handed to IBackgroundJobService.Enqueue&lt;T&gt;(Func&lt;T, Task&gt;).
/// </summary>
public class OrganizationNotificationHandlerTests
{
    [Fact]
    public async Task Handle_PendingEvent_EnqueuesPendingApprovalJobWithEventArguments()
    {
        var jobs = CreateJobServiceMock();
        var handler = CreateHandler(jobs);
        var notification = new TransactionPendingEvent(
            Guid.NewGuid(), Guid.NewGuid(), "synthetic-maker", "synthetic-cardholder", 123.45m, "Test");

        await handler.Handle(notification, CancellationToken.None);

        jobs.Verify(j => j.Enqueue<NotificationJobService>(
            It.Is<Expression<Func<NotificationJobService, Task>>>(call =>
                IsCall(call, nameof(NotificationJobService.SendPendingApprovalNotificationAsync),
                    notification.TransactionId,
                    notification.OrganizationId,
                    notification.TargetUserId,
                    notification.MakerName,
                    notification.Amount))), Times.Once);
        jobs.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_ApprovedEvent_EnqueuesApprovalConfirmationJobWithEventArguments()
    {
        var jobs = CreateJobServiceMock();
        var handler = CreateHandler(jobs);
        var notification = new TransactionApprovedEvent(Guid.NewGuid(), Guid.NewGuid());

        await handler.Handle(notification, CancellationToken.None);

        jobs.Verify(j => j.Enqueue<NotificationJobService>(
            It.Is<Expression<Func<NotificationJobService, Task>>>(call =>
                IsCall(call, nameof(NotificationJobService.SendApprovalConfirmationAsync),
                    notification.TransactionId,
                    notification.OrganizationId))), Times.Once);
        jobs.VerifyNoOtherCalls();
    }

    private static Mock<IBackgroundJobService> CreateJobServiceMock()
    {
        var jobs = new Mock<IBackgroundJobService>();
        jobs.Setup(j => j.Enqueue(It.IsAny<Expression<Func<NotificationJobService, Task>>>()))
            .Returns("synthetic-job-id");
        return jobs;
    }

    private static OrganizationNotificationHandler CreateHandler(Mock<IBackgroundJobService> jobs) =>
        new(jobs.Object, Mock.Of<ILogger<OrganizationNotificationHandler>>());

    private static bool IsCall(Expression<Func<NotificationJobService, Task>> expression, string methodName,
        params object?[] expectedArguments)
    {
        if (expression.Body is not MethodCallExpression call ||
            call.Method.Name != methodName ||
            call.Arguments.Count != expectedArguments.Length)
        {
            return false;
        }

        for (var i = 0; i < expectedArguments.Length; i++)
        {
            if (!Equals(Evaluate(call.Arguments[i]), expectedArguments[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static object? Evaluate(Expression expression) =>
        Expression.Lambda(expression).Compile().DynamicInvoke();
}
