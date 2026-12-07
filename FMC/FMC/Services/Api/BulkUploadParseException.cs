namespace FMC.Services.Api;

/// <summary>Frontend exception carrying the API's machine-readable upload failure code.</summary>
public sealed class BulkUploadParseException : Exception
{
    public string Code { get; }
    public Guid UploadCorrelationId { get; }

    public BulkUploadParseException(string code, string message, Guid uploadCorrelationId) : base(message)
    {
        Code = code;
        UploadCorrelationId = uploadCorrelationId;
    }
}
