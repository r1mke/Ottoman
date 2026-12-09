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
            phone = "061 123 456",
            address = "Testna 1",
            cityId = 1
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
            phone = "061 123 456",
            address = "Testna 1",
            cityId = 1
        });
        res.StatusCode.Should().Be(HttpStatusCode.Accepted);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OttomanDbContext>();
        var payload = await db.OutboxMessages.AsNoTracking()
            .Where(m => m.Type == "UserRegistered" && m.PayloadJson.Contains(email))
            .Select(m => m.PayloadJson).SingleAsync();

        JsonDocument.Parse(payload).RootElement.GetProperty("FullName").GetString().Should().Be("Amar Hodžić");
    }

    // C2-BUG-01: a reset lifts the lock-out that wrong guesses caused
    [Fact]
    public async Task A_password_reset_lifts_the_lockout_so_the_new_password_works_at_once()
    {
        var c = api.CreateClient();
        var (email, _) = await c.NewClient();
        for (var i = 0; i < 5; i++) await c.Login(email, "Wrong_Pass9!");
        (await c.Login(email, TestClient.StrongPassword)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the account is locked");

        await c.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        string token;
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OttomanDbContext>();
            var msg = await db.OutboxMessages.Where(m => m.Type == "PasswordResetRequested" && m.PayloadJson.Contains(email))
                .OrderByDescending(m => m.Id).FirstAsync();
            var sealedToken = JsonDocument.Parse(msg.PayloadJson).RootElement.GetProperty("SealedToken").GetString()!;
            token = scope.ServiceProvider.GetRequiredService<Ottoman.Application.Notifications.IResetTokenVault>().Open(sealedToken)!;
        }

        const string fresh = "Brand_New_Pass1!";
        (await c.PostAsJsonAsync("/api/v1/auth/reset-password", new { email, token, newPassword = fresh })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await c.Login(email, fresh)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
