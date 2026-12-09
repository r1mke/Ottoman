using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Ottoman.Application.Employees;

namespace Ottoman.Api.IntegrationTests;

[Collection("api")]
public class EmployeeEmailTests(ApiFixture api)
{
    private const string Password = "Emp_Pass123!";

    private async Task<HttpClient> Admin() =>
        api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

    private static async Task<(EmployeeDto Barber, string Email)> NewBarber(HttpClient admin)
    {
        var email = TestClient.UniqueEmail();
        var created = await admin.PostAsJsonAsync("/api/v1/employees",
            new CreateEmployeeRequest("Selma", "Brijač", email, "061 123 456", Password, "Barber", null, null, "Female", Address: "Testna 1", CityId: 1));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        return ((await created.Content.ReadFromJsonAsync<EmployeeDto>())!, email);
    }

    private static UpdateEmployeeRequest Update(string? email) =>
        new("Selma", "Brijač", null, "Barber", null, true, Email: email);

    [Fact]
    public async Task The_admin_changes_the_address_and_the_barber_signs_in_with_the_new_one()
    {
        var admin = await Admin();
        var (barber, old) = await NewBarber(admin);
        var next = TestClient.UniqueEmail();

        var res = await admin.PutAsJsonAsync($"/api/v1/employees/{barber.Id}", Update(next));

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await res.Content.ReadFromJsonAsync<EmployeeDto>())!.Email.Should().BeEquivalentTo(next);
        await api.CreateClient().LoginOk(next, Password);
        (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { email = old, password = Password }))
            .IsSuccessStatusCode.Should().BeFalse();
    }

    [Fact]
    public async Task An_absent_address_stays_and_a_taken_or_invalid_one_is_refused()
    {
        var admin = await Admin();
        var (barber, email) = await NewBarber(admin);
        var (_, taken) = await NewBarber(admin);
        var url = $"/api/v1/employees/{barber.Id}";

        (await admin.PutAsJsonAsync(url, Update(null))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PutAsJsonAsync(url, Update(taken))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.PutAsJsonAsync(url, Update("nije-email"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await admin.GetFromJsonAsync<EmployeeDto>(url))!.Email.Should().BeEquivalentTo(email);
    }

    [Fact]
    public async Task A_barber_cannot_change_an_address_through_the_admin_route()
    {
        var admin = await Admin();
        var (barber, email) = await NewBarber(admin);
        var http = api.CreateClient().As(await api.CreateClient().LoginOk(email, Password));

        (await http.PutAsJsonAsync($"/api/v1/employees/{barber.Id}", Update(TestClient.UniqueEmail())))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
