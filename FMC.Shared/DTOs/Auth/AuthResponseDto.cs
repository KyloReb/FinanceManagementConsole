namespace FMC.Shared.DTOs.Auth;

/// <summary>
/// Standardized authentication response containing the access token and user identity context.
/// </summary>
public class AuthResponseDto
{
    public string Token { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime Expiry { get; set; }
    public string UserId { get; set; } = string.Empty;

    /// <summary>The audit session id generated for this login.</summary>
    public Guid SessionId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Organization { get; set; }
}
