using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ottoman.Application.Auth;
using Ottoman.Application.Notifications;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Api.IntegrationTests;

[Collection("api")]
public class ChangeEmailTests(ApiFixture api)
{
    private const string Url = "/api/v1/me/change-email";
    private const string ConfirmUrl = "/api/v1/me/confirm-email";

    private async Task<(HttpClient Http, string Email, string Id)> NewClient()
    {
        var email = TestClient.UniqueEmail("mail");
        (await api.CreateClient().Register(email)).IsSuccessStatusCode.Should().BeTrue();
        var auth = await api.CreateClient().LoginOk(email, TestClient.StrongPassword);
        return (api.CreateClient().As(auth), email, auth.User.Id);
    }

    private async Task<List<string>> Events(string type, string userId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OttomanDbContext>();
        return await db.Set<Ottoman.Domain.Entities.OutboxMessage>().AsNoTracking()
            .Where(o => o.Type == type && o.PayloadJson.Contains(userId)).Select(o => o.PayloadJson).ToListAsync();
    }

    private string CodeOf(string payloadJson)
    {
        using var scope = api.Services.CreateScope();
        var vault = scope.ServiceProvider.GetRequiredService<IResetTokenVault>();
        var sealedToken = System.Text.Json.JsonDocument.Parse(payloadJson).RootElement.GetProperty("SealedToken").GetString()!;
        return vault.Open(sealedToken)!;
    }

    [Fact]
    public async Task The_address_changes_only_with_the_code_from_the_new_address_and_both_addresses_are_told()
    {
        var (http, old, id) = await NewClient();
        var next = TestClient.UniqueEmail("novi");

        (await http.PostAsJsonAsync(Url, new ChangeEmailRequest(next, TestClient.StrongPassword)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Asking changes nothing: the old address still signs in, and only a code to the new address is queued.
        (await http.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(old);
        (await Events("EmailChanged", id)).Should().BeEmpty();
        var code = CodeOf((await Events("EmailChangeRequested", id)).Single());
        code.Should().MatchRegex(@"^\d{6}$", "a short code is easier to type than a long link");

        // A wrong code, or the right code for a different address, does nothing.
        (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, WrongCode(code))))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(TestClient.UniqueEmail("drugi"), code)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await http.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(old);

        (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, code)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await http.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(next);
        (await api.CreateClient().LoginOk(next, TestClient.StrongPassword)).User.Id.Should().Be(id);
        (await api.CreateClient().Login(old, TestClient.StrongPassword)).IsSuccessStatusCode.Should().BeFalse();
        (await Events("EmailChanged", id)).Single().ToLowerInvariant().Should()
            .Contain(old.ToLowerInvariant()).And.Contain(next.ToLowerInvariant());

        // The code works once.
        (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, code)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static string WrongCode(string code) => code == "000000" ? "000001" : "000000";

    private async Task SetStoredState(string userId, Func<EmailChangeCodes.State, EmailChangeCodes.State> change)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OttomanDbContext>();
        var row = await db.UserTokens.SingleAsync(t => t.UserId == userId && t.Name == "EmailChange");
        row.Value = change(EmailChangeCodes.State.Parse(row.Value)!).ToJson();
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task The_code_expires_after_five_minutes()
    {
        var (http, old, id) = await NewClient();
        var next = TestClient.UniqueEmail("istekao");
        (await http.PostAsJsonAsync(Url, new ChangeEmailRequest(next, TestClient.StrongPassword))).EnsureSuccessStatusCode();
        var code = CodeOf((await Events("EmailChangeRequested", id)).Single());

        await SetStoredState(id, s => s with { ExpiresUtc = DateTime.UtcNow.AddSeconds(-1) });

        (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, code))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await http.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(old);
    }

    [Fact]
    public async Task Five_wrong_guesses_spend_the_code_even_for_the_right_one()
    {
        var (http, old, id) = await NewClient();
        var next = TestClient.UniqueEmail("pogadjanje");
        (await http.PostAsJsonAsync(Url, new ChangeEmailRequest(next, TestClient.StrongPassword))).EnsureSuccessStatusCode();
        var code = CodeOf((await Events("EmailChangeRequested", id)).Single());

        for (var i = 0; i < EmailChangeCodes.MaxAttempts; i++)
            (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, WrongCode(code)))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, code))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await http.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(old);
    }

    [Fact]
    public async Task A_new_request_replaces_the_earlier_code_and_a_code_must_have_six_digits()
    {
        var (http, _, id) = await NewClient();
        var next = TestClient.UniqueEmail("zamjena");
        (await http.PostAsJsonAsync(Url, new ChangeEmailRequest(next, TestClient.StrongPassword))).EnsureSuccessStatusCode();
        var first = CodeOf((await Events("EmailChangeRequested", id)).Single());
        (await http.PostAsJsonAsync(Url, new ChangeEmailRequest(next, TestClient.StrongPassword))).EnsureSuccessStatusCode();
        var codes = (await Events("EmailChangeRequested", id)).Select(CodeOf).ToList();
        var second = codes.Single(c => c != first || codes.Count == 1);

        (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, "12345"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, "abcdef"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        if (second != first)
            (await http.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, first))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Somebody_else_cannot_confirm_with_a_code_that_was_not_meant_for_them()
    {
        var (http, _, id) = await NewClient();
        var (other, otherEmail, _) = await NewClient();
        var next = TestClient.UniqueEmail("tudji");

        (await http.PostAsJsonAsync(Url, new ChangeEmailRequest(next, TestClient.StrongPassword))).EnsureSuccessStatusCode();
        var code = CodeOf((await Events("EmailChangeRequested", id)).Single());

        (await other.PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, code))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await other.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(otherEmail);
        (await api.CreateClient().PostAsJsonAsync(ConfirmUrl, new ConfirmEmailChangeRequest(next, code)))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_wrong_password_a_taken_or_the_same_address_change_nothing()
    {
        var (http, mine, id) = await NewClient();
        var (_, theirs, _) = await NewClient();

        foreach (var request in new[]
                 {
                     new ChangeEmailRequest(TestClient.UniqueEmail("x"), "Wrong_Pass9!"),
                     new ChangeEmailRequest(theirs, TestClient.StrongPassword),
                     new ChangeEmailRequest(mine, TestClient.StrongPassword),
                     new ChangeEmailRequest("nije-adresa", TestClient.StrongPassword),
                 })
            (await http.PostAsJsonAsync(Url, request)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await http.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(mine);
        (await Events("EmailChanged", id)).Should().BeEmpty();
        (await Events("EmailChangeRequested", id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Staff_cannot_use_it_and_nobody_signed_out_can()
    {
        var admin = api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));
        var request = new ChangeEmailRequest(TestClient.UniqueEmail("staff"), ApiFixture.AdminPassword);

        (await admin.PostAsJsonAsync(Url, request)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await api.CreateClient().PostAsJsonAsync(Url, request)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Changing_the_password_queues_a_notice()
    {
        var (http, _, id) = await NewClient();

        (await http.PostAsJsonAsync("/api/v1/me/change-password",
            new ChangePasswordRequest(TestClient.StrongPassword, "Druga_Lozinka1!"))).EnsureSuccessStatusCode();

        (await Events("PasswordChanged", id)).Single().Should().Contain("Self");
    }
}
