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
            return await base.SendAsync(request, cancellationToken);
        }

        ForwardUserAgent(request);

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
            var tokenSnippet = token!.Length > 15 ? token.Substring(0, 10) + "..." : token;
            _logger.LogInformation("[AuthHandler] Attaching Bearer token (Len: {Len}) to request {Url}", token.Length, request.RequestUri);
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
            // Clear, actionable log when the API cannot be reached (connection refused, DNS, etc.)
            _logger.LogError(ex, "[AuthHandler] Initial request failed to {Url}: {Message}", request.RequestUri, ex.Message);

            // Attempt simple fallbacks for localhost development: try alternate schemes/ports (https<->http, 7026/7027)
            try
            {
                var orig = request.RequestUri;
                if (orig != null && string.Equals(orig.Host, "localhost", StringComparison.OrdinalIgnoreCase))
                {
                    var tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var candidatePorts = new[] { orig.Port, 7026, 7027 };
                    var candidateSchemes = new[] { "https", "http" };

                    foreach (var scheme in candidateSchemes)
                    {
                        foreach (var port in candidatePorts)
                        {
                            if (port <= 0) continue;
                            var builder = new UriBuilder(orig) { Scheme = scheme, Port = port };
                            var candidate = builder.Uri;
                            var key = candidate.ToString();
                            if (key == orig.ToString() || tried.Contains(key)) continue;
                            tried.Add(key);

                            _logger.LogInformation("[AuthHandler] Retrying request to fallback endpoint {Url}", candidate);
                            var cloned = await CloneHttpRequestMessageAsync(request, candidate, cancellationToken);
                            try
                            {
                                var resp = await base.SendAsync(cloned, cancellationToken);
                                return resp;
                            }
                            catch (System.Net.Http.HttpRequestException rex)
                            {
                                _logger.LogDebug(rex, "[AuthHandler] Fallback to {Url} failed: {Msg}", candidate, rex.Message);
                                // try next
                            }
                        }
                    }
                }
            }
            catch (Exception fallbackEx)
            {
                _logger.LogDebug(fallbackEx, "[AuthHandler] Fallback attempts failed or could not be performed.");
            }

            // Instead of letting the HttpRequestException bubble up and crash the circuit,
            // return a ServiceUnavailable response so callers can handle an unreachable API
            // (e.g., show a maintenance/connection error) without an unhandled exception.
            _logger.LogWarning(ex, "[AuthHandler] API unreachable after fallback attempts for {Url}. Returning 503 ServiceUnavailable.", request.RequestUri);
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

    private static async Task<HttpRequestMessage> CloneHttpRequestMessageAsync(HttpRequestMessage original, Uri newUri, CancellationToken cancellationToken)
    {
        var clone = new HttpRequestMessage(original.Method, newUri);

        // Copy the request content (if any) into a buffered array so it can be resent
        if (original.Content != null)
        {
            var bytes = await original.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var byteContent = new ByteArrayContent(bytes);
            // copy content headers
            foreach (var h in original.Content.Headers)
                byteContent.Headers.TryAddWithoutValidation(h.Key, h.Value);
            clone.Content = byteContent;
        }

        // Copy request headers
        foreach (var header in original.Headers)
        {
            // Some headers like Host are restricted
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        // Copy properties if present (for completeness)
        foreach (var prop in original.Options)
        {
            // HttpRequestMessage.Options is a HttpRequestOptionsKey collection in newer runtimes; skip copying complex values
        }

        return clone;
    }
}
