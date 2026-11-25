using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Ottoman.Application.Catalog;
using Ottoman.Application.Employees;
using Ottoman.Application.Reservations;
using Ottoman.Application.Shop;
using Ottoman.Domain.Scheduling;

namespace Ottoman.Api.IntegrationTests;

/// <summary>Regression tests for the bugs the whole-app edge-case run found (see tmp/edge_cases_app.md).</summary>
[Collection("api")]
public class EdgeCaseFixTests(ApiFixture api)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Sarajevo");

    private static DateTime At(DateOnly day, int hour) => LocalTime.ToUtc(day, new TimeOnly(hour, 0), Zone);

    private static int _seq;

    private static string Unique(string prefix) => $"{prefix} {Interlocked.Increment(ref _seq)} {Guid.NewGuid():N}";

    private async Task<HttpClient> Admin() =>
        api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

    private async Task<(string Id, HttpClient Http, string Email)> NewClient()
    {
        var (email, auth) = await api.CreateClient().NewClient();
        return (auth.User.Id, api.CreateClient().As(auth), email);
    }

    private async Task<(string Id, int ServiceId)> KerimAndService(HttpClient admin)
    {
        var kerim = (await api.CreateClient().LoginOk("kerim@ottoman.local", ApiFixture.DemoPassword)).User.Id;
        var service = (await admin.GetFromJsonAsync<List<ServiceDto>>("/api/v1/services"))!.Single(s => s.Name == "Šišanje").Id;
        return (kerim, service);
    }

    // ---- B1: blocking a client

    [Fact]
    public async Task Blocking_a_client_cancels_their_future_bookings_and_unpaid_orders_and_nobody_can_book_for_them()
    {
        var admin = await Admin();
        var (clientId, client, _) = await NewClient();
        var (kerim, service) = await KerimAndService(admin);

        var booked = await client.PostAsJsonAsync("/api/v1/reservations",
            new CreateReservationRequest(kerim, [service], At(Days.Next(), 14), null));
        booked.StatusCode.Should().Be(HttpStatusCode.Created);
        var reservationId = (await booked.Content.ReadFromJsonAsync<ReservationDto>())!.Id;

        var product = (await (await admin.PostAsJsonAsync("/api/v1/products",
            new ProductUpsertRequest(Unique("Blokada"), "opis", null, null, 10m, 5, null, true))).Content.ReadFromJsonAsync<ProductDto>())!;
        var order = await client.PostAsJsonAsync("/api/v1/orders", new
        {
            items = new[] { new { productId = product.Id, quantity = 2 } },
            fulfilment = 0,
            paymentMethod = 1, // pay at pickup: nobody has paid, stock is held
        });
        order.StatusCode.Should().Be(HttpStatusCode.Created);

        (await admin.PostAsync($"/api/v1/clients/{clientId}/block", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var after = (await admin.GetFromJsonAsync<ReservationDto>($"/api/v1/reservations/{reservationId}"))!;
        after.Status.Should().Be("Cancelled", "the client cannot sign in to cancel it, and it would keep the time taken");
        after.CancelReason.Should().Contain("blokiran");
        (await admin.GetFromJsonAsync<ProductDto>($"/api/v1/products/{product.Id}"))!.Stock.Should().Be(5, "the held stock is back");

        var forBlocked = await admin.PostAsJsonAsync("/api/v1/reservations",
            new CreateReservationRequest(kerim, [service], At(Days.Next(), 15), null, clientId));
        forBlocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await forBlocked.Content.ReadAsStringAsync()).Should().Contain("blokiran");
    }

    // ---- B3: change-password counts as a guess

    [Fact]
    public async Task Guessing_the_current_password_in_change_password_locks_the_account_like_a_login_would()
    {
        var (_, _, email) = await NewClient();
        var http = api.CreateClient().As(await api.CreateClient().LoginOk(email, TestClient.StrongPassword));

        for (var i = 0; i < 5; i++)
            (await http.PostAsJsonAsync("/api/v1/me/change-password", new { currentPassword = "Wrong_Pass9!", newPassword = "Other_Pass1!" }))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Even the right password does not get through any more: the account is locked.
        (await http.PostAsJsonAsync("/api/v1/me/change-password", new { currentPassword = TestClient.StrongPassword, newPassword = "Other_Pass1!" }))
            .StatusCode.Should().NotBe(HttpStatusCode.OK);
        (await api.CreateClient().Login(email, TestClient.StrongPassword)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_successful_password_change_resets_the_failed_guess_counter()
    {
        var (_, _, email) = await NewClient();
        var http = api.CreateClient().As(await api.CreateClient().LoginOk(email, TestClient.StrongPassword));
        for (var i = 0; i < 3; i++)
            await http.PostAsJsonAsync("/api/v1/me/change-password", new { currentPassword = "Wrong_Pass9!", newPassword = "Other_Pass1!" });

        (await http.PostAsJsonAsync("/api/v1/me/change-password", new { currentPassword = TestClient.StrongPassword, newPassword = "Other_Pass1!" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // The three earlier misses were wiped: it takes five new ones to lock the account.
        for (var i = 0; i < 4; i++) await api.CreateClient().Login(email, "Wrong_Pass9!");
        (await api.CreateClient().Login(email, "Other_Pass1!")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---- B4: working hours

    [Theory]
    [InlineData(7)]
    [InlineData(-1)]
    public async Task Working_hours_refuse_a_day_that_does_not_exist(int day)
    {
        var admin = await Admin();
        var (kerim, _) = await KerimAndService(admin);
        var res = await admin.PutAsJsonAsync($"/api/v1/employees/{kerim}/working-hours",
            new { days = new[] { new { dayOfWeek = day, start = "09:00", end = "17:00", breakStart = (string?)null, breakEnd = (string?)null } } });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---- B6: stock never above the maximum

    [Fact]
    public async Task Stock_cannot_be_raised_above_the_maximum_which_would_make_the_product_uneditable()
    {
        var admin = await Admin();
        var product = (await (await admin.PostAsJsonAsync("/api/v1/products",
            new ProductUpsertRequest(Unique("Zaliha max"), "opis", null, null, 10m, 100_000, null, true))).Content.ReadFromJsonAsync<ProductDto>())!;

        var over = await admin.PostAsJsonAsync($"/api/v1/products/{product.Id}/stock", new { delta = 1 });

        over.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.GetFromJsonAsync<ProductDto>($"/api/v1/products/{product.Id}"))!.Stock.Should().Be(100_000);
        (await admin.PostAsJsonAsync($"/api/v1/products/{product.Id}/stock", new { delta = -1 })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---- B7: time off already over

    [Fact]
    public async Task Time_off_that_is_already_over_is_refused()
    {
        var admin = await Admin();
        var (kerim, _) = await KerimAndService(admin);
        var past = await admin.PostAsJsonAsync($"/api/v1/employees/{kerim}/time-off",
            new { startUtc = "2020-01-01T08:00:00Z", endUtc = "2020-01-01T09:00:00Z" });
        past.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---- B8 / B9: phone

    [Fact]
    public async Task A_phone_with_a_line_break_is_refused_and_a_blank_one_means_no_phone()
    {
        var (_, http, _) = await NewClient();

        (await http.PutAsJsonAsync("/api/v1/me", new { firstName = "A", lastName = "B", phone = "061\n123456" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var blank = await http.PutAsJsonAsync("/api/v1/me", new { firstName = "A", lastName = "B", phone = "   " });
        blank.StatusCode.Should().Be(HttpStatusCode.OK);
        (await blank.Content.ReadAsStringAsync()).Should().Contain("\"phone\":null");

        (await http.PutAsJsonAsync("/api/v1/me", new { firstName = "A", lastName = "B", phone = "061 123 456" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---- B10: names

    [Fact]
    public async Task A_name_made_only_of_invisible_characters_is_refused()
    {
        var admin = await Admin();
        (await admin.PostAsJsonAsync("/api/v1/brands", new { name = "​​" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PostAsJsonAsync("/api/v1/brands", new { name = Unique("Vidljiv") })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    // ---- B11: creating a barber

    [Fact]
    public async Task Creating_a_barber_refuses_the_same_service_twice_like_changing_the_services_does()
    {
        var admin = await Admin();
        var (_, service) = await KerimAndService(admin);
        var res = await admin.PostAsJsonAsync("/api/v1/employees", new
        {
            firstName = "Dupli",
            lastName = "Servis",
            email = TestClient.UniqueEmail("dup"),
            password = "Str0ng_Pass!",
            title = "Frizer",
            serviceIds = new[] { service, service },
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---- B5: a card payment below the processor's minimum

    [Fact]
    public async Task A_card_order_below_the_minimum_is_refused_clearly_and_leaves_nothing_behind()
    {
        var admin = await Admin();
        var (_, client, _) = await NewClient();
        var cheap = (await (await admin.PostAsJsonAsync("/api/v1/products",
            new ProductUpsertRequest(Unique("Jeftino"), "opis", null, null, 0.50m, 10, null, true))).Content.ReadFromJsonAsync<ProductDto>())!;

        var res = await client.PostAsJsonAsync("/api/v1/orders", new
        {
            items = new[] { new { productId = cheap.Id, quantity = 1 } },
            fulfilment = 0,
            paymentMethod = 0, // card
        });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await res.Content.ReadAsStringAsync()).Should().Contain("1,00 KM").And.NotContain("nije dostupno");
        (await admin.GetFromJsonAsync<ProductDto>($"/api/v1/products/{cheap.Id}"))!.Stock.Should().Be(10, "nothing was reserved");
        var mine = await client.GetFromJsonAsync<Ottoman.Application.Common.PagedResult<Ottoman.Application.Orders.OrderDto>>("/api/v1/orders");
        mine!.Items.Should().BeEmpty("no closed order was written either");

        // The same small basket is fine when it is paid at pickup.
        (await client.PostAsJsonAsync("/api/v1/orders", new
        {
            items = new[] { new { productId = cheap.Id, quantity = 1 } },
            fulfilment = 0,
            paymentMethod = 1,
        })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    // ---- B14: headers

    [Fact]
    public async Task Responses_do_not_name_the_web_server_and_forbid_loading_anything()
    {
        var res = await api.CreateClient().GetAsync("/api/v1/salon");

        res.Headers.Contains("Server").Should().BeFalse();
        res.Headers.GetValues("Content-Security-Policy").Single().Should().Contain("default-src 'none'");
    }
}
