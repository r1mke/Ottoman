using FluentValidation;
using Ottoman.Application.Auth;
using Ottoman.Application.Common;
using Ottoman.Domain;

namespace Ottoman.Application.Orders;

/// <summary>The client says which products and how many; prices and totals are always computed on the server.</summary>
public record OrderLineRequest(int ProductId, int Quantity);

/// <summary>Where a delivery goes; required for <see cref="FulfilmentType.Delivery"/>, ignored for pickup.</summary>
public record DeliveryDetails(string? Address, int? CityId, string? Phone);

public record CreateOrderRequest(
    IReadOnlyList<OrderLineRequest> Items,
    FulfilmentType Fulfilment,
    PaymentMethod PaymentMethod,
    string? Note = null,
    DeliveryDetails? Delivery = null);

public class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderRequestValidator()
    {
        RuleFor(x => x.Items).NotNull().NotEmpty().WithMessage("Košarica je prazna.");
        RuleForEach(x => x.Items).ChildRules(i =>
        {
            i.RuleFor(l => l.ProductId).GreaterThan(0);
            i.RuleFor(l => l.Quantity).InclusiveBetween(1, Ottoman.Domain.Orders.OrderPricing.MaxQuantityPerLine)
                .WithName("Količina");
        });
        RuleFor(x => x.Fulfilment).IsInEnum().WithMessage("Odaberite preuzimanje u salonu ili dostavu.");
        // The delivery address is checked by the pure rule (also used by the service), field by field for the app.
        When(x => x.Fulfilment == FulfilmentType.Delivery, () =>
        {
            RuleFor(x => x.Delivery).NotNull().WithMessage("Unesite podatke za dostavu.").WithName("Dostava");
            RuleFor(x => x.Delivery!.Address).Must(a => Ottoman.Domain.Orders.DeliveryRules.AddressProblem(a) is null)
                .WithMessage(x => Ottoman.Domain.Orders.DeliveryRules.AddressProblem(x.Delivery!.Address)!)
                .When(x => x.Delivery is not null).WithName("Adresa");
            RuleFor(x => x.Delivery!.CityId).Must(c => Ottoman.Domain.Orders.DeliveryRules.CityProblem(c) is null)
                .WithMessage(x => Ottoman.Domain.Orders.DeliveryRules.CityProblem(x.Delivery!.CityId)!)
                .When(x => x.Delivery is not null).WithName("Grad");
            RuleFor(x => x.Delivery!.Phone).NotEmpty().WithMessage("Unesite broj telefona za dostavu.")
                .When(x => x.Delivery is not null).WithName("Telefon");
            RuleFor(x => x.Delivery!.Phone).BosnianPhone()
                .When(x => x.Delivery is not null).WithName("Telefon");
        });
        RuleFor(x => x.PaymentMethod).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(Ottoman.Domain.FieldLimits.Note).WithName("Napomena");
    }
}

public record OrderItemDto(int ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

/// <param name="DeliveryAddress">Street and number, for a delivery; null for pickup.</param>
public record OrderDto(
    int Id,
    string ClientId,
    string? ClientName,
    OrderStatus Status,
    FulfilmentType Fulfilment,
    PaymentMethod PaymentMethod,
    PaymentStatus? PaymentStatus,
    string? Note,
    decimal TotalPrice,
    DateTime CreatedAtUtc,
    DateTime? ExpiresUtc,
    DateTime? PaidAtUtc,
    DateTime? FulfilledAtUtc,
    DateTime? CancelledAtUtc,
    string? CancelledBy,
    IReadOnlyList<OrderItemDto> Items,
    /// <summary>Present only on the owner's pending card orders: lets the app confirm the payment.</summary>
    string? PaymentClientSecret = null,
    /// <summary>The money is in (decided by the server: card payment succeeded, or paid at pickup).</summary>
    bool IsPaid = false,
    /// <summary>Why the salon cancelled the order; shown to the client.</summary>
    string? CancelReason = null,
    string? DeliveryAddress = null,
    int? DeliveryCityId = null,
    string? DeliveryCityName = null,
    string? DeliveryPhone = null);

/// <summary>The salon must say why it cancels an order (the client gets it); a client may cancel without a reason.</summary>
public record CancelOrderRequest(string? Reason);

public class CancelOrderRequestValidator : AbstractValidator<CancelOrderRequest>
{
    public CancelOrderRequestValidator() =>
        RuleFor(x => x.Reason).MaximumLength(Ottoman.Domain.Reservations.CancellationRules.MaxReasonLength).WithName("Razlog");
}

public record OrderFilter(OrderStatus? Status = null, string? ClientId = null);

public interface IOrderService
{
    Task<Result<OrderDto>> CreateAsync(Actor actor, CreateOrderRequest request, CancellationToken ct);
    Task<PagedResult<OrderDto>> ListAsync(Actor actor, OrderFilter filter, PageQuery page, CancellationToken ct);
    Task<Result<OrderDto>> GetAsync(Actor actor, int id, CancellationToken ct);
    Task<Result<OrderDto>> CancelAsync(Actor actor, int id, string? reason, CancellationToken ct);
    Task<Result<OrderDto>> FulfilAsync(Actor actor, int id, CancellationToken ct);

    /// <summary>
    /// The app reports that the card sheet finished. The server asks the processor itself and finalises the order
    /// through the same idempotent path as the webhook; nothing the app says is taken as proof of payment.
    /// </summary>
    Task<Result<OrderDto>> ConfirmPaymentAsync(Actor actor, int id, CancellationToken ct);

    /// <summary>Releases stock of card orders that were not paid in time. Returns how many were closed.</summary>
    Task<int> ExpireUnpaidAsync(CancellationToken ct);

    /// <summary>Retries refunds that were decided but did not go through at the processor. Returns how many did now.</summary>
    Task<int> RetryPendingRefundsAsync(CancellationToken ct);
}
