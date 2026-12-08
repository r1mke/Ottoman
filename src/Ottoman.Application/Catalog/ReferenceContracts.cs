using FluentValidation;
using Ottoman.Application.Common;

namespace Ottoman.Application.Catalog;

/// <param name="InUse">How many records point at the entry (shown to the admin only).</param>
public record ReferenceDto(int Id, string Name, int InUse);

public record ReferenceRequest(string Name);

public class ReferenceRequestValidator : AbstractValidator<ReferenceRequest>
{
    public ReferenceRequestValidator() =>
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.ShortName)
            .Must(TextSafety.HasVisibleText).WithMessage("Naziv mora imati vidljive znakove.").WithName("Naziv");
}

/// <summary>A reference table of unique names: list, add, rename, delete when nothing uses the entry.</summary>
public interface IReferenceList
{
    Task<PagedResult<ReferenceDto>> ListAsync(PageQuery page, CancellationToken ct);
    Task<Result<ReferenceDto>> AddAsync(string name, CancellationToken ct);
    Task<Result<ReferenceDto>> UpdateAsync(int id, string name, CancellationToken ct);
    Task<Result<bool>> DeleteAsync(int id, CancellationToken ct);
}

public interface IServiceCategories : IReferenceList;

public interface ICities : IReferenceList;
