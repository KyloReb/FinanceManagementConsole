using System.Net.Http.Json;
using FMC.Shared.DTOs;

namespace FMC.Services.Api;

/// <summary>
/// Client-side service for handling financial requests to the API.
/// </summary>
public class ApiFinanceService
{
    private readonly HttpClient _httpClient;

    public ApiFinanceService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<decimal> GetTotalBalanceAsync()
    {
        return await _httpClient.GetFromJsonAsync<decimal>("api/accounts/balance/total");
    }

    public async Task<decimal> GetMonthlyExpensesAsync()
    {
        return await _httpClient.GetFromJsonAsync<decimal>("api/transactions/expenses/monthly");
    }

    public async Task<List<TransactionDto>> GetRecentTransactionsAsync(int count)
    {
        return await _httpClient.GetFromJsonAsync<List<TransactionDto>>($"api/transactions/recent?count={count}") ?? new();
    }

    /// <summary>Fetches one server-filtered page of ledger rows.</summary>
    public async Task<PagedTransactionResultDto> GetRecentTransactionsPagedAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        string? search = null,
        int page = 1,
        int pageSize = 50)
    {
        var query = new List<string> { "count=50" };
        if (fromDate.HasValue) query.Add($"fromDate={fromDate.Value.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}");
        if (toDate.HasValue) query.Add($"toDate={toDate.Value.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}");
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search)}");
        query.Add($"page={page}");
        query.Add($"pageSize={pageSize}");
        return await _httpClient.GetFromJsonAsync<PagedTransactionResultDto>(
            $"api/transactions/recent-paged?{string.Join("&", query)}") ?? new();
    }

    /// <summary>Fetches one server-filtered page of a batch and its whole-batch summary.</summary>
    public async Task<BatchDetailsResultDto> GetBatchDetailsAsync(Guid batchId, int page = 1, int pageSize = 50)
    {
        return await _httpClient.GetFromJsonAsync<BatchDetailsResultDto>(
            $"api/transactions/batch/{batchId:D}?page={page}&pageSize={pageSize}") ?? new();
    }

    public async Task<List<AccountDto>> GetAccountsAsync()
    {
        return await _httpClient.GetFromJsonAsync<List<AccountDto>>("api/accounts") ?? new();
    }

    public async Task AddTransactionAsync(TransactionDto transaction)
    {
        await _httpClient.PostAsJsonAsync("api/transactions", transaction);
    }
}
