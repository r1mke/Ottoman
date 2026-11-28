using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Ottoman.Application.Catalog;
using Ottoman.Application.Common;
using Ottoman.Application.Employees;
using Ottoman.Application.Reservations;
using Ottoman.Domain.Scheduling;

namespace Ottoman.Api.IntegrationTests;

[Collection("api")]
public class ServiceIncludesTests(ApiFixture api)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Sarajevo");

    private async Task<HttpClient> Admin() =>
        api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

    private static async Task<ServiceDto> Create(HttpClient admin, string name, int[]? included = null)
    {
        var res = await admin.PostAsJsonAsync("/api/v1/services", new ServiceUpsertRequest(name, null, 20m, 30, true, included));
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await res.Content.ReadFromJsonAsync<ServiceDto>())!;
    }

    private static string Name(string p) => $"{p} {Guid.NewGuid():N}"[..16];

    [Fact]
    public async Task A_combination_lists_what_it_contains_and_the_list_can_be_changed()
    {
        var admin = await Admin();
        var a = await Create(admin, Name("A"));
        var b = await Create(admin, Name("B"));
        var combo = await Create(admin, Name("C"), [a.Id, b.Id]);
        combo.IncludedServiceIds.Should().BeEquivalentTo(new[] { a.Id, b.Id });

        var put = await admin.PutAsJsonAsync($"/api/v1/services/{combo.Id}", new ServiceUpsertRequest(combo.Name, null, 20m, 30, true, [a.Id]));
        (await put.Content.ReadFromJsonAsync<ServiceDto>())!.IncludedServiceIds.Should().Equal(a.Id);

        var untouched = await admin.PutAsJsonAsync($"/api/v1/services/{combo.Id}", new ServiceUpsertRequest(combo.Name, null, 25m, 30));
        (await untouched.Content.ReadFromJsonAsync<ServiceDto>())!.IncludedServiceIds.Should().Equal([a.Id], "a request without the list leaves it alone");
        (await admin.GetFromJsonAsync<ServiceDto>($"/api/v1/services/{combo.Id}"))!.IncludedServiceIds.Should().Equal(a.Id);
    }

    [Fact]
    public async Task A_service_cannot_contain_itself_a_missing_service_or_a_loop()
    {
        var admin = await Admin();
        var a = await Create(admin, Name("A"));
        var combo = await Create(admin, Name("C"), [a.Id]);

        (await admin.PutAsJsonAsync($"/api/v1/services/{a.Id}", new ServiceUpsertRequest(a.Name, null, 20m, 30, true, [a.Id])))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var loop = await admin.PutAsJsonAsync($"/api/v1/services/{a.Id}", new ServiceUpsertRequest(a.Name, null, 20m, 30, true, [combo.Id]));
        loop.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await loop.Content.ReadAsStringAsync()).Should().Contain("krug");
        (await admin.PutAsJsonAsync($"/api/v1/services/{a.Id}", new ServiceUpsertRequest(a.Name, null, 20m, 30, true, [999999])))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Booking_a_combination_together_with_something_it_contains_is_refused_with_the_reason()
    {
        var admin = await Admin();
        var kerim = (await api.CreateClient().LoginOk("kerim@ottoman.local", ApiFixture.DemoPassword)).User.Id;
        var a = await Create(admin, Name("Sis"));
        var b = await Create(admin, Name("Bra"));
        var combo = await Create(admin, Name("Kom"), [a.Id]);
        var current = (await admin.GetFromJsonAsync<EmployeeDto>($"/api/v1/employees/{kerim}"))!.ServiceIds;
        await admin.PutAsJsonAsync($"/api/v1/employees/{kerim}/services", new SetEmployeeServicesRequest([.. current, a.Id, b.Id, combo.Id]));

        var (_, auth) = await api.CreateClient().NewClient();
        var client = api.CreateClient().As(auth);
        // Nothing is booked here, so no shared test day is used up: the refusal comes before any time is looked at.
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        DateTime At(int hour) => LocalTime.ToUtc(day, new TimeOnly(hour, 0), Zone);
        string Slots(params int[] ids) =>
            $"/api/v1/employees/{kerim}/availability?date={day:yyyy-MM-dd}&" + string.Join('&', ids.Select(i => $"serviceIds={i}"));

        var both = await client.PostAsJsonAsync("/api/v1/reservations", new CreateReservationRequest(kerim, [combo.Id, a.Id], At(10), null));
        both.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await both.Content.ReadAsStringAsync()).Should().Contain("već uključuje");

        (await client.GetAsync(Slots(combo.Id, a.Id))).StatusCode.Should().Be(HttpStatusCode.BadRequest, "the client is told before choosing a time");
        (await client.GetAsync(Slots(combo.Id, b.Id))).StatusCode.Should().Be(HttpStatusCode.OK, "a combination with something it does not contain is fine");
        (await client.GetAsync(Slots(a.Id))).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
