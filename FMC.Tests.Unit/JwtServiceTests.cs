using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FMC.Infrastructure.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FMC.Tests.Unit;

public class JwtServiceTests
{
    // Synthetic, test-only material. Never used by any application environment.
    private const string TestSigningKey = "test-only-signing-key-not-a-real-secret-0123456789";
    private const string DifferentTestSigningKey = "different-test-only-signing-key-not-a-real-secret-9876543210";
    private const string Issuer = "fmc-unit-tests";
    private const string Audience = "fmc-unit-tests-clients";

    [Fact]
    public void GeneratedToken_HasExpectedClaimsIssuerAudienceAndFutureExpiry()
    {
        var token = CreateService(60).GenerateToken(
            "user-1",
            "user@example.test",
            "Juan",
            "Dela Cruz",
            new[] { "User", "Approver" },
            "Acme Corp",
            "11111111-1111-1111-1111-111111111111");

        var handler = NewHandler();
        var principal = handler.ValidateToken(token, ValidationParameters(), out var validatedToken);
        var jwt = Assert.IsType<JwtSecurityToken>(validatedToken);

        Assert.Equal(Issuer, jwt.Issuer);
        Assert.Equal(new[] { Audience }, jwt.Audiences);
        Assert.Equal("user-1", principal.FindFirst("sub")?.Value);
        Assert.Equal("user@example.test", principal.FindFirst("email")?.Value);
        Assert.Equal("Juan", principal.FindFirst("firstName")?.Value);
        Assert.Equal("Dela Cruz", principal.FindFirst("lastName")?.Value);
        Assert.Equal("Acme Corp", principal.FindFirst("organization")?.Value);
        Assert.Equal("11111111-1111-1111-1111-111111111111", principal.FindFirst("OrganizationId")?.Value);
        Assert.Equal(
            new[] { "Approver", "User" },
            principal.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value).OrderBy(r => r));
        Assert.Equal("Juan Dela Cruz", principal.FindFirst(ClaimTypes.Name)?.Value);
        Assert.True(jwt.ValidTo > DateTime.UtcNow, "Token should expire in the future.");
        Assert.True(jwt.ValidTo - DateTime.UtcNow <= TimeSpan.FromHours(1));
    }

    [Fact]
    public void NegativeExpirySetting_ProducesTokenThatFailsLifetimeValidation()
    {
        var token = CreateService(-5).GenerateToken(
            "user-1", "user@example.test", "Juan", "Dela Cruz", Array.Empty<string>(), null, null);

        var handler = NewHandler();

        Assert.Throws<SecurityTokenExpiredException>(
            () => handler.ValidateToken(token, ValidationParameters(), out _));
    }

    [Fact]
    public void ManuallyCraftedExpiredToken_IsRejected()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expired = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: new[] { new Claim(JwtRegisteredClaimNames.Sub, "user-1") },
            notBefore: DateTime.UtcNow.AddHours(-2),
            expires: DateTime.UtcNow.AddHours(-1),
            signingCredentials: credentials);
        var token = new JwtSecurityTokenHandler().WriteToken(expired);

        Assert.Throws<SecurityTokenExpiredException>(
            () => NewHandler().ValidateToken(token, ValidationParameters(), out _));
    }

    [Fact]
    public void TokenSignedWithAnotherKey_FailsSignatureValidation()
    {
        var token = CreateService(60).GenerateToken(
            "user-1", "user@example.test", null, null, new[] { "User" }, null, null);

        Assert.ThrowsAny<SecurityTokenException>(
            () => NewHandler().ValidateToken(token, ValidationParameters(DifferentTestSigningKey), out _));
    }

    [Fact]
    public void TamperedSignature_FailsSignatureValidationWithOriginalKey()
    {
        var token = CreateService(60).GenerateToken(
            "user-1", "user@example.test", null, null, new[] { "User" }, null, null);

        var segments = token.Split('.');
        Assert.Equal(3, segments.Length);
        segments[2] = (segments[2][0] == 'A' ? "B" : "A") + segments[2][1..];
        var tampered = string.Join('.', segments);

        Assert.ThrowsAny<SecurityTokenException>(
            () => NewHandler().ValidateToken(tampered, ValidationParameters(), out _));
    }

    [Fact]
    public void GenerateRefreshToken_ReturnsUniqueRandomBase64EncodedBytes()
    {
        var service = CreateService(60);

        var first = service.GenerateRefreshToken();
        var second = service.GenerateRefreshToken();

        Assert.NotEqual(first, second);
        Assert.Equal(44, first.Length);
        Assert.Equal(32, Convert.FromBase64String(first).Length);
        Assert.Equal(32, Convert.FromBase64String(second).Length);
    }

    private static JwtService CreateService(int expiryMinutes) => new(Options.Create(new JwtSettings
    {
        Secret = TestSigningKey,
        Issuer = Issuer,
        Audience = Audience,
        ExpiryMinutes = expiryMinutes,
        RefreshTokenExpiryDays = 1
    }));

    private static JwtSecurityTokenHandler NewHandler() => new() { MapInboundClaims = false };

    private static TokenValidationParameters ValidationParameters(string signingKey = TestSigningKey) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = Issuer,
        ValidateAudience = true,
        ValidAudience = Audience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero,
        RequireSignedTokens = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey))
    };
}
