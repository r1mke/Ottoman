using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ottoman.Application.Auth;
using Ottoman.Application.Catalog;
using Ottoman.Application.Employees;
using Ottoman.Application.Reservations;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Api.IntegrationTests;

[Collection("api")]
public class EmployeeDeleteTests(ApiFixture api)
{
    private const string Password = "Emp_Pass123!";
    // Every test books its own new barber, so any near Monday will do; taking a week from Days would push the other
    // classes' dates towards the end of the booking window.
    private static readonly DateOnly Monday = NextMonday();

    private static DateOnly NextMonday()
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3);
        while (day.DayOfWeek != DayOfWeek.Monday) day = day.AddDays(1);
        return day;
    }
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Sarajevo");

    private async Task<HttpClient> Admin() =>
        api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

    private async Task<(EmployeeDto Barber, string Email, int ServiceId)> NewBarber(HttpClient admin)
    {
        var serviceId = (await admin.GetFromJsonAsync<List<ServiceDto>>("/api/v1/services"))!.Single(s => s.Name == "Šišanje").Id;
        var email = TestClient.UniqueEmail("del");
        var created = await admin.PostAsJsonAsync("/api/v1/employees",
            new CreateEmployeeRequest("Brisani", "Frizer", email, "061 123 456", Password, "Barber", null, [serviceId], Address: "Testna 1", CityId: 1));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var barber = (await created.Content.ReadFromJsonAsync<EmployeeDto>())!;
        (await admin.PutAsJsonAsync($"/api/v1/employees/{barber.Id}/working-hours",
            new SetWorkingHoursRequest([new(DayOfWeek.Monday, "09:00", "17:00", null, null)]))).EnsureSuccessStatusCode();
        return (barber, email, serviceId);
    }

    private static UpdateEmployeeRequest Reactivate() => new("Brisani", "Frizer", null, "Barber", null, IsActive: true);

    [Fact]
    public async Task A_deleted_barber_is_gone_from_every_list_and_cannot_be_changed_or_brought_back()
    {
        var admin = await Admin();
        var (barber, _, serviceId) = await NewBarber(admin);
        var client = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        var url = $"/api/v1/employees/{barber.Id}";

        (await admin.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await admin.GetFromJsonAsync<List<EmployeeDto>>("/api/v1/employees?includeInactive=true"))!
            .Should().NotContain(e => e.Id == barber.Id);
        (await client.GetFromJsonAsync<List<EmployeeDto>>("/api/v1/employees"))!.Should().NotContain(e => e.Id == barber.Id);
        (await admin.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"{url}/availability?date={Monday:yyyy-MM-dd}&serviceIds={serviceId}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await admin.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.PutAsJsonAsync(url, Reactivate())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.PutAsJsonAsync($"{url}/services", new SetEmployeeServicesRequest([serviceId]))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.GetAsync($"{url}/working-hours")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.PostAsJsonAsync($"{url}/time-off",
            new CreateTimeOffRequest(DateTime.UtcNow.AddDays(3), DateTime.UtcNow.AddDays(4), null))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.DeleteAsync($"{url}/photo")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.PostAsJsonAsync($"/api/v1/users/{barber.Id}/password", new { newPassword = "Nova_Lozinka1!" }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_former_barber_registers_as_a_client_with_the_same_address_and_gets_a_new_account()
    {
        var admin = await Admin();
        var (barber, email, _) = await NewBarber(admin);
        (await admin.DeleteAsync($"/api/v1/employees/{barber.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await api.CreateClient().Register(email)).IsSuccessStatusCode.Should().BeTrue();
        var auth = await api.CreateClient().LoginOk(email, TestClient.StrongPassword);

        auth.User.Id.Should().NotBe(barber.Id);
        auth.User.Roles.Should().BeEquivalentTo([Ottoman.Domain.Roles.Client]);
        // The password from the barber days opens nothing.
        (await api.CreateClient().Login(email, Password)).IsSuccessStatusCode.Should().BeFalse();

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OttomanDbContext>();
        var kept = await db.EmployeeProfiles.AsNoTracking().SingleAsync(p => p.UserId == barber.Id);
        kept.DeletedEmail.Should().BeEquivalentTo(email);
    }

    [Fact]
    public async Task The_address_of_a_deleted_barber_can_be_given_to_a_new_barber()
    {
        var admin = await Admin();
        var (barber, email, _) = await NewBarber(admin);
        (await admin.DeleteAsync($"/api/v1/employees/{barber.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var again = await admin.PostAsJsonAsync("/api/v1/employees",
            new CreateEmployeeRequest("Brisani", "Frizer", email, "061 123 456", "Druga_Lozinka1!", "Barber", null, null, Address: "Testna 1", CityId: 1));

        again.StatusCode.Should().Be(HttpStatusCode.Created);
        (await again.Content.ReadFromJsonAsync<EmployeeDto>())!.Id.Should().NotBe(barber.Id);
        (await api.CreateClient().LoginOk(email, "Druga_Lozinka1!")).User.Roles
            .Should().BeEquivalentTo([Ottoman.Domain.Roles.Employee]);
    }

    [Fact]
    public async Task Deleting_ends_the_open_session_and_blocks_a_new_sign_in()
    {
        var admin = await Admin();
        var (barber, email, _) = await NewBarber(admin);
        var auth = await api.CreateClient().LoginOk(email, Password);
        var session = api.CreateClient().As(auth);
        (await session.GetAsync("/api/v1/me")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await admin.DeleteAsync($"/api/v1/employees/{barber.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await session.GetAsync("/api/v1/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(auth.RefreshToken)))
            .IsSuccessStatusCode.Should().BeFalse();
        (await api.CreateClient().Login(email, Password)).IsSuccessStatusCode.Should().BeFalse();
    }

    [Fact]
    public async Task Future_bookings_block_the_delete_and_the_history_stays_after_it()
    {
        var admin = await Admin();
        var (barber, _, serviceId) = await NewBarber(admin);
        var client = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        var start = Ottoman.Domain.Scheduling.LocalTime.ToUtc(Monday, new TimeOnly(10, 0), Zone);
        var booked = await client.PostAsJsonAsync("/api/v1/reservations",
            new CreateReservationRequest(barber.Id, [serviceId], start, null));
        booked.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await booked.Content.ReadFromJsonAsync<ReservationDto>())!.Id;

        var refused = await admin.DeleteAsync($"/api/v1/employees/{barber.Id}");

        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("clashes").And.Contain($"\"reservationId\":{id}");
        (await admin.GetFromJsonAsync<EmployeeDto>($"/api/v1/employees/{barber.Id}"))!.IsActive.Should().BeTrue();

        (await admin.PostAsJsonAsync($"/api/v1/reservations/{id}/cancel",
            new CancelReservationRequest("Uposlenik odlazi iz salona"))).EnsureSuccessStatusCode();
        (await admin.DeleteAsync($"/api/v1/employees/{barber.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // The client still sees who the cancelled appointment was with.
        (await client.GetStringAsync($"/api/v1/reservations/{id}")).Should().Contain("Brisani Frizer");
    }

    [Fact]
    public async Task A_service_with_future_bookings_cannot_be_taken_away_from_the_barber()
    {
        var admin = await Admin();
        var (barber, _, serviceId) = await NewBarber(admin);
        var client = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        var start = Ottoman.Domain.Scheduling.LocalTime.ToUtc(Monday, new TimeOnly(10, 0), Zone);
        var booked = await client.PostAsJsonAsync("/api/v1/reservations", new CreateReservationRequest(barber.Id, [serviceId], start, null));
        booked.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await booked.Content.ReadFromJsonAsync<ReservationDto>())!.Id;
        var url = $"/api/v1/employees/{barber.Id}/services";

        var refused = await admin.PutAsJsonAsync(url, new SetEmployeeServicesRequest([]));
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("buduće rezervacije (1)").And.Contain("Šišanje");
        (await admin.GetFromJsonAsync<EmployeeDto>($"/api/v1/employees/{barber.Id}"))!.ServiceIds.Should().NotBeEmpty();

        (await admin.PostAsJsonAsync($"/api/v1/reservations/{id}/cancel", new CancelReservationRequest("Usluga se više ne radi"))).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync(url, new SetEmployeeServicesRequest([]))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Bookings_are_handed_over_to_a_free_barber_and_then_the_delete_passes()
    {
        var admin = await Admin();
        var (leaving, _, serviceId) = await NewBarber(admin);
        var (colleague, _, _) = await NewBarber(admin);
        var client = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        var other = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        var ten = Ottoman.Domain.Scheduling.LocalTime.ToUtc(Monday, new TimeOnly(10, 0), Zone);
        var eleven = Ottoman.Domain.Scheduling.LocalTime.ToUtc(Monday, new TimeOnly(11, 0), Zone);

        async Task<int> Book(HttpClient who, string barberId, DateTime at)
        {
            var res = await who.PostAsJsonAsync("/api/v1/reservations", new CreateReservationRequest(barberId, [serviceId], at, null));
            res.StatusCode.Should().Be(HttpStatusCode.Created);
            return (await res.Content.ReadFromJsonAsync<ReservationDto>())!.Id;
        }

        var id = await Book(client, leaving.Id, ten);
        await Book(other, colleague.Id, ten);
        var move = $"/api/v1/reservations/{id}/reschedule";

        // The colleague already has somebody at that time.
        (await admin.PutAsJsonAsync(move, new RescheduleReservationRequest(ten, colleague.Id)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        // Somebody who does not do the service cannot take it over.
        var (idle, _, _) = await NewBarber(admin);
        (await admin.PutAsJsonAsync($"/api/v1/employees/{idle.Id}/services", new SetEmployeeServicesRequest([])))
            .EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync(move, new RescheduleReservationRequest(eleven, idle.Id)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var moved = await admin.PutAsJsonAsync(move, new RescheduleReservationRequest(eleven, colleague.Id));
        moved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await moved.Content.ReadFromJsonAsync<ReservationDto>())!.EmployeeId.Should().Be(colleague.Id);

        (await admin.DeleteAsync($"/api/v1/employees/{leaving.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OttomanDbContext>();
        (await db.Set<Ottoman.Domain.Entities.OutboxMessage>().AsNoTracking()
                .Where(o => o.Type == "ReservationRescheduled").Select(o => o.PayloadJson).ToListAsync())
            .Should().Contain(payload => payload.Contains(leaving.Id) && payload.Contains(colleague.Id));
    }

    [Fact]
    public async Task A_client_may_move_the_booking_to_another_barber_who_does_the_service_and_is_free()
    {
        var admin = await Admin();
        var (first, _, serviceId) = await NewBarber(admin);
        var (second, _, _) = await NewBarber(admin);
        var (idle, _, _) = await NewBarber(admin);
        (await admin.PutAsJsonAsync($"/api/v1/employees/{idle.Id}/services", new SetEmployeeServicesRequest([]))).EnsureSuccessStatusCode();
        var client = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        var stranger = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        var other = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        var ten = Ottoman.Domain.Scheduling.LocalTime.ToUtc(Monday, new TimeOnly(10, 0), Zone);
        var booked = await client.PostAsJsonAsync("/api/v1/reservations", new CreateReservationRequest(first.Id, [serviceId], ten, null));
        booked.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await booked.Content.ReadFromJsonAsync<ReservationDto>())!.Id;
        var move = $"/api/v1/reservations/{id}/reschedule";
        (await other.PostAsJsonAsync("/api/v1/reservations", new CreateReservationRequest(second.Id, [serviceId], ten, null)))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        // Not a barber who does not do the service, not one who is busy then, and never somebody else's booking.
        (await client.PutAsJsonAsync(move, new RescheduleReservationRequest(ten.AddHours(1), idle.Id))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PutAsJsonAsync(move, new RescheduleReservationRequest(ten, second.Id))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await stranger.PutAsJsonAsync(move, new RescheduleReservationRequest(ten.AddHours(1), second.Id))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var moved = await client.PutAsJsonAsync(move, new RescheduleReservationRequest(ten.AddHours(1), second.Id));
        moved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await moved.Content.ReadFromJsonAsync<ReservationDto>())!.EmployeeId.Should().Be(second.Id);
    }

    [Fact]
    public async Task Only_the_admin_deletes_and_an_unknown_id_is_not_found()
    {
        var admin = await Admin();
        var (barber, email, _) = await NewBarber(admin);
        var url = $"/api/v1/employees/{barber.Id}";
        var self = api.CreateClient().As(await api.CreateClient().LoginOk(email, Password));
        var client = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);

        (await api.CreateClient().DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await self.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.DeleteAsync("/api/v1/employees/nepostoji")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_deactivated_barber_can_also_be_deleted()
    {
        var admin = await Admin();
        var (barber, _, _) = await NewBarber(admin);
        var url = $"/api/v1/employees/{barber.Id}";
        (await admin.PutAsJsonAsync(url, Reactivate() with { IsActive = false })).EnsureSuccessStatusCode();

        (await admin.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
