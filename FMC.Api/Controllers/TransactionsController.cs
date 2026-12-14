using FMC.Application.Transactions.Commands;
using FMC.Application.Transactions.Queries;
using FMC.Shared.DTOs;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FMC.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class TransactionsController : ControllerBase
{
    private readonly IMediator _mediator;

    public TransactionsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpGet("recent")]
    public async Task<ActionResult<List<TransactionDto>>> GetRecent([FromQuery] int count = 10)
    {
        var result = await _mediator.Send(new GetRecentTransactionsQuery(count));
        return result.Items;
    }

    /// <summary>Server-filtered, paged transaction rows for the ledger table.</summary>
    [HttpGet("recent-paged")]
    public async Task<ActionResult<PagedTransactionResultDto>> GetRecentPaged(
        [FromQuery] int count = 50,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        return await _mediator.Send(new GetRecentTransactionsQuery(count, fromDate, toDate, search, page, pageSize));
    }

    /// <summary>
    /// One page of the transactions persisted for a batch, plus the whole-batch
    /// summary. Rows are tenant-scoped by the EF query filters; no workbook file
    /// is involved.
    /// </summary>
    [HttpGet("batch/{batchId:guid}")]
    public async Task<ActionResult<BatchDetailsResultDto>> GetBatch(
        Guid batchId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        return await _mediator.Send(new GetBatchTransactionsQuery(batchId, page, pageSize));
    }

    [HttpGet("expenses/monthly")]
    public async Task<ActionResult<decimal>> GetMonthlyExpenses()
    {
        return await _mediator.Send(new GetMonthlyExpensesQuery());
    }

    [HttpPost]
    public async Task<ActionResult<Guid>> AddTransaction([FromBody] TransactionDto transaction)
    {
        var id = await _mediator.Send(new AddTransactionCommand(transaction));
        return Ok(id);
    }
}
