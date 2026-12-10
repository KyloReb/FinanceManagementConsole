using System.Security.Claims;

namespace FMC.Authentication;

/// <summary>
/// One role/claim normalization path for both the server prerender bridge in
/// Program.cs and the Blazor AuthenticationStateProvider, so a user's roles
/// resolve identically whether a page is navigated to or refreshed.
/// </summary>
public static class AuthClaims
{
    private static readonly HashSet<string> RoleKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "role", "roles", ClaimTypes.Role,
        "http://schemas.microsoft.com/ws/2008/06/identity/claims/roles"
    };

    public static ClaimsPrincipal CreatePrincipal(IEnumerable<Claim> source, string authenticationType)
    {
        var normalized = new List<Claim>();
        foreach (var claim in source)
        {
            if (RoleKeys.Contains(claim.Type))
            {
                foreach (var role in SplitRoles(claim.Value))
                    normalized.Add(new Claim(ClaimTypes.Role, role));
                continue;
            }
            normalized.Add(new Claim(NormalizeKey(claim.Type), claim.Value));
        }
        return new ClaimsPrincipal(new ClaimsIdentity(normalized, authenticationType));
    }

    public static string NormalizeKey(string type) => type switch
    {
        "unique_name" or "name" => ClaimTypes.Name,
        "sub" => ClaimTypes.NameIdentifier,
        "email" => ClaimTypes.Email,
        _ => type
    };

    /// <summary>
    /// Tokens may carry either one claim per role or a single comma-separated
    /// value; IsInRole() only matches individual ClaimTypes.Role claims.
    /// </summary>
    public static IEnumerable<string> SplitRoles(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) yield break;
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            yield return part;
    }

    public static IReadOnlyList<string> RoleNames(ClaimsPrincipal principal) =>
        principal.Claims.Where(c => c.Type == ClaimTypes.Role || RoleKeys.Contains(c.Type))
            .SelectMany(c => SplitRoles(c.Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();
}
