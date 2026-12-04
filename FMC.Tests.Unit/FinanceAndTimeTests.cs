using FMC.Shared.Time;
using FMC.Shared.Utils;

namespace FMC.Tests.Unit;

public class FinanceAndTimeTests
{
    [Theory]
    [InlineData(null, "****************")]
    [InlineData("   ", "****************")]
    [InlineData("1234567890", "1234567890")]
    [InlineData("1234567890123456", "123456******3456")]
    [InlineData("1234567890123456789", "123456*********6789")]
    public void MaskCard_KeepsFirstSixAndLastFourAndMasksTheMiddle(string? cardNumber, string expected)
    {
        Assert.Equal(expected, FinanceUtils.MaskCard(cardNumber));
    }

    [Fact]
    public void EnsureUtc_NormalisesUnspecifiedAndLocalValuesWithoutChangingInstant()
    {
        var unspecified = new DateTime(2026, 1, 15, 12, 30, 0, DateTimeKind.Unspecified);
        var utc = FmcDateTime.EnsureUtc(unspecified);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        Assert.Equal(unspecified.Ticks, utc.Ticks);

        var local = new DateTime(2026, 1, 15, 12, 30, 0, DateTimeKind.Local);
        var fromLocal = FmcDateTime.EnsureUtc(local);
        Assert.Equal(DateTimeKind.Utc, fromLocal.Kind);
        Assert.Equal(local.ToUniversalTime(), fromLocal);

        var alreadyUtc = new DateTime(2026, 1, 15, 12, 30, 0, DateTimeKind.Utc);
        Assert.Equal(alreadyUtc, FmcDateTime.EnsureUtc(alreadyUtc));
    }

    [Fact]
    public void ToPhilippines_ConvertsUtcMidnightBoundaryToEightAmNextDay()
    {
        var utc = new DateTime(2026, 1, 15, 16, 30, 0, DateTimeKind.Utc);

        var pht = FmcDateTime.ToPhilippines(utc);

        Assert.Equal(new DateTime(2026, 1, 16, 0, 30, 0), pht);
        Assert.Equal("2026-01-16 00:30 PHT", FmcDateTime.FormatPhilippines(utc, "yyyy-MM-dd HH:mm"));
        Assert.EndsWith(" PHT", FmcDateTime.FormatPhilippinesNow(), StringComparison.Ordinal);
    }

    [Fact]
    public void WithRecordedAt_PrefixesBodyWithPhilippineLocalTimestamp()
    {
        var utc = new DateTime(2026, 1, 15, 16, 30, 0, DateTimeKind.Utc);

        var formatted = FinancialAuditFormatter.WithRecordedAt("Wallet synced", utc);

        Assert.Equal("Recorded: 2026-01-16 00:30:00.000 PHT | Wallet synced", formatted);
    }

    [Fact]
    public void MotherAccountAdjustment_DescribesCreditDirectionBalancesAndTransaction()
    {
        var txnId = Guid.NewGuid();

        var detail = FinancialAuditFormatter.MotherAccountAdjustment(
            formerWallet: 1_000m,
            formerUsage: 200m,
            formerRemaining: 800m,
            formerMotherBalance: 800m,
            adjustmentAmount: 500m,
            newMotherBalance: 1_300m,
            newWallet: 1_500m,
            newUsage: 200m,
            newRemaining: 1_300m,
            transactionId: txnId,
            memo: "Payroll top-up",
            adminEmail: "admin@example.test",
            accountNumber: "6364112345678901");

        Assert.Contains("CREDIT mother account by", detail, StringComparison.Ordinal);
        Assert.Contains("Memo: Payroll top-up", detail, StringComparison.Ordinal);
        Assert.Contains("Admin: admin@example.test", detail, StringComparison.Ordinal);
        Assert.Contains("Acct: 6364112345678901", detail, StringComparison.Ordinal);
        Assert.Contains($"Txn: {txnId}", detail, StringComparison.Ordinal);
        Assert.Contains("Before — Wallet:", detail, StringComparison.Ordinal);
        Assert.Contains("After — Wallet:", detail, StringComparison.Ordinal);
        Assert.StartsWith("Recorded: ", detail, StringComparison.Ordinal);
        Assert.EndsWith(" PHT |", detail.Substring(0, detail.IndexOf('|') + 1), StringComparison.Ordinal);
    }

    [Fact]
    public void MotherAccountAdjustment_NegativeAmount_IsRecordedAsDebit()
    {
        var detail = FinancialAuditFormatter.MotherAccountAdjustment(
            100m, 0m, 100m, 100m, -25m, 75m, 75m, 0m, 75m,
            Guid.NewGuid(), null, null);

        Assert.Contains("DEBIT mother account by", detail, StringComparison.Ordinal);
        Assert.Contains("Memo: —", detail, StringComparison.Ordinal);
        Assert.Contains("Admin: —", detail, StringComparison.Ordinal);
        Assert.DoesNotContain("Acct:", detail, StringComparison.Ordinal);
    }

    [Fact]
    public void SyncLimitReset_RecordsDailyResetAndDefaultsAdminToSystem()
    {
        var detail = FinancialAuditFormatter.SyncLimitReset(900m, 100m, 800m, 1_000m, 0m, 1_000m);

        Assert.Contains("Daily wallet reset", detail, StringComparison.Ordinal);
        Assert.Contains("Admin: System", detail, StringComparison.Ordinal);
        Assert.Contains("Before — Wallet:", detail, StringComparison.Ordinal);
        Assert.Contains("After — Wallet:", detail, StringComparison.Ordinal);
    }
}
