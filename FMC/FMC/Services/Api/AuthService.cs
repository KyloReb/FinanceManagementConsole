using Microsoft.JSInterop;
using System.Net;
using System.Net.Http.Json;
using FMC.Authentication;
using FMC.Shared.DTOs.Auth;
using Microsoft.AspNetCore.Components.Authorization;

namespace FMC.Services.Api;

public class AuthService
{
    private readonly HttpClient _httpClient;
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly IJSRuntime _js;

    public Task<AuthenticationState> GetAuthenticationStateAsync() => _authStateProvider.GetAuthenticationStateAsync();

    public AuthService(HttpClient httpClient, AuthenticationStateProvider authStateProvider, IJSRuntime js)
    {
        _httpClient = httpClient;
        _authStateProvider = authStateProvider;
        _js = js;
    }

    public async Task<(AuthResponseDto? Result, HttpStatusCode StatusCode, int RetryAfterSeconds, int RemainingAttempts)> Login(LoginRequestDto loginRequest)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("api/auth/login", loginRequest);
            var body = await response.Content.ReadAsStringAsync();

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var parsed = TryDeserialize<RateLimitResponse>(body);
                return (null, HttpStatusCode.TooManyRequests, parsed?.RetryAfter ?? 60, 0);
            }
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                var parsed = TryDeserialize<UnauthorizedResponse>(body);
                return (null, response.StatusCode, 0, parsed?.RemainingAttempts ?? 0);
            }
            if (!response.IsSuccessStatusCode)
                return (null, response.StatusCode, 0, 0);

            var result = System.Text.Json.JsonSerializer.Deserialize<AuthResponseDto>(body,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (result != null)
            {
                await _js.InvokeVoidAsync("secureCookieHelper.setSecureCookie", result.Token, loginRequest.RememberMe);
                ((ApiAuthenticationStateProvider)_authStateProvider).MarkUserAsAuthenticated(result.Token);
            }

            return (result, HttpStatusCode.OK, 0, 0);
        }
        catch (Exception ex)
        {
            System.Console.WriteLine($"[AuthService.Login] Exception: {ex.Message}");
            return (null, HttpStatusCode.ServiceUnavailable, 0, 0);
        }
    }

    private record RateLimitResponse(string? Message, int RetryAfter, int RemainingAttempts = 0);
    private record UnauthorizedResponse(string? Message, int RemainingAttempts = 0);

    private static T? TryDeserialize<T>(string json) where T : class
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<T>(json,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> Register(RegisterRequestDto registerRequest)
    {
        var response = await _httpClient.PostAsJsonAsync("api/auth/register", registerRequest);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> VerifyEmail(VerifyEmailRequestDto request)
    {
        var response = await _httpClient.PostAsJsonAsync("api/auth/verify-email", request);
        return response.IsSuccessStatusCode;
    }

    public async Task<ForgotPasswordResponseDto?> ForgotPassword(ForgotPasswordRequestDto request)
    {
        var response = await _httpClient.PostAsJsonAsync("api/auth/forgot-password", request);
        Console.WriteLine($"[AuthService.ForgotPassword] HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        if (!response.IsSuccessStatusCode) return null;
        
        var content = await response.Content.ReadFromJsonAsync<ForgotPasswordResponseDto>();
        return content;
    }

    public async Task<bool> ResetPassword(ResetPasswordRequestDto request)
    {
        var response = await _httpClient.PostAsJsonAsync("api/auth/reset-password", request);
        var body = await response.Content.ReadAsStringAsync();
        Console.WriteLine($"[AuthService.ResetPassword] HTTP {(int)response.StatusCode} {response.ReasonPhrase} Body={body}");
        return response.IsSuccessStatusCode;
    }

    public async Task Logout(string userId)
    {
        await _httpClient.PostAsync($"api/auth/logout?userId={userId}", null);
        await _js.InvokeVoidAsync("secureCookieHelper.deleteSecureCookie");
        ((ApiAuthenticationStateProvider)_authStateProvider).MarkUserAsLoggedOut();
    }

    public async Task<bool> InitiatePasswordChange(ChangePasswordRequestDto request)
    {
        var response = await _httpClient.PostAsJsonAsync("api/auth/change-password/initiate", request);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> CompletePasswordChange(VerifyPasswordChangeDto request)
    {
        var response = await _httpClient.PostAsJsonAsync("api/auth/change-password/complete", request);
        return response.IsSuccessStatusCode;
    }

    public async Task<FMC.Shared.DTOs.User.UserDto?> GetCurrentUserAsync()
    {
        var response = await _httpClient.GetAsync("api/users/me");
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<FMC.Shared.DTOs.User.UserDto>();
    }
}
