using FluentAssertions;
using Ottoman.Application.Auth;

namespace Ottoman.Application.Tests;

public class EmailChangeCodesTests
{
    private static readonly DateTime Now = new(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_code_has_six_digits_and_only_digits_are_accepted()
    {
        for (var i = 0; i < 200; i++) EmailChangeCodes.NewCode().Should().MatchRegex(@"^\d{6}$");
        EmailChangeCodes.LooksLikeCode("012345").Should().BeTrue();
        foreach (var bad in new[] { null, "", "12345", "1234567", "12 456", "abcdef", "12345a" })
            EmailChangeCodes.LooksLikeCode(bad).Should().BeFalse(bad);
    }

    [Fact]
    public void The_right_code_for_the_right_address_is_accepted_for_five_minutes()
    {
        var state = EmailChangeCodes.Issue("u1", "nova@x.ba", "123456", Now);
        state.Hash.Should().NotContain("123456");
        EmailChangeCodes.Check(state, "u1", "nova@x.ba", "123456", Now.AddMinutes(4)).Should().Be(EmailChangeCodes.Verdict.Accepted);
        EmailChangeCodes.Check(state, "u1", "NOVA@x.ba", "123456", Now).Should().Be(EmailChangeCodes.Verdict.Accepted);
        EmailChangeCodes.Check(state, "u1", "nova@x.ba", "123456", Now.AddMinutes(5)).Should().Be(EmailChangeCodes.Verdict.Expired);
    }

    [Fact]
    public void A_wrong_code_another_address_another_account_or_spent_attempts_are_refused()
    {
        var state = EmailChangeCodes.Issue("u1", "nova@x.ba", "123456", Now);
        EmailChangeCodes.Check(state, "u1", "nova@x.ba", "654321", Now).Should().Be(EmailChangeCodes.Verdict.Wrong);
        EmailChangeCodes.Check(state, "u1", "druga@x.ba", "123456", Now).Should().Be(EmailChangeCodes.Verdict.OtherAddress);
        EmailChangeCodes.Check(state, "u2", "nova@x.ba", "123456", Now).Should().Be(EmailChangeCodes.Verdict.Wrong);
        var spent = state with { Attempts = EmailChangeCodes.MaxAttempts };
        EmailChangeCodes.Check(spent, "u1", "nova@x.ba", "123456", Now).Should().Be(EmailChangeCodes.Verdict.TooManyTries);
        EmailChangeCodes.Exhausted(state with { Attempts = EmailChangeCodes.MaxAttempts }).Should().BeTrue();
        EmailChangeCodes.Exhausted(state with { Attempts = 4 }).Should().BeFalse();
    }

    [Fact]
    public void The_stored_state_survives_a_round_trip_and_garbage_is_not_a_state()
    {
        var state = EmailChangeCodes.Issue("u1", "nova@x.ba", "123456", Now);
        EmailChangeCodes.State.Parse(state.ToJson()).Should().Be(state);
        EmailChangeCodes.State.Parse("not json").Should().BeNull();
        EmailChangeCodes.State.Parse(null).Should().BeNull();
    }
}
