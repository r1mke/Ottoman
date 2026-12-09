namespace Ottoman.Application.Auth;

public interface IAuthService
{
    /// <summary>
    /// Creates a Client account. Never reveals whether the email already existed:
    /// the caller always sees the same outcome for valid input.
    /// </summary>
    Task<AuthResult<bool>> RegisterAsync(RegisterRequest request, CancellationToken ct);

    Task<AuthResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct);

    /// <summary>Rotates the refresh token. Presenting an already-used token revokes the whole session set.</summary>
    Task<AuthResult<AuthResponse>> RefreshAsync(string refreshToken, CancellationToken ct);

    Task LogoutAsync(string refreshToken, CancellationToken ct);

    /// <summary>Always completes the same way regardless of whether the account exists.</summary>
    Task ForgotPasswordAsync(string email, CancellationToken ct);

    Task<AuthResult<bool>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct);

    Task<AuthResult<bool>> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken ct);

    /// <summary>
    /// A client asks to change their own sign-in address (password required). Nothing changes yet: a code goes to the new
    /// address, and <see cref="ConfirmEmailChangeAsync"/> applies it. Staff addresses are changed by the admin.
    /// </summary>
    Task<AuthResult<bool>> ChangeEmailAsync(string userId, ChangeEmailRequest request, CancellationToken ct);

    /// <summary>Applies the change with the code from the new address; the old address is told.</summary>
    Task<AuthResult<bool>> ConfirmEmailChangeAsync(string userId, ConfirmEmailChangeRequest request, CancellationToken ct);

    Task<UserDto?> GetProfileAsync(string userId, CancellationToken ct);

    Task<Ottoman.Application.Common.Result<UserDto>> UpdateProfileAsync(string userId, UpdateProfileRequest request, CancellationToken ct);
}
