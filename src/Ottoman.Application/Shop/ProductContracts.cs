using FluentValidation;
using Ottoman.Application.Common;
using Ottoman.Domain.Entities;

namespace Ottoman.Application.Shop;

public record BrandDto(int Id, string Name, string? LogoUrl = null);

public record CategoryDto(int Id, string Name, string? Description);

public record NameRequest(string Name, string? Description = null);

public class NameRequestValidator : AbstractValidator<NameRequest>
{
    public NameRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.ShortName).Must(Ottoman.Application.Common.TextSafety.HasVisibleText).WithMessage("Naziv mora imati vidljive znakove.").WithName("Naziv");
        RuleFor(x => x.Description).MaximumLength(Ottoman.Domain.FieldLimits.ShortDescription).WithName("Opis");
    }
}

public record ProductDto(
    int Id,
    string Name,
    string? Description,
    int? BrandId,
    string? BrandName,
    int? CategoryId,
    string? CategoryName,
    decimal Price,
    int Stock,
    int? LowStockThreshold,
    bool IsLowStock,
    bool IsActive,
    string? ImageUrl,
    IReadOnlyList<ProductImageDto> Images,
    decimal? SalePrice = null);

public record ProductImageDto(int Id, string Url);

/// <summary>Stock is set here only when the product is created; afterwards use the atomic adjust endpoint.</summary>
public record ProductUpsertRequest(
    string Name,
    string? Description,
    int? BrandId,
    int? CategoryId,
    decimal Price,
    int Stock,
    int? LowStockThreshold,
    bool IsActive = true,
    decimal? SalePrice = null);

public class ProductUpsertRequestValidator : AbstractValidator<ProductUpsertRequest>
{
    public ProductUpsertRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.ProductName).Must(Ottoman.Application.Common.TextSafety.HasVisibleText).WithMessage("Naziv mora imati vidljive znakove.").WithName("Naziv");
        RuleFor(x => x.Description).MaximumLength(Ottoman.Domain.FieldLimits.ProductDescription).WithName("Opis");
        RuleFor(x => x.Price).GreaterThan(0).LessThanOrEqualTo(Ottoman.Domain.FieldLimits.ProductPriceMax).PrecisionScale(18, 2, false).WithName("Cijena");
        RuleFor(x => x.SalePrice).GreaterThan(0).PrecisionScale(18, 2, false)
            .Must((x, sale) => sale < x.Price).WithMessage("Akcijska cijena mora biti manja od redovne cijene.")
            .When(x => x.SalePrice.HasValue).WithName("Akcijska cijena");
        RuleFor(x => x.Stock).InclusiveBetween(0, Ottoman.Domain.FieldLimits.StockMax).WithName("Zaliha");
        RuleFor(x => x.LowStockThreshold).InclusiveBetween(0, Ottoman.Domain.FieldLimits.StockMax).When(x => x.LowStockThreshold.HasValue).WithName("Prag zalihe");
    }
}

/// <param name="Delta">Positive = restock, negative = write-off. Never lets the stock go below zero.</param>
public record StockAdjustRequest(int Delta);

public class StockAdjustRequestValidator : AbstractValidator<StockAdjustRequest>
{
    public StockAdjustRequestValidator() =>
        RuleFor(x => x.Delta).NotEqual(0).InclusiveBetween(-Ottoman.Domain.FieldLimits.StockMax, Ottoman.Domain.FieldLimits.StockMax).WithName("Promjena zalihe");
}

public enum ProductSort
{
    Name,
    PriceAsc,
    PriceDesc,
    Newest,
}

public record ProductQuery(
    string? Search = null,
    int? CategoryId = null,
    int? BrandId = null,
    ProductSort Sort = ProductSort.Name,
    bool IncludeInactive = false,
    bool OnlyLowStock = false,
    bool OnlyOnSale = false);

/// <summary>A category or brand on the shop's entry page: how many products it has on the shelf and a picture.</summary>
/// <param name="IsLogo">The picture is a brand logo (shown whole, on a light ground), not a product photo.</param>
public record ShopTileDto(int Id, string Name, int ProductCount, string? ImageUrl, bool IsLogo = false);

/// <summary>Everything the shop entry page shows. Only products that are active and in stock are counted.</summary>
public record ShopOverviewDto(
    IReadOnlyList<ShopTileDto> Categories,
    IReadOnlyList<ShopTileDto> Brands,
    IReadOnlyList<ShopCardDto> Cards,
    IReadOnlyList<ShopBlockDto> Blocks);

/// <summary>A shop section the admin chose to show as a card on the entry page.</summary>
/// <param name="MaxDiscountPercent">The deepest discount among its products (0 when none is on sale).</param>
public record ShopCardDto(
    int SectionId, string Title, ShopSectionKind Kind, int ProductCount, int MaxDiscountPercent, string? ImageUrl, string? Eyebrow = null,
    ShopSectionStyle? Style = null);

public interface IProductCatalog
{
    Task<ShopOverviewDto> GetOverviewAsync(CancellationToken ct);

    Task<PagedResult<ProductDto>> ListAsync(ProductQuery query, PageQuery page, CancellationToken ct);
    Task<Result<ProductDto>> GetAsync(int id, bool includeInactive, CancellationToken ct);

    /// <summary>Active products by id, in the order of <paramref name="ids"/> (used to show ranked recommendations).</summary>
    Task<IReadOnlyList<ProductDto>> GetManyAsync(IReadOnlyList<int> ids, CancellationToken ct);
    Task<Result<ProductDto>> CreateAsync(ProductUpsertRequest request, CancellationToken ct);
    Task<Result<ProductDto>> UpdateAsync(int id, ProductUpsertRequest request, CancellationToken ct);
    Task<Result<ProductDto>> AdjustStockAsync(int id, int delta, CancellationToken ct);
    Task<Result<bool>> DeactivateAsync(int id, CancellationToken ct);

    Task<IReadOnlyList<BrandDto>> ListBrandsAsync(CancellationToken ct);
    Task<PagedResult<BrandDto>> PageBrandsAsync(string? search, PageQuery page, CancellationToken ct);
    Task<Result<BrandDto>> GetBrandAsync(int id, CancellationToken ct);
    Task<Result<BrandDto>> CreateBrandAsync(NameRequest request, CancellationToken ct);
    Task<Result<BrandDto>> UpdateBrandAsync(int id, NameRequest request, CancellationToken ct);
    Task<Result<bool>> DeleteBrandAsync(int id, CancellationToken ct);

    Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(CancellationToken ct);
    Task<PagedResult<CategoryDto>> PageCategoriesAsync(string? search, PageQuery page, CancellationToken ct);
    Task<Result<CategoryDto>> CreateCategoryAsync(NameRequest request, CancellationToken ct);
    Task<Result<CategoryDto>> UpdateCategoryAsync(int id, NameRequest request, CancellationToken ct);
    Task<Result<bool>> DeleteCategoryAsync(int id, CancellationToken ct);
}
