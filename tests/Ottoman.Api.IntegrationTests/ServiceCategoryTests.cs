using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Ottoman.Application.Catalog;
using Ottoman.Application.Employees;
using Ottoman.Application.Reservations;
using Ottoman.Domain.Scheduling;

namespace Ottoman.Api.IntegrationTests;

[Collection("api")]
public class ServiceCategoryTests(ApiFixture api)
{
    private const string Url = "/api/v1/service-categories";
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Sarajevo");

    private async Task<HttpClient> Admin() =>
        api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

    private static string Name(string p) => $"{p} {Guid.NewGuid():N}"[..16];

    private static async Task<ReferenceDto> Category(HttpClient admin, string name)
    {
        var res = await admin.PostAsJsonAsync(Url, new ReferenceRequest(name));
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await res.Content.ReadFromJsonAsync<ReferenceDto>())!;
    }

    private static async Task<ServiceDto> Service(HttpClient admin, params int[] categories)
    {
        var res = await admin.PostAsJsonAsync("/api/v1/services",
            new ServiceUpsertRequest(Name("Usl"), null, 20m, 30, true, categories));
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await res.Content.ReadFromJsonAsync<ServiceDto>())!;
    }

    [Fact]
    public async Task The_admin_manages_categories_and_one_in_use_cannot_be_deleted()
    {
        var admin = await Admin();
        var hair = await Category(admin, Name("Kosa"));
        var spare = await Category(admin, Name("Visak"));

        (await admin.PostAsJsonAsync(Url, new ReferenceRequest(hair.Name))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.PostAsJsonAsync(Url, new ReferenceRequest("  "))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PutAsJsonAsync($"{Url}/{spare.Id}", new ReferenceRequest(hair.Name)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        var service = await Service(admin, hair.Id);
        service.CategoryIds.Should().Equal(hair.Id);
        (await admin.GetFromJsonAsync<List<ReferenceDto>>(Url))!.Single(c => c.Id == hair.Id).InUse.Should().Be(1);
        (await admin.DeleteAsync($"{Url}/{hair.Id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.DeleteAsync($"{Url}/{spare.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.DeleteAsync($"{Url}/{spare.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A request without the list leaves the categories alone; an unknown one is refused.
        var same = await admin.PutAsJsonAsync($"/api/v1/services/{service.Id}", new ServiceUpsertRequest(service.Name, null, 25m, 30));
        (await same.Content.ReadFromJsonAsync<ServiceDto>())!.CategoryIds.Should().Equal(hair.Id);
        (await admin.PutAsJsonAsync($"/api/v1/services/{service.Id}",
            new ServiceUpsertRequest(service.Name, null, 25m, 30, true, [999999]))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var cleared = await admin.PutAsJsonAsync($"/api/v1/services/{service.Id}",
            new ServiceUpsertRequest(service.Name, null, 25m, 30, true, []));
        (await cleared.Content.ReadFromJsonAsync<ServiceDto>())!.CategoryIds.Should().BeEmpty();

        var client = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task One_appointment_takes_at_most_one_service_of_each_category()
    {
        var admin = await Admin();
        var hair = await Category(admin, Name("Sisanje"));
        var beard = await Category(admin, Name("Brada"));
        var cut = await Service(admin, hair.Id);
        var longHair = await Service(admin, hair.Id);
        var combo = await Service(admin, hair.Id, beard.Id);
        var trim = await Service(admin, beard.Id);
        var kerim = (await api.CreateClient().LoginOk("kerim@ottoman.local", ApiFixture.DemoPassword)).User.Id;
        var current = (await admin.GetFromJsonAsync<EmployeeDto>($"/api/v1/employees/{kerim}"))!.ServiceIds;
        (await admin.PutAsJsonAsync($"/api/v1/employees/{kerim}/services",
            new SetEmployeeServicesRequest([.. current, cut.Id, longHair.Id, combo.Id, trim.Id]))).EnsureSuccessStatusCode();

        var client = api.CreateClient().As((await api.CreateClient().NewClient()).Auth);
        // Nothing is booked here, so no shared test day is used up: the refusal comes before any time is looked at.
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        string Slots(params int[] ids) =>
            $"/api/v1/employees/{kerim}/availability?date={day:yyyy-MM-dd}&" + string.Join('&', ids.Select(i => $"serviceIds={i}"));

        var both = await client.PostAsJsonAsync("/api/v1/reservations",
            new CreateReservationRequest(kerim, [cut.Id, longHair.Id], LocalTime.ToUtc(day, new TimeOnly(10, 0), Zone), null));
        both.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await both.Content.ReadAsStringAsync()).Should().Contain("iste kategorije");

        foreach (var refused in new[] { Slots(longHair.Id, combo.Id), Slots(trim.Id, combo.Id) })
            (await client.GetAsync(refused)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetAsync(Slots(longHair.Id, trim.Id))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync(Slots(combo.Id))).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
