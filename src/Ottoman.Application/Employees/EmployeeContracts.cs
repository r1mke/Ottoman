using FluentValidation;
using Ottoman.Application.Auth;
using Ottoman.Application.Common;
using Ottoman.Domain.Scheduling;

namespace Ottoman.Application.Employees;

/// <summary>Email, phone and the sign-in lock (LockedUntilUtc, after too many wrong passwords) are only populated for admins.</summary>
public record EmployeeDto(
    string Id,
    string FirstName,
    string LastName,
    string FullName,
    string Title,
    string? Bio,
    string? PhotoUrl,
    bool IsActive,
    IReadOnlyList<int> ServiceIds,
    string? Email,
    string? Phone,
    string? Gender = null,
    double PhotoZoom = 1.0,
    int TitleId = 0,
    DateTime? LockedUntilUtc = null,
    string? Address = null,
    int? CityId = null,
    string? CityName = null);

public record CreateEmployeeRequest(
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    string Password,
    string? Title,
    string? Bio,
    IReadOnlyList<int>? ServiceIds,
    string? Gender = null,
    int? TitleId = null,
    string? Address = null,
    int? CityId = null);

public record UpdateEmployeeRequest(
    string FirstName,
    string LastName,
    string? Phone,
    string? Title,
    string? Bio,
    bool IsActive,
    string? Gender = null,
    double? PhotoZoom = null,
    int? TitleId = null,
    string? Email = null,
    string? Address = null,
    int? CityId = null);

/// <summary>What a barber may change about themselves. Title, services, working hours and status stay with the admin.</summary>
public record UpdateOwnEmployeeProfileRequest(string? Gender, string? Bio, double? PhotoZoom);

/// <summary>"Male" or "Female"; null means leave as it is (update) or not said (create).</summary>
public static class GenderNames
{
    public static bool IsValid(string? value) => value is null or "Male" or "Female";

    public static Ottoman.Domain.Gender? Parse(string? value) =>
        Enum.TryParse<Ottoman.Domain.Gender>(value, ignoreCase: false, out var g) ? g : null;
}

public record SetEmployeeServicesRequest(IReadOnlyList<int> ServiceIds);

public class SetEmployeeServicesRequestValidator : AbstractValidator<SetEmployeeServicesRequest>
{
    public const int MaxServices = 100;

    public SetEmployeeServicesRequestValidator()
    {
        RuleFor(x => x.ServiceIds).NotNull().WithName("Usluge");
        RuleFor(x => x.ServiceIds)
            .Must(ids => ids.Count <= MaxServices).WithMessage($"Najviše {MaxServices} usluga.")
            .Must(ids => ids.All(id => id > 0)).WithMessage("Neispravna oznaka usluge.")
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("Ista usluga je navedena više puta.")
            .When(x => x.ServiceIds is not null)
            .WithName("Usluge");
    }
}

/// <summary>Times are local salon wall-clock "HH:mm".</summary>
public record WorkingHoursDto(DayOfWeek DayOfWeek, string Start, string End, string? BreakStart, string? BreakEnd);

public record SetWorkingHoursRequest(IReadOnlyList<WorkingHoursDto> Days);

public record TimeOffDto(int Id, DateTime StartUtc, DateTime EndUtc, string? Reason);

/// <param name="Force">
/// Add the time off even though it overlaps active bookings. Without it such a request is refused with the list of
/// those bookings, so the admin decides knowingly; with it the bookings stay as they are and their clients are told.
/// </param>
public record CreateTimeOffRequest(DateTime StartUtc, DateTime EndUtc, string? Reason, bool Force = false);

/// <summary>An active booking (pending or confirmed) that falls into a requested time off.</summary>
public record TimeOffClashDto(int ReservationId, string ClientName, DateTime StartUtc, DateTime EndUtc, string LocalStart);

/// <summary>The created time off, or why not; <see cref="Clashes"/> lists the bookings it overlaps (refused or forced).</summary>
public record TimeOffOutcome(Result<TimeOffDto> Result, IReadOnlyList<TimeOffClashDto> Clashes);

/// <summary>
/// A change of a barber's working hours or status, or why not. When future bookings would no longer fit, the change is
/// refused and <see cref="Clashes"/> lists them, so the admin moves or cancels them first (each client is told then).
/// </summary>
public record ScheduleChangeOutcome<T>(Result<T> Result, IReadOnlyList<TimeOffClashDto> Clashes)
{
    public static ScheduleChangeOutcome<T> Of(Result<T> result) => new(result, []);
}

public static class ScheduleClashes
{
    /// <summary>The refusal shown to the admin when new hours or deactivation would strand bookings.</summary>
    public static string Message(IReadOnlyList<TimeOffClashDto> clashes, bool deactivating)
    {
        const int shown = 5;
        var list = string.Join("; ", clashes.Take(shown).Select(c => $"{c.ClientName}, {c.LocalStart}"));
        var more = clashes.Count > shown ? $" i još {clashes.Count - shown}" : "";
        var what = deactivating
            ? "Uposlenik ima buduće rezervacije"
            : "Novo radno vrijeme ne pokriva buduće rezervacije";
        return $"{what} ({clashes.Count}): {list}{more}. Pomjerite ili otkažite te termine (klijenti dobijaju obavijest), " +
               "pa sačuvajte promjenu ponovo.";
    }
}

public static class TimeOffClashes
{
    /// <summary>The refusal shown to the admin: how many bookings, who and when, and what to do.</summary>
    public static string Message(IReadOnlyList<TimeOffClashDto> clashes)
    {
        const int shown = 5;
        var list = string.Join("; ", clashes.Take(shown).Select(c => $"{c.ClientName}, {c.LocalStart}"));
        var more = clashes.Count > shown ? $" i još {clashes.Count - shown}" : "";
        return $"Odsustvo se preklapa s aktivnim rezervacijama ({clashes.Count}): {list}{more}. " +
               "Pomjerite ili otkažite te termine, ili potvrdite da se odsustvo ipak doda (te rezervacije se otkazuju, a klijenti dobijaju obavijest da rezerviraju novi termin).";
    }
}

public static class HhMm
{
    public static bool TryParse(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out time);

    public static string Format(TimeOnly t) => t.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// A barber's title is picked from the shared list: by <c>titleId</c> (the apps) or by its exact name (older clients).
/// A title that is not on the list is refused, never added on the fly; the list is managed on its own.
/// </summary>
public static class EmployeeTitleChoice
{
    public const string Missing = "Odaberite titulu.";
    public const string Unknown = "Titula ne postoji.";

    public static bool Given(int? titleId, string? title) => titleId is > 0 || !string.IsNullOrWhiteSpace(title);
}

public class CreateEmployeeRequestValidator : AbstractValidator<CreateEmployeeRequest>
{
    public CreateEmployeeRequestValidator()
    {
        RuleFor(x => x.FirstName).PersonName().WithName("Ime");
        RuleFor(x => x.LastName).PersonName().WithName("Prezime");
        RuleFor(x => x.Email).ValidEmail().WithName("Email");
        RuleFor(x => x.Phone).RequiredPhone().WithName("Telefon");
        RuleFor(x => x.Address).StreetAddress().WithName("Adresa");
        RuleFor(x => x.CityId).ChosenCity().WithName("Grad");
        RuleFor(x => x.Password).Strong();
        RuleFor(x => x).Must(x => EmployeeTitleChoice.Given(x.TitleId, x.Title)).WithName("Titula").WithMessage(EmployeeTitleChoice.Missing);
        RuleFor(x => x.Title).MaximumLength(Ottoman.Domain.FieldLimits.ShortName).WithName("Titula");
        RuleFor(x => x.Gender).Must(GenderNames.IsValid).WithMessage("Spol mora biti Male ili Female.");
        RuleFor(x => x.Bio).MaximumLength(Ottoman.Domain.FieldLimits.Bio).WithName("Opis");
        // The same rules as when the services are changed later (SetEmployeeServicesRequestValidator).
        RuleFor(x => x.ServiceIds)
            .Must(ids => ids!.Count <= SetEmployeeServicesRequestValidator.MaxServices).WithMessage($"Najviše {SetEmployeeServicesRequestValidator.MaxServices} usluga.")
            .Must(ids => ids!.All(id => id > 0)).WithMessage("Neispravna oznaka usluge.")
            .Must(ids => ids!.Distinct().Count() == ids!.Count).WithMessage("Ista usluga je navedena više puta.")
            .When(x => x.ServiceIds is not null)
            .WithName("Usluge");
    }
}

public class UpdateEmployeeRequestValidator : AbstractValidator<UpdateEmployeeRequest>
{
    public UpdateEmployeeRequestValidator()
    {
        RuleFor(x => x.FirstName).PersonName().WithName("Ime");
        RuleFor(x => x.LastName).PersonName().WithName("Prezime");
        // Absent means the address stays as it is.
        RuleFor(x => x.Email!).ValidEmail().When(x => x.Email is not null).WithName("Email");
        // Absent means unchanged; a barber can no longer be left without any of the three.
        RuleFor(x => x.Phone).RequiredPhone().When(x => x.Phone is not null).WithName("Telefon");
        RuleFor(x => x.Address).StreetAddress().When(x => x.Address is not null).WithName("Adresa");
        RuleFor(x => x.CityId).ChosenCity().When(x => x.CityId is not null).WithName("Grad");
        RuleFor(x => x).Must(x => EmployeeTitleChoice.Given(x.TitleId, x.Title)).WithName("Titula").WithMessage(EmployeeTitleChoice.Missing);
        RuleFor(x => x.Title).MaximumLength(Ottoman.Domain.FieldLimits.ShortName).WithName("Titula");
        RuleFor(x => x.Gender).Must(GenderNames.IsValid).WithMessage("Spol mora biti Male ili Female.");
        RuleFor(x => x.PhotoZoom).Must(Ottoman.Application.Images.ImageRules.ValidZoom)
            .WithMessage("Zoom mora biti između 1 i 2.");
        RuleFor(x => x.Bio).MaximumLength(Ottoman.Domain.FieldLimits.Bio).WithName("Opis");
    }
}

public class UpdateOwnEmployeeProfileRequestValidator : AbstractValidator<UpdateOwnEmployeeProfileRequest>
{
    public UpdateOwnEmployeeProfileRequestValidator()
    {
        RuleFor(x => x.Gender).Must(GenderNames.IsValid).WithMessage("Spol mora biti Male ili Female.");
        RuleFor(x => x.PhotoZoom).Must(Ottoman.Application.Images.ImageRules.ValidZoom)
            .WithMessage("Zoom mora biti između 1 i 2.");
        RuleFor(x => x.Bio).MaximumLength(Ottoman.Domain.FieldLimits.Bio).WithName("Opis");
    }
}

public class SetWorkingHoursRequestValidator : AbstractValidator<SetWorkingHoursRequest>
{
    public SetWorkingHoursRequestValidator()
    {
        RuleFor(x => x.Days).NotNull().WithName("Dani");
        RuleFor(x => x.Days).Must(d => d is null || d.Select(x => x.DayOfWeek).Distinct().Count() == d.Count)
            .WithMessage("Svaki dan se smije pojaviti najviše jednom.");
        RuleForEach(x => x.Days).ChildRules(day =>
        {
            // JSON accepts any number for an enum; only Sunday (0) to Saturday (6) are days.
            day.RuleFor(d => d.DayOfWeek).IsInEnum().WithMessage("Dan u sedmici nije ispravan.");
            day.RuleFor(d => d).Custom((d, ctx) =>
            {
                if (!HhMm.TryParse(d.Start, out var start) || !HhMm.TryParse(d.End, out var end))
                {
                    ctx.AddFailure("Vrijeme mora biti u formatu HH:mm.");
                    return;
                }
                TimeOnly? bs = null, be = null;
                if (d.BreakStart is not null && !(HhMm.TryParse(d.BreakStart, out var b1) && (bs = b1) is not null))
                    ctx.AddFailure("Početak pauze mora biti u formatu HH:mm.");
                if (d.BreakEnd is not null && !(HhMm.TryParse(d.BreakEnd, out var b2) && (be = b2) is not null))
                    ctx.AddFailure("Kraj pauze mora biti u formatu HH:mm.");

                foreach (var error in new WorkingDay(start, end, bs, be).Validate(5))
                    ctx.AddFailure(error);
            });
        });
    }
}

public class CreateTimeOffRequestValidator : AbstractValidator<CreateTimeOffRequest>
{
    public CreateTimeOffRequestValidator()
    {
        RuleFor(x => x.EndUtc).GreaterThan(x => x.StartUtc).WithMessage("Kraj odsustva mora biti poslije početka.");
        RuleFor(x => x.Reason).MaximumLength(Ottoman.Domain.FieldLimits.TimeOffReason);
    }
}

public interface IEmployeeService
{
    Task<IReadOnlyList<EmployeeDto>> ListAsync(bool includeInactive, bool includePrivate, CancellationToken ct);

    /// <summary>The same list, one page at a time, with an optional search by name or title.</summary>
    Task<PagedResult<EmployeeDto>> PageAsync(bool includeInactive, bool includePrivate, string? search, PageQuery page, CancellationToken ct);
    Task<Result<EmployeeDto>> GetAsync(string id, bool includePrivate, CancellationToken ct);
    Task<Result<EmployeeDto>> CreateAsync(CreateEmployeeRequest request, CancellationToken ct);
    /// <summary>A barber changing their own gender, bio and photo zoom. NotFound for anybody without a barber profile.</summary>
    Task<Result<bool>> UpdateOwnProfileAsync(string userId, UpdateOwnEmployeeProfileRequest request, CancellationToken ct);

    /// <summary>Refused (with the list) while deactivating would leave future bookings with an inactive barber.</summary>
    Task<ScheduleChangeOutcome<EmployeeDto>> UpdateAsync(string id, UpdateEmployeeRequest request, CancellationToken ct);
    /// <summary>
    /// Soft delete: the barber disappears from the apps and cannot sign in, the history stays. Refused (with the list)
    /// while they still have future bookings.
    /// </summary>
    Task<ScheduleChangeOutcome<bool>> DeleteAsync(string id, CancellationToken ct);
    Task<Result<EmployeeDto>> SetServicesAsync(string id, IReadOnlyList<int> serviceIds, CancellationToken ct);

    Task<Result<IReadOnlyList<WorkingHoursDto>>> GetWorkingHoursAsync(string id, CancellationToken ct);
    /// <summary>Refused (with the list) while future bookings would fall outside the new hours.</summary>
    Task<ScheduleChangeOutcome<IReadOnlyList<WorkingHoursDto>>> SetWorkingHoursAsync(string id, SetWorkingHoursRequest request, CancellationToken ct);

    Task<Result<PagedResult<TimeOffDto>>> PageTimeOffAsync(string id, PageQuery page, CancellationToken ct);
    Task<TimeOffOutcome> AddTimeOffAsync(string id, CreateTimeOffRequest request, CancellationToken ct);
    Task<Result<bool>> RemoveTimeOffAsync(string id, int timeOffId, CancellationToken ct);
}
