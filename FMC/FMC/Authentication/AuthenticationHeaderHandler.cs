using System.Net.Http.Headers;
using Microsoft.JSInterop;
using System.Text.Json;

namespace FMC.Authentication;

/// <summary>
/// A delegating handler that automatically retrieves the JWT token from browser local storage 
/// and attaches it to the Authorization header for all outgoing API requests.
/// </summary>
public class AuthenticationHeaderHandler : DelegatingHandler
{
    private readonly Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider _authStateProvider;
    private readonly Microsoft.AspNetCore.Http.IHttpContextAccessor _httpContextAccessor;
    private readonly Microsoft.Extensions.Logging.ILogger<AuthenticationHeaderHandler> _logger;

    public AuthenticationHeaderHandler(
        Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider authStateProvider,
        Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor,
        Microsoft.Extensions.Logging.ILogger<AuthenticationHeaderHandler> logger)
    {
        _authStateProvider = authStateProvider;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string? token = null;

        // 1. Skip token attachment for Auth endpoints (Login, Register, etc.)
        // These MUST be anonymous. However, Logout NOW requires authorization to track identifiers.
        bool isAuthEndpoint = request.RequestUri?.PathAndQuery.Contains("/api/auth/", StringComparison.OrdinalIgnoreCase) == true;
        bool isLogout = request.RequestUri?.PathAndQuery.Contains("logout", StringComparison.OrdinalIgnoreCase) == true;

        if (isAuthEndpoint && !isLogout)
        {
            // Even if anonymous, we still want to forward the User-Agent for audit logs
            ForwardUserAgent(request);
            ForwardClientIp(request);
            return await base.SendAsync(request, cancellationToken);
        }

        ForwardUserAgent(request);
        ForwardClientIp(request);

        try
        {
            var authState = await _authStateProvider.GetAuthenticationStateAsync();
            if (authState.User.Identity?.IsAuthenticated == true)
            {
                if (_authStateProvider is ApiAuthenticationStateProvider apiStateProv)
                {
                    token = apiStateProv.CurrentToken; 
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug("[AuthHandler] Could not resolve identity from provider: {Msg}", ex.Message);
        }

        // 2. Validate token existence and freshness
        bool isTokenValid = !string.IsNullOrEmpty(token);
        
        // Optional: Proactive Expiry Check (Minimal parsing of UTC 'exp' claim)
        if (isTokenValid)
        {
            try 
            {
                var parts = token!.Split('.');
                if (parts.Length > 1)
                {
                    var payload = parts[1]
                        .Replace('-', '+')
                        .Replace('_', '/');
                    while (payload.Length % 4 != 0) payload += "=";
                    var jsonBytes = Convert.FromBase64String(payload);
                    using var doc = JsonDocument.Parse(jsonBytes);
                    if (doc.RootElement.TryGetProperty("exp", out var expProp))
                    {
                        var expUnix = expProp.GetInt64();
                        var expTime = DateTimeOffset.FromUnixTimeSeconds(expUnix);
                        if (expTime <= DateTimeOffset.UtcNow.AddSeconds(5)) // 5s buffer
                        {
                            _logger.LogWarning("[AuthHandler] Token for {Url} is EXPIRED. Skipping attachment.", request.RequestUri);
                            isTokenValid = false;
                        }
                    }
                }
            }
            catch { /* Ignore parse errors - let the API handle validation if unsure */ }
        }

        // 3. Attach the token if one is found and valid
        if (request.Headers.Authorization == null && isTokenValid)
        {
            _logger.LogDebug("[AuthHandler] Attaching Bearer token (Len: {Len}) to request {Url}", token!.Length, request.RequestUri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        else if (request.Headers.Authorization != null)
        {
             _logger.LogInformation("[AuthHandler] Request {Url} already has Authorization header. Skipping attachment.", request.RequestUri);
        }
        else 
        {
             _logger.LogWarning("[AuthHandler] NO VALID TOKEN FOUND for request {Url}", request.RequestUri);
        }

        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                _logger.LogError("[AuthHandler] API REJECTED REQUEST (401) for {Url} despite having token: {HasToken}", request.RequestUri, !string.IsNullOrEmpty(token));

                // Clear stale auth state so the app redirects to login on next render cycle
                if (_authStateProvider is ApiAuthenticationStateProvider apiProv)
                {
                    _logger.LogWarning("[AuthHandler] Clearing expired auth state. User will be redirected to /login.");
                    apiProv.MarkUserAsLoggedOut();
                }
            }
            return response;
        }
        catch (System.Net.Http.HttpRequestException ex)
        {
            // No endpoint fallback: a configured BaseUrl is the single source of truth.
            // Retrying a failed POST against another port could double-process money movement.
            // Return 503 so callers can render an actionable connection/maintenance error.
            _logger.LogError(ex, "[AuthHandler] API unreachable at {Url}: {Message}", request.RequestUri, ex.Message);
            var unavailable = new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable)
            {
                RequestMessage = request,
                Content = new System.Net.Http.StringContent($"API unreachable: {ex.Message}")
            };
            return unavailable;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (ObjectDisposedException)
        {
            throw new OperationCanceledException("Request cancelled: HTTP handler was disposed (circuit ended).");
        }
    }

    private void ForwardUserAgent(HttpRequestMessage request)
    {
        try
        {
            // In Blazor Server, retrieve the original browser's User-Agent via HttpContext
            var context = _httpContextAccessor.HttpContext;
            if (context != null)
            {
                var userAgent = context.Request.Headers.UserAgent.ToString();
                if (!string.IsNullOrEmpty(userAgent) && !request.Headers.UserAgent.Any())
                {
                    request.Headers.UserAgent.ParseAdd(userAgent);
                }
            }
        }
        catch { /* Diagnostic: Forwarding failed, fallback to default HttpClient behavior */ }
    }

    private void ForwardClientIp(HttpRequestMessage request)
    {
        try
        {
            var context = _httpContextAccessor.HttpContext;
            var ip = context?.Connection?.RemoteIpAddress?.ToString();
            if (!string.IsNullOrEmpty(ip)
                && !request.Headers.Contains("X-FMC-Client-IP"))
            {
                request.Headers.TryAddWithoutValidation("X-FMC-Client-IP", ip);
            }
        }
        catch { /* Telemetry is best-effort; the API falls back to the socket address. */ }
    }
}
