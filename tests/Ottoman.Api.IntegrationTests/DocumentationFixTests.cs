using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Api.IntegrationTests;

/// <summary>Regression tests for what was found while documenting the behaviour (harness/PROGRESS.md, "Pronađeno i ispravljeno").</summary>
[Collection("api")]
public class DocumentationFixTests(ApiFixture api)
{
    // C1-BUG-01: first and last name are one line of visible text
    [Theory]
    [InlineData("Am\nar")]
    [InlineData("Am\tar")]
    [InlineData("​​")]
    public async Task A_name_with_a_line_break_a_tab_or_only_invisible_characters_is_refused_on_registration(string name)
    {
        var res = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            firstName = name,
            lastName = "Hodžić",
            email = TestClient.UniqueEmail("nm"),
            password = TestClient.StrongPassword,
        });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // C1-BUG-02: the greeting of the welcome message is built from trimmed names
    [Fact]
    public async Task The_welcome_event_carries_the_full_name_with_one_space_even_when_the_names_were_padded()
    {
        var email = TestClient.UniqueEmail("pad");
        var res = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            firstName = "  Amar ",
            lastName = "Hodžić  ",
            email,
            password = TestClient.StrongPassword,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Accepted);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OttomanDbContext>();
        var payload = await db.OutboxMessages.AsNoTracking()
            .Where(m => m.Type == "UserRegistered" && m.PayloadJson.Contains(email))
            .Select(m => m.PayloadJson).SingleAsync();

        JsonDocument.Parse(payload).RootElement.GetProperty("FullName").GetString().Should().Be("Amar Hodžić");
    }
}
