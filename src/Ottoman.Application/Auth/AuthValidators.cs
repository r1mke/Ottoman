using System.Text.RegularExpressions;
using FluentValidation;

using Ottoman.Application.Common;

namespace Ottoman.Application.Auth;

public static partial class PhoneRules
{
    // National number after 0 / +387 / 00387: mobile 060-067 (+ 6 or 7 digits), landline 03x, 049, 05x (+ 6 digits).
    [GeneratedRegex(@"^(?:\+387|00387|0)(?:6[0-7]\d{6,7}|(?:3\d|49|5\d)\d{6})$")]
    private static partial Regex Bosnian();

    public const string UnknownCity = "Odabrani grad više nije na listi. Odaberite drugi.";

    public static IRuleBuilderOptions<T, string?> RequiredPhone<T>(this IRuleBuilder<T, string?> rule) => rule
        .NotEmpty().WithMessage("Unesite broj telefona.")
        .BosnianPhone();

    public static IRuleBuilderOptions<T, string?> StreetAddress<T>(this IRuleBuilder<T, string?> rule) => rule
        .Must(a => Ottoman.Domain.Orders.DeliveryRules.AddressProblem(a) is null)
        .WithMessage((_, a) => Ottoman.Domain.Orders.DeliveryRules.AddressProblem(a)!);

    public static IRuleBuilderOptions<T, int?> ChosenCity<T>(this IRuleBuilder<T, int?> rule) => rule
        .Must(id => id is > 0).WithMessage("Odaberite grad.");

    /// <summary>Optional phone in the Bosnian format; spaces, dashes, slashes and brackets are allowed as separators.</summary>
    public static IRuleBuilderOptions<T, string?> BosnianPhone<T>(this IRuleBuilder<T, string?> rule) => rule
        .MaximumLength(Ottoman.Domain.FieldLimits.Phone)
        .Must(p => string.IsNullOrWhiteSpace(p) || Bosnian().IsMatch(Regex.Replace(p.Trim(), @"[ /().\-]", "")))
        .WithMessage("Unesite ispravan broj telefona, npr. 061 123 456 ili +387 61 123 456.");
}

/// <summary>
/// The email shape the apps check too (Validators.email in ottoman_core): letters, digits and . _ % + - before the @,
/// a domain with a dot and a top-level part of two or more letters. Surrounding spaces are ignored (the address is
/// stored trimmed), and the address may have at most FieldLimits.Email characters.
/// </summary>
public static partial class EmailRules
{
    public const string Message = "Unesite email u formatu ime@domena.ba";

    [GeneratedRegex(@"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}$")]
    private static partial Regex Shape();

    public static bool IsValid(string? email)
    {
        var s = email?.Trim() ?? "";
        return s.Length <= Ottoman.Domain.FieldLimits.Email && Shape().IsMatch(s);
    }

    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Email je obavezan.")
        .Must(IsValid).WithMessage(Message);
}

public static class PasswordRules
{
    /// <summary>Mirrors the Identity password options so the client gets a 400 with field errors, not a generic failure.</summary>
    public static IRuleBuilderOptions<T, string> Strong<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Lozinka je obavezna.")
        .MinimumLength(Ottoman.Domain.FieldLimits.PasswordMin).WithMessage($"Lozinka mora imati najmanje {Ottoman.Domain.FieldLimits.PasswordMin} znakova.")
        .MaximumLength(Ottoman.Domain.FieldLimits.PasswordMax).WithMessage("Lozinka je predugačka.")
        .Matches("[a-z]").WithMessage("Lozinka mora sadržavati malo slovo.")
        .Matches("[A-Z]").WithMessage("Lozinka mora sadržavati veliko slovo.")
        .Matches("[0-9]").WithMessage("Lozinka mora sadržavati broj.")
        .Matches("[^a-zA-Z0-9]").WithMessage("Lozinka mora sadržavati poseban znak.");
}

public class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.FirstName).PersonName().WithName("Ime");
        RuleFor(x => x.LastName).PersonName().WithName("Prezime");
        RuleFor(x => x.Email).ValidEmail().WithName("Email");
        RuleFor(x => x.Phone).RequiredPhone().WithName("Telefon");
        RuleFor(x => x.Address).StreetAddress().WithName("Adresa");
        RuleFor(x => x.CityId).ChosenCity().WithName("Grad");
        RuleFor(x => x.Password).Strong();
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(256);
}

public class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(256);
}

public class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator() => RuleFor(x => x.Email).ValidEmail();
}

public class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2048);
        RuleFor(x => x.NewPassword).Strong();
    }
}

public class ChangeEmailRequestValidator : AbstractValidator<ChangeEmailRequest>
{
    public ChangeEmailRequestValidator()
    {
        RuleFor(x => x.NewEmail).ValidEmail().WithName("Email");
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(128).WithName("Lozinka");
    }
}

public class ConfirmEmailChangeRequestValidator : AbstractValidator<ConfirmEmailChangeRequest>
{
    public ConfirmEmailChangeRequestValidator()
    {
        RuleFor(x => x.NewEmail).ValidEmail().WithName("Email");
        RuleFor(x => x.Code).Must(c => EmailChangeCodes.LooksLikeCode(c?.Trim())).WithMessage("Kod ima 6 cifara.").WithName("Kod");
    }
}

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NewPassword).Strong();
    }
}

public class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.FirstName).PersonName().WithName("Ime");
        RuleFor(x => x.LastName).PersonName().WithName("Prezime");
        RuleFor(x => x.Phone).RequiredPhone().WithName("Telefon");
        RuleFor(x => x.Address).StreetAddress().WithName("Adresa");
        RuleFor(x => x.CityId).ChosenCity().WithName("Grad");
    }
}

public class UpdatePhotoZoomRequestValidator : AbstractValidator<UpdatePhotoZoomRequest>
{
    public UpdatePhotoZoomRequestValidator()
    {
        RuleFor(x => x.PhotoZoom).NotNull().WithMessage(Ottoman.Application.Images.ImageRules.ZoomMessage)
            .Must(Ottoman.Application.Images.ImageRules.ValidZoom).WithMessage(Ottoman.Application.Images.ImageRules.ZoomMessage);
    }
}
