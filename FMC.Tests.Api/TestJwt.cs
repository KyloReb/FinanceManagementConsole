using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace FMC.Tests.Api;

/// <summary>
/// Creates synthetic, short-lived JWTs signed with a test-only key. No production
/// secret or credential is ever used by the contract-test suite.
/// </summary>
internal static class TestJwt
{
    public const string Key = "test-only-signing-key-not-a-real-secret-0123456789";
    public const string Issuer = "FMC.Tests.Api";
    public const string Audience = "FMC.Tests.Api.Client";

    public static string CreateToken(
        IEnumerable<string> roles,
        IEnumerable<KeyValuePair<string, string>>? additionalClaims = null)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, "contract-test-user"),
            new(ClaimTypes.Name, "contract-test-user")
        };

        foreach (var role in roles)
        {
            // JwtBearer maps "role" to ClaimTypes.Role on validation. Include both
            // spellings so role checks work whether or not that mapping is applied.
            claims.Add(new Claim("role", role));
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        if (additionalClaims is not null)
        {
            foreach (var claim in additionalClaims)
            {
                claims.Add(new Claim(claim.Key, claim.Value));
            }
        }

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key)),
                SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
