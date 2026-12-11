using FMC.Components.Shared;

namespace FMC.Tests.Component;

public sealed class BulkAuditGrouperTests
{
    [Fact]
    public void GetField_ReadsPascalCaseBulkMetadataWithCamelCaseName()
    {
        const string details = """
            {"UploadCorrelationId":"c-1","Sha256":"abc123","ValidCount":23,"RowCount":24,"PasswordProtected":true}
            """;

        Assert.Equal("c-1", BulkAuditGrouper.GetField(details, "uploadCorrelationId"));
        Assert.Equal("abc123", BulkAuditGrouper.GetField(details, "sha256"));
        Assert.Equal("23", BulkAuditGrouper.GetField(details, "validCount"));
        Assert.Equal("24", BulkAuditGrouper.GetField(details, "rowCount"));
        Assert.Equal("True", BulkAuditGrouper.GetField(details, "passwordProtected"));
    }

    [Fact]
    public void GetCorrelation_ToleratesRecordedPrefixOnFinancialDetails()
    {
        const string details = "Recorded: Dec 10, 2026 16:15:56 | {\"UploadCorrelationId\":\"batch-42\",\"ItemCount\":2}";

        Assert.Equal("batch-42", BulkAuditGrouper.GetCorrelation(details));
    }

    [Fact]
    public void GetField_ReturnsNullForMissingField()
    {
        Assert.Null(BulkAuditGrouper.GetField("{\"UploadCorrelationId\":\"c-1\"}", "sha256"));
        Assert.Null(BulkAuditGrouper.GetField("not json", "sha256"));
    }
}
