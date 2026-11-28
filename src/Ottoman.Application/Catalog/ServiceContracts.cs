using FluentValidation;
using Ottoman.Application.Common;

namespace Ottoman.Application.Catalog;

public record ServiceDto(
    int Id,
    string Name,
    string? Description,
    decimal Price,
    int DurationMinutes,
    string? ImageUrl,
    bool IsActive,
    IReadOnlyList<int>? IncludedServiceIds = null);

public record ServiceUpsertRequest(
    string Name,
    string? Description,
    decimal Price,
    int DurationMinutes,
    bool IsActive = true,
    IReadOnlyList<int>? IncludedServiceIds = null);

public class ServiceUpsertRequestValidator : AbstractValidator<ServiceUpsertRequest>
{
    public ServiceUpsertRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.ServiceName).Must(Ottoman.Application.Common.TextSafety.HasVisibleText).WithMessage("Naziv mora imati vidljive znakove.").WithName("Naziv");
        RuleFor(x => x.Description).MaximumLength(Ottoman.Domain.FieldLimits.ServiceDescription).WithName("Opis");
        RuleFor(x => x.Price).GreaterThan(0).LessThanOrEqualTo(Ottoman.Domain.FieldLimits.ServicePriceMax).PrecisionScale(18, 2, false).WithName("Cijena");
        RuleFor(x => x.DurationMinutes).InclusiveBetween(Ottoman.Domain.FieldLimits.ServiceMinutesMin, Ottoman.Domain.FieldLimits.ServiceMinutesMax)
            .Must(d => d % 5 == 0).WithMessage("Trajanje mora biti višekratnik od 5 minuta.")
            .WithName("Trajanje");
    }
}

public interface IServiceCatalog
{
    /// <param name="employeeId">When set, only services this employee performs.</param>
    Task<IReadOnlyList<ServiceDto>> ListAsync(string? employeeId, bool includeInactive, CancellationToken ct);

    /// <summary>The same list, one page at a time (at most PageQuery.MaxPageSize rows), with an optional name search.</summary>
    Task<PagedResult<ServiceDto>> PageAsync(string? employeeId, bool includeInactive, string? search, PageQuery page, CancellationToken ct);

    Task<Result<ServiceDto>> GetAsync(int id, CancellationToken ct);
    Task<Result<ServiceDto>> CreateAsync(ServiceUpsertRequest request, CancellationToken ct);
    Task<Result<ServiceDto>> UpdateAsync(int id, ServiceUpsertRequest request, CancellationToken ct);

    /// <summary>Soft delete: past reservations keep their snapshot, so the row is never removed.</summary>
    Task<Result<bool>> DeactivateAsync(int id, CancellationToken ct);
}
