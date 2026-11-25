using FluentAssertions;
using Ottoman.Application.Settings;

namespace Ottoman.Application.Tests;

/// <summary>The salon phone has one rule whichever endpoint saves it: /settings agrees with /salon and the apps.</summary>
public class SettingsPhoneTests
{
    private static UpdateSalonSettingsRequest With(string? phone) =>
        new("Ottoman", null, phone, "Europe/Sarajevo", "BAM", 15, 30, 120, 5);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("061 123 456")]
    [InlineData("+387 33 123 456")]
    public void A_bosnian_number_or_none_is_accepted(string? phone) =>
        new UpdateSalonSettingsRequestValidator().Validate(With(phone)).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("12345")]
    [InlineData("nije broj")]
    [InlineData("+1 555 123 4567")]
    public void Anything_else_is_refused_with_the_phone_message(string phone) =>
        new UpdateSalonSettingsRequestValidator().Validate(With(phone)).Errors
            .Should().Contain(e => e.ErrorMessage.StartsWith("Unesite ispravan broj telefona"));
}
