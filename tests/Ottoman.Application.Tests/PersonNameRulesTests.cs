using FluentAssertions;
using Ottoman.Application.Auth;
using Ottoman.Application.Employees;

namespace Ottoman.Application.Tests;

public class PersonNameRulesTests
{
    private static RegisterRequest Register(string first, string last) =>
        new(first, last, "ana@example.ba", null, "Str0ng_Pass!");

    [Theory]
    [InlineData("Am\nar")]
    [InlineData("Am\rar")]
    [InlineData("Am\tar")]
    [InlineData("   ")]
    [InlineData("​​")] // only zero-width marks: nothing a person can see
    [InlineData("")]
    public void A_name_that_is_not_one_line_of_visible_text_is_refused(string name)
    {
        new RegisterRequestValidator().Validate(Register(name, "Hodžić")).IsValid.Should().BeFalse();
        new RegisterRequestValidator().Validate(Register("Amar", name)).IsValid.Should().BeFalse();
        new UpdateProfileRequestValidator().Validate(new UpdateProfileRequest(name, "Hodžić", null)).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("Amar")]
    [InlineData("Ana Marija")]
    [InlineData("Đorđe")]
    [InlineData("O'Brien-Šaćić")]
    public void An_ordinary_name_is_accepted(string name) =>
        new RegisterRequestValidator().Validate(Register(name, name)).IsValid.Should().BeTrue();

    [Fact]
    public void The_message_names_the_field_and_the_rule()
    {
        var result = new RegisterRequestValidator().Validate(Register("Am\nar", "Hodžić"));
        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Ime ne smije sadržavati novi red ni tabulator.");
    }
}
