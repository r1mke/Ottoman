using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Ottoman.Application.Auth;
using Ottoman.Application.Common;
using Ottoman.Application.Notifications;
using Ottoman.Contracts;
using Ottoman.Domain;
using Ottoman.Domain.Entities;
using Ottoman.Infrastructure.Identity;
using Ottoman.Infrastructure.Images;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Infrastructure.Auth;

public class AuthService(
    OttomanDbContext db,
    UserManager<AppUser> users,
    ITokenService tokens,
    IOutbox outbox,
    IOptions<JwtOptions> jwt,
    IResetTokenVault vault,
    IAccessGate gate,
    ImageUrlBuilder images,
    TimeProvider clock) : IAuthService
{
    private const string GenericLoginError = "Neispravan email ili lozinka.";
    private const string BlockedLoginError = "Vaš nalog je blokiran. Obratite se salonu.";
    private const string DeactivatedLoginError = "Vaš nalog je deaktiviran. Obratite se administratoru.";
    private const string GenericTokenError = "Sesija je istekla. Prijavite se ponovo.";

    private const string EmailChangeProvider = "Ottoman";
    private const string EmailChangeName = "EmailChange";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // ---------------------------------------------------------------- register

    public async Task<AuthResult<bool>> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = EmailAddresses.Normalize(request.Email);
        var fullName = $"{request.FirstName.Trim()} {request.LastName.Trim()}"; // trimmed parts: the greeting must not get a double space

        // Checked before the address is looked at, so the answer says nothing about existing accounts.
        if (!await db.Cities.AnyAsync(c => c.Id == request.CityId, ct))
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, PhoneRules.UnknownCity);

        var existing = await users.FindByEmailAsync(email);
        if (existing is not null)
        {
            // Indistinguishable from a fresh registration, in the answer and in the time it takes: the same account
            // write (hash, Identity's checks, insert, role) runs for a throwaway address and is rolled back.
            await RehearseRegistrationAsync(request, ct);
            outbox.Enqueue(new RegistrationAttemptedForExistingAccount(existing.Email!, existing.FullName));
            await db.SaveChangesAsync(ct);
            return AuthResult<bool>.Ok(true);
        }

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PhoneNumber = request.Phone!.Trim(),
            Address = request.Address!.Trim(),
            CityId = request.CityId!.Value,
            RegisteredAtUtc = Now,
        };

        // The role is fixed here, never taken from the request.
        var strategy = db.Database.CreateExecutionStrategy();
        IdentityResult? failure = null;
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                failure = created;
                return;
            }
            await users.AddToRoleAsync(user, Roles.Client);
            outbox.Enqueue(new UserRegistered(user.Id, user.Email!, fullName));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });

        if (failure is null) return AuthResult<bool>.Ok(true);

        var duplicate = failure.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName");
        if (duplicate) return AuthResult<bool>.Ok(true); // lost a race with another registration

        return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, failure.Errors.Select(e => e.Description).ToArray());
    }

    /// <summary>
    /// Does what creating an account does, inside a transaction that is always rolled back, so a registration for an
    /// existing address costs as much as a new one (measured: without it the existing-address path was ~20-200 ms
    /// faster, enough to tell over a few dozen tries whether an address has an account).
    /// </summary>
    private async Task RehearseRegistrationAsync(RegisterRequest request, CancellationToken ct)
    {
        var decoyEmail = $"decoy-{Guid.NewGuid():N}@invalid.local";
        var decoy = new AppUser
        {
            UserName = decoyEmail,
            Email = decoyEmail,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PhoneNumber = request.Phone!.Trim(),
            Address = request.Address!.Trim(),
            CityId = request.CityId!.Value,
            RegisteredAtUtc = Now,
        };
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                if ((await users.CreateAsync(decoy, request.Password)).Succeeded)
                    await users.AddToRoleAsync(decoy, Roles.Client);
                await tx.RollbackAsync(ct);
            });
        }
        finally
        {
            // Nothing of the rehearsal may be saved later by mistake.
            db.ChangeTracker.Clear();
        }
    }

    // ------------------------------------------------------------------- login

    public async Task<AuthResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        // The field takes an e-mail or a user name (the seeded demo accounts "desktop", "mobile"); exactly one lookup
        // either way, so the time taken does not depend on which kind of identifier exists.
        var login = request.Email.Trim();
        var user = LoginNames.IsEmail(login) ? await users.FindByEmailAsync(login) : await users.FindByNameAsync(login);
        if (user is null)
        {
            // Burn comparable CPU so response time does not reveal whether the account exists.
            users.PasswordHasher.HashPassword(new AppUser(), request.Password);
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidCredentials, GenericLoginError);
        }

        if (await users.IsLockedOutAsync(user))
        {
            // Same work as a password check, so a locked account answers in the same time as any other.
            users.PasswordHasher.HashPassword(user, request.Password);
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidCredentials, GenericLoginError);
        }

        var refusal = user.IsBlocked ? BlockedLoginError
            : await IsDeactivatedBarberAsync(user.Id, ct) ? DeactivatedLoginError : null;
        if (refusal is not null)
        {
            // The reason is told only to someone who proves they own the account (the right password): a stranger
            // guessing e-mail addresses learns nothing, and wrong guesses here do not count towards the lock-out.
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidCredentials,
                await users.CheckPasswordAsync(user, request.Password) ? refusal : GenericLoginError);
        }

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidCredentials, GenericLoginError);
        }

        await users.ResetAccessFailedCountAsync(user);
        return AuthResult<AuthResponse>.Ok((await IssueAsync(user, Guid.NewGuid(), ct)).Response);
    }

    // ----------------------------------------------------------------- refresh

    public async Task<AuthResult<AuthResponse>> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var hash = tokens.Hash(refreshToken);
        var stored = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null)
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidToken, GenericTokenError);

        if (stored.RevokedUtc is not null)
        {
            // A rotated token was presented again: assume theft and end every session of this user.
            await RevokeAllAsync(stored.UserId, ct);
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidToken, GenericTokenError);
        }

        if (stored.ExpiresUtc <= Now)
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidToken, GenericTokenError);

        var user = await users.FindByIdAsync(stored.UserId);
        if (user is null || user.IsBlocked || await IsDeactivatedBarberAsync(user.Id, ct))
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidToken, GenericTokenError);

        var (response, newHash) = await IssueAsync(user, stored.SessionId, ct);

        // Atomic single-use: only one concurrent refresh can flip RevokedUtc from NULL.
        var now = Now;
        var claimed = await db.RefreshTokens
            .Where(t => t.Id == stored.Id && t.RevokedUtc == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedUtc, now)
                .SetProperty(t => t.ReplacedByHash, newHash), ct);

        if (claimed == 0)
        {
            await RevokeAllAsync(stored.UserId, ct);
            return AuthResult<AuthResponse>.Fail(AuthFailure.InvalidToken, GenericTokenError);
        }

        return AuthResult<AuthResponse>.Ok(response);
    }

    /// <summary>
    /// Ends the whole sign-in on the server: the refresh token and, because the access token names its session, the
    /// access token too. Signing out only on the phone would leave a copied token working for up to 15 minutes.
    /// </summary>
    public async Task LogoutAsync(string refreshToken, CancellationToken ct)
    {
        var hash = tokens.Hash(refreshToken);
        var session = await db.RefreshTokens.AsNoTracking().Where(t => t.TokenHash == hash)
            .Select(t => new { t.SessionId, t.UserId }).FirstOrDefaultAsync(ct);
        if (session is null) return;

        var now = Now;
        await db.RefreshTokens
            .Where(t => t.SessionId == session.SessionId && t.RevokedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedUtc, now), ct);
        gate.Invalidate(session.UserId);
    }

    // ---------------------------------------------------------- password reset

    public async Task ForgotPasswordAsync(string email, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null || user.IsBlocked)
        {
            // Equal work for an address without an (active) account: seal a throwaway code and write an outbox row
            // that sends nothing, so the response time does not tell whether the account exists.
            vault.Seal(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)));
            outbox.Enqueue(new PasswordResetIgnored());
            await db.SaveChangesAsync(ct);
            return;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        outbox.Enqueue(new PasswordResetRequested(user.Id, user.Email!, user.FullName, vault.Seal(token)));
        await db.SaveChangesAsync(ct);
    }

    public async Task<AuthResult<bool>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || user.IsBlocked)
            return AuthResult<bool>.Fail(AuthFailure.ResetFailed, PasswordResetTexts.InvalidCode);

        // Identity binds the token to the security stamp, which this call rotates: the token is single-use.
        var result = await users.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
            return AuthResult<bool>.Fail(AuthFailure.ResetFailed, PasswordResetTexts.InvalidCode);

        await users.ResetAccessFailedCountAsync(user);
        // The code came to the owner's mailbox: that is proof enough to lift a lock-out that wrong guesses caused, otherwise
        // the new password would be refused (as "wrong password") until the 15 minutes pass.
        await users.SetLockoutEndDateAsync(user, null);
        await RevokeAllAsync(user.Id, ct);
        await ForgetDevicesAsync(user.Id, ct);
        await TellAboutPasswordAsync(user, "Reset", ct);
        return AuthResult<bool>.Ok(true);
    }

    public async Task<AuthResult<bool>> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
            return AuthResult<bool>.Fail(AuthFailure.InvalidToken, GenericTokenError);

        // Guessing the current password here must cost the same as guessing it at login: it counts towards the
        // lockout, and a locked account cannot be probed. (Without this a stolen access token could be used to guess it.)
        if (await users.IsLockedOutAsync(user))
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, "Pogrešna lozinka.");
        if (!await users.CheckPasswordAsync(user, request.CurrentPassword))
        {
            await users.AccessFailedAsync(user);
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, "Pogrešna lozinka.");
        }

        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, result.Errors.Select(e => e.Description).ToArray());

        await users.ResetAccessFailedCountAsync(user);
        await RevokeAllAsync(user.Id, ct);
        await ForgetDevicesAsync(user.Id, ct);
        await TellAboutPasswordAsync(user, "Self", ct);
        return AuthResult<bool>.Ok(true);
    }

    public async Task<AuthResult<bool>> ChangeEmailAsync(string userId, ChangeEmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
            return AuthResult<bool>.Fail(AuthFailure.InvalidToken, GenericTokenError);
        if (!await users.IsInRoleAsync(user, Roles.Client))
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, "Email adresu uposlenika mijenja administrator.");

        // Same cost for a wrong password as at sign-in (see ChangePasswordAsync).
        if (await users.IsLockedOutAsync(user))
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, "Pogrešna lozinka.");
        if (!await users.CheckPasswordAsync(user, request.CurrentPassword))
        {
            await users.AccessFailedAsync(user);
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, "Pogrešna lozinka.");
        }
        await users.ResetAccessFailedCountAsync(user);

        var email = EmailAddresses.Normalize(request.NewEmail);
        var old = user.Email!;
        if (string.Equals(email, old, StringComparison.OrdinalIgnoreCase))
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, "To je već vaša email adresa.");
        // Deliberately does not say whether somebody else has it.
        const string unusable = "Ta email adresa se ne može koristiti. Unesite drugu.";
        if (await users.FindByEmailAsync(email) is not null || await users.FindByNameAsync(email) is not null)
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, unusable);

        // Nothing changes yet: a short code goes to the NEW address, so only somebody who can read it can take it over.
        // The state (a hash, never the code) and the mail's outbox row are saved together; asking again replaces the code.
        var code = EmailChangeCodes.NewCode();
        outbox.Enqueue(new EmailChangeRequested(user.Id, user.FullName, email, vault.Seal(code)));
        await users.SetAuthenticationTokenAsync(user, EmailChangeProvider, EmailChangeName,
            EmailChangeCodes.Issue(user.Id, email, code, Now).ToJson());
        return AuthResult<bool>.Ok(true);
    }

    public async Task<AuthResult<bool>> ConfirmEmailChangeAsync(string userId, ConfirmEmailChangeRequest request, CancellationToken ct)
    {
        const string invalid = "Kod nije važeći ili je istekao. Zatražite novi.";
        var user = await users.FindByIdAsync(userId);
        if (user is null)
            return AuthResult<bool>.Fail(AuthFailure.InvalidToken, GenericTokenError);
        if (!await users.IsInRoleAsync(user, Roles.Client))
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, "Email adresu uposlenika mijenja administrator.");

        var email = EmailAddresses.Normalize(request.NewEmail);
        var old = user.Email!;
        var stored = await users.GetAuthenticationTokenAsync(user, EmailChangeProvider, EmailChangeName);
        if (EmailChangeCodes.State.Parse(stored) is not { } state)
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, invalid);

        var verdict = EmailChangeCodes.Check(state, user.Id, email, request.Code.Trim(), Now);
        if (verdict != EmailChangeCodes.Verdict.Accepted)
        {
            if (verdict == EmailChangeCodes.Verdict.Wrong)
            {
                // A wrong guess is counted; the last one spends the code, so it cannot be guessed at.
                var next = state with { Attempts = state.Attempts + 1 };
                if (EmailChangeCodes.Exhausted(next))
                    await users.RemoveAuthenticationTokenAsync(user, EmailChangeProvider, EmailChangeName);
                else
                    await users.SetAuthenticationTokenAsync(user, EmailChangeProvider, EmailChangeName, next.ToJson());
            }
            else if (verdict is EmailChangeCodes.Verdict.Expired or EmailChangeCodes.Verdict.TooManyTries)
                await users.RemoveAuthenticationTokenAsync(user, EmailChangeProvider, EmailChangeName);
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, invalid);
        }

        // The code is spent first, atomically: of two requests with the same code only one gets to change the address.
        var spent = await db.UserTokens
            .Where(t => t.UserId == user.Id && t.LoginProvider == EmailChangeProvider && t.Name == EmailChangeName && t.Value == stored)
            .ExecuteDeleteAsync(ct);
        if (spent != 1)
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, invalid);

        // Taken in the meantime (or by somebody else all along): the same answer, the person asks again with another address.
        if (await users.FindByEmailAsync(email) is not null || await users.FindByNameAsync(email) is not null)
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, invalid);

        var wasLoginName = string.Equals(user.UserName, old, StringComparison.OrdinalIgnoreCase);
        var identityToken = await users.GenerateChangeEmailTokenAsync(user, email);
        var changed = await users.ChangeEmailAsync(user, email, identityToken);
        if (!changed.Succeeded)
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, invalid);

        // The user name follows the address only when it was the address; a separate user name stays.
        if (wasLoginName && !(await users.SetUserNameAsync(user, email)).Succeeded)
            return AuthResult<bool>.Fail(AuthFailure.ValidationFailed, invalid);
        await users.UpdateSecurityStampAsync(user); // reset codes sent to the old address stop working
        outbox.Enqueue(new EmailChanged(user.Id, user.FullName, old, email));
        await db.SaveChangesAsync(ct);
        return AuthResult<bool>.Ok(true);
    }

    private async Task TellAboutPasswordAsync(AppUser user, string by, CancellationToken ct)
    {
        outbox.Enqueue(new PasswordChanged(user.Id, user.FullName, by));
        await db.SaveChangesAsync(ct);
    }

    // ----------------------------------------------------------------- profile

    public async Task<UserDto?> GetProfileAsync(string userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        return user is null ? null : await ToDtoAsync(user);
    }

    public async Task<Result<UserDto>> UpdateProfileAsync(string userId, UpdateProfileRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null) return Result<UserDto>.NotFound();
        if (!await db.Cities.AnyAsync(c => c.Id == request.CityId, ct)) return Result<UserDto>.Invalid(PhoneRules.UnknownCity);

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.PhoneNumber = request.Phone!.Trim();
        user.Address = request.Address!.Trim();
        user.CityId = request.CityId!.Value;
        await users.UpdateAsync(user);
        return Result<UserDto>.Ok(await ToDtoAsync(user));
    }

    // ----------------------------------------------------------------- helpers

    private async Task<(AuthResponse Response, string RefreshHash)> IssueAsync(AppUser user, Guid sessionId, CancellationToken ct)
    {
        var dto = await ToDtoAsync(user);
        var (access, expires) = tokens.CreateAccessToken(user.Id, user.Email!, dto.Roles, sessionId);

        var raw = tokens.CreateRefreshToken();
        var refreshHash = tokens.Hash(raw);
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            SessionId = sessionId,
            ExpiresUtc = Now.AddDays(jwt.Value.RefreshTokenDays),
        });
        await db.SaveChangesAsync(ct);

        return (new AuthResponse(access, raw, expires, dto), refreshHash);
    }

    /// <summary>A barber the admin deactivated may no longer sign in (their profile row says so); other accounts have no such row.</summary>
    private Task<bool> IsDeactivatedBarberAsync(string userId, CancellationToken ct) =>
        db.EmployeeProfiles.AsNoTracking().AnyAsync(p => p.UserId == userId && !p.IsActive, ct);

    private async Task RevokeAllAsync(string userId, CancellationToken ct)
    {
        var now = Now;
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedUtc, now), ct);
        gate.Invalidate(userId);
    }

    /// <summary>
    /// A new password ends every session, so no phone may keep receiving this account's pushes either: whoever signs
    /// in next on a phone registers it again.
    /// </summary>
    private Task ForgetDevicesAsync(string userId, CancellationToken ct) =>
        db.DeviceTokens.Where(d => d.UserId == userId).ExecuteDeleteAsync(ct);

    private async Task<UserDto> ToDtoAsync(AppUser user)
    {
        // Barbers carry their photo and gender so the sign-in screen can show them as a card; a client's and the
        // admin's (picture with its zoom, gender, bio) are kept on the account.
        var profile = await db.EmployeeProfiles.AsNoTracking().Where(p => p.UserId == user.Id)
            .Select(p => new { p.PhotoKey, p.PhotoZoom, p.Gender, p.Bio }).FirstOrDefaultAsync();
        var city = await db.Cities.AsNoTracking().Where(c => c.Id == user.CityId).Select(c => c.Name).FirstOrDefaultAsync();
        return new UserDto(
            user.Id, user.Email!, user.FirstName, user.LastName, user.PhoneNumber,
            (await users.GetRolesAsync(user)).ToList(),
            profile is null ? images.AvatarUrl(user.PhotoKey, user.PhotoZoom) : images.AvatarUrl(profile.PhotoKey, profile.PhotoZoom),
            (profile?.Gender ?? user.Gender)?.ToString(),
            profile is null ? user.Bio : profile.Bio, profile?.PhotoZoom ?? user.PhotoZoom,
            user.Address, user.CityId, city);
    }
}
