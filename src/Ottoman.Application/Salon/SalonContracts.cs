using FluentValidation;
using Ottoman.Application.Auth;

namespace Ottoman.Application.Salon;

/// <summary>Opening time of one weekday (0 = Sunday ... 6 = Saturday) as minutes after midnight; both null = closed.</summary>
public record OpeningHoursDto(int Day, int? OpenMinutes, int? CloseMinutes);

/// <summary>What the home screen shows about the salon. Readable by every signed-in person.</summary>
public record SalonProfileDto(
    string Name,
    string? Description,
    string? Address,
    string? Phone,
    string? MapsUrl,
    string? LogoUrl,
    double? Latitude,
    double? Longitude,
    IReadOnlyList<OpeningHoursDto> Hours,
    string? InstagramUrl = null,
    string? FacebookUrl = null,
    bool AutoConfirmReservations = true);

/// <param name="AutoConfirmReservations">Null keeps the current setting (older apps do not send it).</param>
public record UpdateSalonProfileRequest(
    string Name,
    string? Description,
    string? Address,
    string? Phone,
    string? MapsUrl,
    double? Latitude,
    double? Longitude,
    IReadOnlyList<OpeningHoursDto> Hours,
    string? InstagramUrl = null,
    string? FacebookUrl = null,
    bool? AutoConfirmReservations = null);

public class UpdateSalonProfileRequestValidator : AbstractValidator<UpdateSalonProfileRequest>
{
    public UpdateSalonProfileRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.SalonName).WithName("Naziv");
        RuleFor(x => x.Description).MaximumLength(Ottoman.Domain.FieldLimits.SalonDescription).WithName("Opis");
        RuleFor(x => x.Address).MaximumLength(Ottoman.Domain.FieldLimits.SalonAddress).WithName("Adresa");
        RuleFor(x => x.Phone).BosnianPhone().WithName("Telefon");
        RuleFor(x => x.MapsUrl).MaximumLength(Ottoman.Domain.FieldLimits.MapsUrl)
            .Must(u => string.IsNullOrWhiteSpace(u) || IsLinkTo(u, MapHosts))
            .WithMessage("Unesite https link na Google Maps (ili OpenStreetMap / Apple Maps).")
            .WithName("Google lokacija");
        RuleFor(x => x.InstagramUrl).MaximumLength(Ottoman.Domain.FieldLimits.SocialUrl)
            .Must(u => string.IsNullOrWhiteSpace(u) || IsLinkTo(u, InstagramHosts))
            .WithMessage("Unesite https link na Instagram profil.").WithName("Instagram");
        RuleFor(x => x.FacebookUrl).MaximumLength(Ottoman.Domain.FieldLimits.SocialUrl)
            .Must(u => string.IsNullOrWhiteSpace(u) || IsLinkTo(u, FacebookHosts))
            .WithMessage("Unesite https link na Facebook stranicu.").WithName("Facebook");
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90).When(x => x.Latitude.HasValue).WithName("Geografska širina");
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180).When(x => x.Longitude.HasValue).WithName("Geografska dužina");
        RuleFor(x => x).Must(x => x.Latitude.HasValue == x.Longitude.HasValue)
            .WithMessage("Unesite i geografsku širinu i dužinu, ili nijednu.");
        RuleFor(x => x.Hours).NotNull()
            .Must(h => h is { Count: 7 } && h.Select(d => d.Day).Distinct().Count() == 7 && h.All(d => d.Day is >= 0 and <= 6))
            .WithMessage("Radno vrijeme mora imati svih 7 dana.");
        RuleForEach(x => x.Hours).Must(d =>
                (d.OpenMinutes is null && d.CloseMinutes is null) ||
                (d.OpenMinutes is >= 0 && d.CloseMinutes is <= 1440 && d.OpenMinutes < d.CloseMinutes))
            .WithMessage("Vrijeme otvaranja mora biti prije vremena zatvaranja.");
    }

    private static readonly string[] MapHosts =
        ["google.com", "google.ba", "goo.gl", "g.co", "openstreetmap.org", "osm.org", "maps.apple.com", "apple.com"];
    private static readonly string[] InstagramHosts = ["instagram.com", "instagr.am"];
    private static readonly string[] FacebookHosts = ["facebook.com", "fb.com", "fb.me", "fb.watch"];

    /// <summary>An https link on one of the given sites (or their sub-domains): a link people can be sent to, not any address.</summary>
    private static bool IsLinkTo(string u, string[] hosts) =>
        Uri.TryCreate(u.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && hosts.Any(h => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase)
                          || uri.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase)
                          // google.<country> (maps.google.ba, www.google.de, ...)
                          || (h == "google.com" && System.Text.RegularExpressions.Regex.IsMatch(uri.Host, @"(^|\.)google\.(com?\.)?[a-z]{2,3}$")));
}

public interface ISalonProfileService
{
    Task<SalonProfileDto> GetAsync(CancellationToken ct);
    /// <summary>Refused (Invalid) when a barber's working hours would reach outside the new opening hours.</summary>
    Task<Ottoman.Application.Common.Result<SalonProfileDto>> UpdateAsync(UpdateSalonProfileRequest request, CancellationToken ct);
}
