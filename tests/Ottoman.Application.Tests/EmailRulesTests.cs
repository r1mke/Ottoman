using FluentAssertions;
using Ottoman.Application.Auth;
using Ottoman.Domain;

namespace Ottoman.Application.Tests;

/// <summary>The same cases as validators_test.dart in ottoman_core, so the apps and the server agree on an address.</summary>
public class EmailRulesTests
{
    [Theory]
    [InlineData("ana@x.ba")]
    [InlineData("ana.anic+salon@mail.fit.ba")]
    [InlineData("A_B-9@sub.example.com")]
    [InlineData("  ana@x.ba  ")]
    [InlineData("kerim@ottoman.local")]
    public void Ordinary_addresses_pass(string email) => EmailRules.IsValid(email).Should().BeTrue();

    [Theory]
    [InlineData("ana")]
    [InlineData("ana@")]
    [InlineData("@x.ba")]
    [InlineData("ana@x")]
    [InlineData("ana x@y.ba")]
    [InlineData("ana@@x.ba")]
    [InlineData("ana@x..ba")]
    [InlineData("ana@x.b")]
    [InlineData("")]
    public void What_is_not_an_address_fails(string email) => EmailRules.IsValid(email).Should().BeFalse();

    [Fact]
    public void An_address_longer_than_the_limit_fails()
    {
        var max = new string('a', FieldLimits.Email - "@x.ba".Length) + "@x.ba";
        EmailRules.IsValid(max).Should().BeTrue();
        EmailRules.IsValid("a" + max).Should().BeFalse();
    }

    [Fact]
    public void Registration_and_a_new_barber_use_the_rule_with_the_apps_message()
    {
        var register = new RegisterRequestValidator().Validate(new RegisterRequest("Ana", "Anić", "ana@x", "061 123 456", "Str0ng_Pass!", Address: "Testna 1", CityId: 1));
        register.Errors.Should().ContainSingle(e => e.ErrorMessage == EmailRules.Message);

        var forgot = new ForgotPasswordRequestValidator().Validate(new ForgotPasswordRequest("ana@x"));
        forgot.Errors.Should().ContainSingle(e => e.ErrorMessage == EmailRules.Message);

        new RegisterRequestValidator().Validate(new RegisterRequest("Ana", "Anić", " ana@x.ba ", "061 123 456", "Str0ng_Pass!", Address: "Testna 1", CityId: 1))
            .IsValid.Should().BeTrue();
    }
}
