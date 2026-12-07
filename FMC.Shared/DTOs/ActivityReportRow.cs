namespace FMC.Shared.DTOs;

/// <summary>
/// One row in a user activity export. Keeps report columns explicit so financial
/// and security activity can use different column sets.
/// </summary>
public sealed class ActivityReportRow
{
    public DateTime Date { get; set; }
    public string Cardholder { get; set; } = string.Empty;
    public string CardNumber { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public decimal? Amount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
}
