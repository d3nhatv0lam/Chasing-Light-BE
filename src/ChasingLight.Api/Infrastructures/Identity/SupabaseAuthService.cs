using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChasingLight.Api.DTOs.Auth;
using ChasingLight.Api.Exceptions;
using ChasingLight.Api.Infrastructures.Data;
using ChasingLight.Api.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChasingLight.Api.Infrastructures.Identity;

public class SupabaseAuthService : IAuthService
{
    private readonly HttpClient _httpClient;
    private readonly SupabaseOptions _options;
    private readonly ChasingLightDbContext _db;
    private readonly ILogger<SupabaseAuthService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public SupabaseAuthService(
        HttpClient httpClient,
        IOptions<SupabaseOptions> options,
        ChasingLightDbContext db,
        ILogger<SupabaseAuthService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _db = db;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_options.Url))
        {
            throw new InvalidOperationException("Supabase:Url is not configured.");
        }

        if (string.IsNullOrWhiteSpace(_options.PublishableKey))
        {
            throw new InvalidOperationException("Supabase:PublishableKey is not configured.");
        }

        if (_httpClient.BaseAddress is null)
        {
            _httpClient.BaseAddress = new Uri(_options.Url.TrimEnd('/') + "/");
        }
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            email = request.Email.Trim(),
            password = request.Password
        };

        return await SendAuthRequestAsync("auth/v1/signup", payload, isRegistration: true, cancellationToken);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            email = request.Email.Trim(),
            password = request.Password
        };

        return await SendAuthRequestAsync("auth/v1/token?grant_type=password", payload, isRegistration: false, cancellationToken);
    }

    public async Task<AuthResponse> LoginWithOAuthAsync(OAuthLoginRequest request, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            provider = request.Provider.Trim().ToLower(),
            id_token = request.IdToken.Trim(),
            nonce = request.Nonce
        };
        
        var authResponse = await SendAuthRequestAsync("auth/v1/token?grant_type=id_token", payload, isRegistration: false, cancellationToken);

        if (authResponse.UserId != Guid.Empty && !string.IsNullOrWhiteSpace(request.IdToken))
        {
            await SyncGoogleProfileIfEmptyAsync(authResponse.UserId, request.IdToken, cancellationToken);
        }

        return authResponse;
    }

    public async Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            refresh_token = request.RefreshToken.Trim()
        };

        return await SendAuthRequestAsync("auth/v1/token?grant_type=refresh_token", payload, isRegistration: false, cancellationToken);
    }

    private async Task SyncGoogleProfileIfEmptyAsync(Guid userId, string idToken, CancellationToken ct)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            if (!handler.CanReadToken(idToken)) return;

            var jwt = handler.ReadJwtToken(idToken);
            var googlePic = jwt.Claims.FirstOrDefault(c => c.Type == "picture")?.Value;
            var googleName = jwt.Claims.FirstOrDefault(c => c.Type == "name")?.Value;

            var profile = await _db.Profiles.FirstOrDefaultAsync(p => p.Id == userId, ct);
            if (profile is null) return;

            bool updated = false;

            // Fill-if-null: Chi dien neu profile chua tung co avatar hoac ten (khong ghi de anh tu upload)
            if (string.IsNullOrEmpty(profile.AvatarUrl) && !string.IsNullOrEmpty(googlePic))
            {
                profile.AvatarUrl = googlePic;
                updated = true;
            }

            if (string.IsNullOrEmpty(profile.DisplayName) && !string.IsNullOrEmpty(googleName))
            {
                profile.DisplayName = googleName;
                updated = true;
            }

            if (updated)
            {
                profile.UpdatedAt = DateTimeOffset.UtcNow;
                await _db.SaveChangesAsync(ct);
                _logger.LogInformation("Synced Google profile metadata for user {UserId}", userId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to sync Google OAuth profile metadata for user {UserId}", userId);
        }
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default)
    {
        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, "auth/v1/recover");
        requestMessage.Headers.Add("apikey", _options.PublishableKey);
        requestMessage.Content = JsonContent.Create(new { email = request.Email.Trim() });

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(requestMessage, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to connect to Supabase Auth service during forgot-password.");
            throw new AppException(
                "Unable to reach authentication service. Please try again later.",
                "AUTH_SERVICE_UNAVAILABLE",
                StatusCodes.Status503ServiceUnavailable);
        }

        if (!response.IsSuccessStatusCode)
        {
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var errorInfo = ParseSupabaseError(responseBody);
            _logger.LogWarning("Supabase Auth rejected forgot-password ({StatusCode}): {Message}", response.StatusCode, errorInfo.Message);

            if ((int)response.StatusCode == StatusCodes.Status429TooManyRequests)
            {
                throw new AppException(errorInfo.Message, "TOO_MANY_REQUESTS", StatusCodes.Status429TooManyRequests);
            }

            // Nuốt lỗi trả 200 cho client
        }
    }

    public async Task<VerifyRecoveryOtpResponse> VerifyRecoveryOtpAsync(VerifyRecoveryOtpRequest request, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            type = "recovery",
            email = request.Email.Trim(),
            token = request.Otp.Trim()
        };

        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, "auth/v1/verify");
        requestMessage.Headers.Add("apikey", _options.PublishableKey);
        requestMessage.Content = JsonContent.Create(payload);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(requestMessage, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to connect to Supabase Auth service during verify-recovery-otp.");
            throw new AppException(
                "Unable to reach authentication service. Please try again later.",
                "AUTH_SERVICE_UNAVAILABLE",
                StatusCodes.Status503ServiceUnavailable);
        }

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorInfo = ParseSupabaseError(responseBody);
            _logger.LogWarning("Supabase Auth rejected OTP verification ({StatusCode}): {Message}", response.StatusCode, errorInfo.Message);

            throw new AppException(
                errorInfo.Message,
                errorInfo.ErrorCode,
                (int)response.StatusCode
            );
        }

        var authData = JsonSerializer.Deserialize<SupabaseAuthResponse>(responseBody, JsonOptions);
        if (string.IsNullOrEmpty(authData?.AccessToken))
        {
            throw new AppException(
                "OTP verification failed: No recovery token issued.",
                "OTP_VERIFICATION_FAILED",
                StatusCodes.Status400BadRequest
            );
        }

        return new VerifyRecoveryOtpResponse(
            RecoveryToken: authData.AccessToken,
            ExpiresIn: authData.ExpiresIn,
            Email: request.Email.Trim()
        );
    }

    public async Task<AuthResponse> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        using var requestMessage = new HttpRequestMessage(HttpMethod.Put, "auth/v1/user");
        requestMessage.Headers.Add("apikey", _options.PublishableKey);
        requestMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.RecoveryToken.Trim());
        requestMessage.Content = JsonContent.Create(new { password = request.NewPassword });

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(requestMessage, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to connect to Supabase Auth service during reset-password.");
            throw new AppException(
                "Unable to reach authentication service. Please try again later.",
                "AUTH_SERVICE_UNAVAILABLE",
                StatusCodes.Status503ServiceUnavailable);
        }

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorInfo = ParseSupabaseError(responseBody);
            _logger.LogWarning("Supabase Auth rejected reset-password ({StatusCode}): {Message}", response.StatusCode, errorInfo.Message);

            throw new AppException(
                errorInfo.Message,
                errorInfo.ErrorCode,
                (int)response.StatusCode
            );
        }

        var updatedUser = JsonSerializer.Deserialize<SupabaseUserData>(responseBody, JsonOptions);
        if (string.IsNullOrWhiteSpace(updatedUser?.Email))
        {
            throw new AppException("Failed to determine account email after reset.", "RESET_PASSWORD_FAILED", StatusCodes.Status400BadRequest);
        }

        // Tự động đăng nhập với mật khẩu mới để cấp phiên mới tinh vào game
        return await LoginAsync(new LoginRequest(updatedUser.Email, request.NewPassword), cancellationToken);
    }

    public async Task<AuthResponse> ChangePasswordAsync(string userEmail, ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        // 1. Xác minh mật khẩu cũ bằng cách thử đăng nhập
        using var verifyMessage = new HttpRequestMessage(HttpMethod.Post, "auth/v1/token?grant_type=password");
        verifyMessage.Headers.Add("apikey", _options.PublishableKey);
        verifyMessage.Content = JsonContent.Create(new { email = userEmail, password = request.CurrentPassword });

        HttpResponseMessage verifyResponse;
        try
        {
            verifyResponse = await _httpClient.SendAsync(verifyMessage, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to connect to Supabase Auth service during change-password.");
            throw new AppException(
                "Unable to reach authentication service. Please try again later.",
                "AUTH_SERVICE_UNAVAILABLE",
                StatusCodes.Status503ServiceUnavailable);
        }

        if (!verifyResponse.IsSuccessStatusCode)
        {
            _logger.LogWarning("Supabase Auth rejected change-password verify ({StatusCode}) for {Email}", verifyResponse.StatusCode, userEmail);
            throw new AppException("Current password is incorrect.", "INVALID_CURRENT_PASSWORD", StatusCodes.Status400BadRequest);
        }

        var verifyBody = await verifyResponse.Content.ReadAsStringAsync(cancellationToken);
        var verifyData = JsonSerializer.Deserialize<SupabaseAuthResponse>(verifyBody, JsonOptions);
        if (string.IsNullOrEmpty(verifyData?.AccessToken))
        {
            throw new AppException("Failed to verify current password.", "INVALID_CURRENT_PASSWORD", StatusCodes.Status400BadRequest);
        }

        // 2. Cập nhật mật khẩu mới bằng token vừa lấy
        using var updateMessage = new HttpRequestMessage(HttpMethod.Put, "auth/v1/user");
        updateMessage.Headers.Add("apikey", _options.PublishableKey);
        updateMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", verifyData.AccessToken);
        updateMessage.Content = JsonContent.Create(new { password = request.NewPassword, data = new { has_password = true } });

        HttpResponseMessage updateResponse;
        try
        {
            updateResponse = await _httpClient.SendAsync(updateMessage, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to connect to Supabase Auth service during change-password update.");
            throw new AppException(
                "Unable to reach authentication service. Please try again later.",
                "AUTH_SERVICE_UNAVAILABLE",
                StatusCodes.Status503ServiceUnavailable);
        }

        var updateBody = await updateResponse.Content.ReadAsStringAsync(cancellationToken);

        if (!updateResponse.IsSuccessStatusCode)
        {
            var errorInfo = ParseSupabaseError(updateBody);
            _logger.LogWarning("Supabase Auth rejected change-password update ({StatusCode}): {Message}", updateResponse.StatusCode, errorInfo.Message);
            throw new AppException(errorInfo.Message, errorInfo.ErrorCode, (int)updateResponse.StatusCode);
        }

        // 3. Đăng nhập lại với mật khẩu mới để cấp phiên mới cho client
        return await LoginAsync(new LoginRequest(userEmail, request.NewPassword), cancellationToken);
    }

    public async Task<AuthResponse> SetPasswordAsync(string userAccessToken, string userEmail, SetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        // PUT auth/v1/user với Bearer = access token hiện tại
        using var requestMessage = new HttpRequestMessage(HttpMethod.Put, "auth/v1/user");
        requestMessage.Headers.Add("apikey", _options.PublishableKey);
        requestMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userAccessToken.Trim());
        requestMessage.Content = JsonContent.Create(new { password = request.NewPassword, data = new { has_password = true } });

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(requestMessage, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to connect to Supabase Auth service during set-password.");
            throw new AppException(
                "Unable to reach authentication service. Please try again later.",
                "AUTH_SERVICE_UNAVAILABLE",
                StatusCodes.Status503ServiceUnavailable);
        }

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorInfo = ParseSupabaseError(responseBody);
            _logger.LogWarning("Supabase Auth rejected set-password ({StatusCode}): {Message}", response.StatusCode, errorInfo.Message);
            throw new AppException(errorInfo.Message, errorInfo.ErrorCode, (int)response.StatusCode);
        }

        var updatedUser = JsonSerializer.Deserialize<SupabaseUserData>(responseBody, JsonOptions);
        var email = updatedUser?.Email ?? userEmail;

        // Đăng nhập lại bằng email+password mới để cấp phiên mới cho client
        return await LoginAsync(new LoginRequest(email, request.NewPassword), cancellationToken);
    }

    private async Task<AuthResponse> SendAuthRequestAsync(
        string endpoint, 
        object payload, 
        bool isRegistration, 
        CancellationToken cancellationToken)
    {
        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, endpoint);
        requestMessage.Headers.Add("apikey", _options.PublishableKey);
        requestMessage.Content = JsonContent.Create(payload);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(requestMessage, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to connect to Supabase Auth service.");
            throw new AppException(
                "Unable to reach authentication service. Please try again later.", 
                "AUTH_SERVICE_UNAVAILABLE", 
                StatusCodes.Status503ServiceUnavailable);
        }

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorInfo = ParseSupabaseError(responseBody);
            _logger.LogWarning("Supabase Auth rejected request ({StatusCode}): {Message}", response.StatusCode, errorInfo.Message);

            throw new AppException(
                errorInfo.Message,
                errorInfo.ErrorCode,
                (int)response.StatusCode
            );
        }

        var authData = JsonSerializer.Deserialize<SupabaseAuthResponse>(responseBody, JsonOptions);
        var userId = authData?.User?.Id ?? authData?.RootId ?? Guid.Empty;
        var email = authData?.User?.Email ?? authData?.RootEmail ?? string.Empty;

        // Trường hợp đăng ký khi Supabase BẬT tính năng Confirm Email
        // Supabase trả về 200 OK với thông tin User, nhưng session chưa được cấp (access_token = null).
        if (isRegistration && string.IsNullOrEmpty(authData?.AccessToken))
        {
            return new AuthResponse(
                AccessToken: null,
                RefreshToken: null,
                ExpiresIn: 0,
                UserId: userId,
                Email: email,
                RequiresEmailConfirmation: true
            );
        }

        if (authData?.AccessToken is null)
        {
            throw new AppException(
                "Authentication failed: No access token returned.",
                "AUTH_FAILED",
                StatusCodes.Status401Unauthorized
            );
        }

        return new AuthResponse(
            AccessToken: authData.AccessToken,
            RefreshToken: authData.RefreshToken ?? string.Empty,
            ExpiresIn: authData.ExpiresIn,
            UserId: userId,
            Email: email,
            RequiresEmailConfirmation: false
        );
    }

    private static (string Message, string ErrorCode) ParseSupabaseError(string responseBody)
    {
        try
        {
            var error = JsonSerializer.Deserialize<SupabaseErrorPayload>(responseBody, JsonOptions);
            var message = error?.ErrorDescription ?? error?.Msg ?? "Authentication failed.";
            var code = (error?.ErrorCode ?? error?.Error ?? "AUTH_ERROR").ToUpper().Replace(' ', '_');

            return (message, code);
        }
        catch
        {
            return ("Authentication failed.", "AUTH_ERROR");
        }
    }

    private record SupabaseAuthResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn,
        [property: JsonPropertyName("user")] SupabaseUserData? User,
        [property: JsonPropertyName("id")] Guid? RootId,
        [property: JsonPropertyName("email")] string? RootEmail
    );

    private record SupabaseUserData(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("email")] string? Email
    );

    private record SupabaseErrorPayload(
        [property: JsonPropertyName("msg")] string? Msg,
        [property: JsonPropertyName("error")] string? Error,
        [property: JsonPropertyName("error_description")] string? ErrorDescription,
        [property: JsonPropertyName("error_code")] string? ErrorCode
    );
}
