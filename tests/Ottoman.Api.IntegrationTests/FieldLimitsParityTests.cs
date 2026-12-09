using FluentAssertions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Ottoman.Application.Auth;
using Ottoman.Application.Catalog;
using Ottoman.Application.Common;
using Ottoman.Application.Employees;
using Ottoman.Application.Gallery;
using Ottoman.Application.Notifications;
using Ottoman.Application.Orders;
using Ottoman.Application.Reservations;
using Ottoman.Application.Reviews;
using Ottoman.Application.Salon;
using Ottoman.Application.Shop;
using Ottoman.Domain;
using Ottoman.Domain.Entities;
using Ottoman.Domain.Orders;
using Ottoman.Domain.Reservations;
using Ottoman.Infrastructure.Identity;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Api.IntegrationTests;

/// <summary>
/// The request validators and the database columns take their limits from the same constants, so a value the API
/// accepts is never cut off or refused by the database. Needs no database: the EF model is built in memory.
/// </summary>
public class FieldLimitsParityTests
{
    static FieldLimitsParityTests() => BosnianValidation.Configure();

    private static readonly Microsoft.EntityFrameworkCore.Metadata.IModel Model =
        new DesignTimeFactory().CreateDbContext([]).Model;

    private static int? Column<T>(string property) =>
        Model.FindEntityType(typeof(T))!.FindProperty(property)!.GetMaxLength();

    public static TheoryData<string, int?, int> Columns => new()
    {
        { "AppUser.FirstName", Column<AppUser>(nameof(AppUser.FirstName)), FieldLimits.PersonName },
        { "AppUser.LastName", Column<AppUser>(nameof(AppUser.LastName)), FieldLimits.PersonName },
        { "AppUser.Bio", Column<AppUser>(nameof(AppUser.Bio)), FieldLimits.Bio },
        { "EmployeeProfile.Bio", Column<EmployeeProfile>(nameof(EmployeeProfile.Bio)), FieldLimits.Bio },
        { "SalonSettings.Name", Column<SalonSettings>(nameof(SalonSettings.Name)), FieldLimits.SalonName },
        { "SalonSettings.Description", Column<SalonSettings>(nameof(SalonSettings.Description)), FieldLimits.SalonDescription },
        { "SalonSettings.MapsUrl", Column<SalonSettings>(nameof(SalonSettings.MapsUrl)), FieldLimits.MapsUrl },
        { "SalonSettings.InstagramUrl", Column<SalonSettings>(nameof(SalonSettings.InstagramUrl)), FieldLimits.SocialUrl },
        { "SalonSettings.FacebookUrl", Column<SalonSettings>(nameof(SalonSettings.FacebookUrl)), FieldLimits.SocialUrl },
        { "SalonSettings.Currency", Column<SalonSettings>(nameof(SalonSettings.Currency)), FieldLimits.Currency },
        { "Service.Name", Column<Service>(nameof(Service.Name)), FieldLimits.ServiceName },
        { "Service.Description", Column<Service>(nameof(Service.Description)), FieldLimits.ServiceDescription },
        { "ReservationItem.ServiceName", Column<ReservationItem>(nameof(ReservationItem.ServiceName)), FieldLimits.ServiceName },
        { "Product.Name", Column<Product>(nameof(Product.Name)), FieldLimits.ProductName },
        { "OrderItem.ProductName", Column<OrderItem>(nameof(OrderItem.ProductName)), FieldLimits.ProductName },
        { "Brand.Name", Column<Brand>(nameof(Brand.Name)), FieldLimits.ShortName },
        { "Category.Name", Column<Category>(nameof(Category.Name)), FieldLimits.ShortName },
        { "HaircutCategory.Name", Column<HaircutCategory>(nameof(HaircutCategory.Name)), FieldLimits.ShortName },
        { "EmployeeTitle.Name", Column<EmployeeTitle>(nameof(EmployeeTitle.Name)), FieldLimits.ShortName },
        { "GalleryItem.Caption", Column<GalleryItem>(nameof(GalleryItem.Caption)), FieldLimits.GalleryCaption },
        { "Announcement.Title", Column<Announcement>(nameof(Announcement.Title)), FieldLimits.AnnouncementTitle },
        { "Announcement.Body", Column<Announcement>(nameof(Announcement.Body)), FieldLimits.AnnouncementBody },
        { "UserNotification.Title", Column<UserNotification>(nameof(UserNotification.Title)), FieldLimits.AnnouncementTitle },
        { "UserNotification.Body", Column<UserNotification>(nameof(UserNotification.Body)), FieldLimits.AnnouncementBody },
        { "Review.Comment", Column<Review>(nameof(Review.Comment)), FieldLimits.ReviewComment },
        { "Review.ReplyText", Column<Review>(nameof(Review.ReplyText)), FieldLimits.ReviewReply },
        { "Reservation.Note", Column<Reservation>(nameof(Reservation.Note)), BookingPolicy.MaxNoteLength },
        { "Order.Note", Column<Order>(nameof(Order.Note)), FieldLimits.Note },
        { "Order.DeliveryAddress", Column<Order>(nameof(Order.DeliveryAddress)), DeliveryRules.MaxAddressLength },
        { "City.Name", Column<City>(nameof(City.Name)), FieldLimits.ShortName },
        { "Order.DeliveryPhone", Column<Order>(nameof(Order.DeliveryPhone)), FieldLimits.Phone },
        { "Order.CancelReason", Column<Order>(nameof(Order.CancelReason)), CancellationRules.MaxReasonLength },
    };

    [Theory]
    [MemberData(nameof(Columns))]
    public void Each_column_is_sized_from_its_rule(string column, int? actual, int expected) =>
        actual.Should().Be(expected, column);

    /// <summary>A validator, a request whose one field holds <c>n</c> characters, and that field's limit.</summary>
    public record Case(IValidator Validator, Func<int, object> Request, int Limit);

    private static string S(int n) => new('a', n);

    public static TheoryData<string> CaseNames => new(Cases.Keys);

    private static readonly Dictionary<string, Case> Cases = new()
    {
        ["Register.FirstName"] = new(new RegisterRequestValidator(), n => new RegisterRequest(S(n), "B", "a@b.ba", "061 123 456", "Str0ng_Pass!", Address: "Testna 1", CityId: 1), FieldLimits.PersonName),
        ["Profile.LastName"] = new(new UpdateProfileRequestValidator(), n => new UpdateProfileRequest("A", S(n), "061 123 456", Address: "Testna 1", CityId: 1), FieldLimits.PersonName),
        ["OwnEmployee.Bio"] = new(new UpdateOwnEmployeeProfileRequestValidator(), n => new UpdateOwnEmployeeProfileRequest(null, S(n), null), FieldLimits.Bio),
        ["Salon.Name"] = new(new UpdateSalonProfileRequestValidator(), n => Salon(name: S(n)), FieldLimits.SalonName),
        ["Salon.Description"] = new(new UpdateSalonProfileRequestValidator(), n => Salon(description: S(n)), FieldLimits.SalonDescription),
        ["Salon.Address"] = new(new UpdateSalonProfileRequestValidator(), n => Salon(address: S(n)), FieldLimits.SalonAddress),
        ["Service.Name"] = new(new ServiceUpsertRequestValidator(), n => new ServiceUpsertRequest(S(n), null, 10, 30), FieldLimits.ServiceName),
        ["Service.Description"] = new(new ServiceUpsertRequestValidator(), n => new ServiceUpsertRequest("X", S(n), 10, 30), FieldLimits.ServiceDescription),
        ["Product.Name"] = new(new ProductUpsertRequestValidator(), n => ProductOf(name: S(n)), FieldLimits.ProductName),
        ["Product.Description"] = new(new ProductUpsertRequestValidator(), n => ProductOf(description: S(n)), FieldLimits.ProductDescription),
        ["Brand.Name"] = new(new NameRequestValidator(), n => new NameRequest(S(n)), FieldLimits.ShortName),
        ["Brand.Description"] = new(new NameRequestValidator(), n => new NameRequest("X", S(n)), FieldLimits.ShortDescription),
        ["Haircut.Name"] = new(new HaircutCategoryRequestValidator(), n => new HaircutCategoryRequest(S(n)), FieldLimits.ShortName),
        ["Title.Name"] = new(new AddEmployeeTitleRequestValidator(), n => new AddEmployeeTitleRequest(S(n)), FieldLimits.ShortName),
        ["Gallery.Caption"] = new(new UpdateGalleryItemRequestValidator(), n => new UpdateGalleryItemRequest(1, null, S(n), false), FieldLimits.GalleryCaption),
        ["Announcement.Title"] = new(new AnnouncementRequestValidator(), n => new AnnouncementRequest(S(n), "B", AnnouncementAudience.All), FieldLimits.AnnouncementTitle),
        ["Announcement.Body"] = new(new AnnouncementRequestValidator(), n => new AnnouncementRequest("T", S(n), AnnouncementAudience.All), FieldLimits.AnnouncementBody),
        ["Review.Comment"] = new(new UpdateReviewRequestValidator(), n => new UpdateReviewRequest(5, S(n)), FieldLimits.ReviewComment),
        ["Review.Reply"] = new(new ReplyRequestValidator(), n => new ReplyRequest(S(n)), FieldLimits.ReviewReply),
        ["Reservation.Note"] = new(new CreateReservationRequestValidator(), n => new CreateReservationRequest("e", [1], DateTime.UtcNow, S(n)), BookingPolicy.MaxNoteLength),
        ["Reservation.CancelReason"] = new(new CancelReservationRequestValidator(), n => new CancelReservationRequest(S(n)), CancellationRules.MaxReasonLength),
        ["Order.Note"] = new(new CreateOrderRequestValidator(), n => new CreateOrderRequest([new OrderLineRequest(1, 1)], FulfilmentType.Pickup, PaymentMethod.OnReceipt, S(n)), FieldLimits.Note),
        ["Order.CancelReason"] = new(new CancelOrderRequestValidator(), n => new CancelOrderRequest(S(n)), CancellationRules.MaxReasonLength),
        ["TimeOff.Reason"] = new(new CreateTimeOffRequestValidator(), n => new CreateTimeOffRequest(DateTime.UtcNow, DateTime.UtcNow.AddHours(1), S(n)), FieldLimits.TimeOffReason),
    };

    private static UpdateSalonProfileRequest Salon(string name = "Ottoman", string? description = null, string? address = null) =>
        new(name, description, address, null, null, null, null,
            [.. Enumerable.Range(0, 7).Select(d => new OpeningHoursDto(d, null, null))]);

    private static ProductUpsertRequest ProductOf(string name = "X", string? description = null) =>
        new(name, description, null, null, 10, 1, null);

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void The_validator_takes_exactly_the_limit(string name)
    {
        var c = Cases[name];
        Valid(c.Validator, c.Request(c.Limit)).Should().BeTrue($"{name} with {c.Limit} characters fits the column");
        Valid(c.Validator, c.Request(c.Limit + 1)).Should().BeFalse($"{name} with {c.Limit + 1} characters does not");
    }

    private static bool Valid(IValidator v, object request) => v.Validate(new ValidationContext<object>(request)).IsValid;
}
