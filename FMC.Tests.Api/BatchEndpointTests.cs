using FMC.Api.Controllers;
using FMC.Application.Transactions.Queries;
using FMC.Shared.DTOs;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace FMC.Tests.Api;

/// <summary>
/// The full-batch page reads the persisted ledger, never the uploaded workbook.
/// This verifies the HTTP contract: route id and page/pageSize reach the query
/// and the paged batch result is returned unchanged.
/// </summary>
public sealed class BatchEndpointTests
{
    [Fact]
    public async Task GetBatch_BindsRouteIdAndPagingToTheQuery()
    {
        var batchId = Guid.NewGuid();
        var expected = new BatchDetailsResultDto
        {
            BatchId = batchId,
            Count = 3,
            TotalAmount = 300m,
            Statuses = new List<string> { "Approved" },
            Items = new List<TransactionDto>
            {
                new() { Id = Guid.NewGuid(), BatchId = batchId, Amount = 100m, Status = "Approved" }
            },
            TotalCount = 3,
            Page = 2,
            PageSize = 1
        };
        GetBatchTransactionsQuery? captured = null;
        var mediator = new Mock<IMediator>();
        mediator
            .Setup(m => m.Send(It.IsAny<GetBatchTransactionsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<BatchDetailsResultDto>, CancellationToken>((request, _) =>
                captured = request as GetBatchTransactionsQuery)
            .ReturnsAsync(expected);

        var response = await new TransactionsController(mediator.Object).GetBatch(batchId, 2, 1);

        var value = response.Value ?? (response.Result as OkObjectResult)?.Value as BatchDetailsResultDto;
        Assert.Same(expected, value);
        Assert.NotNull(captured);
        Assert.Equal(batchId, captured!.BatchId);
        Assert.Equal(2, captured.Page);
        Assert.Equal(1, captured.PageSize);
    }
}
