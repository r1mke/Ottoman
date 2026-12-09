using FluentAssertions;
using Ottoman.Application.Notifications;
using Ottoman.Contracts;
using Ottoman.Domain;

namespace Ottoman.Application.Tests;

public class MessageComposerTests
{
    private static readonly Party Client = new("c1", "Ana Anić", "ana@x.ba");
    private static readonly Party Barber = new("e1", "Kerim Begić", "kerim@x.ba");
    private static readonly ReservationFacts Res = new(7, Client, Barber, "07.01.2030. u 10:00", "Šišanje, Brada", 40m);
    private static readonly OrderFacts Order = new(9, Client, 22.5m, "2× Vosak", "08.11.2026.");

    [Fact]
    public void A_new_reservation_tells_both_the_client_and_the_barber()
    {
        var m = MessageComposer.ReservationCreated(Res);
        m.Select(x => x.UserId).Should().BeEquivalentTo("c1", "e1");
        m.Single(x => x.UserId == "c1").Body.Should().Contain("07.01.2030. u 10:00").And.Contain("Kerim Begić").And.Contain("40.00 KM");
        m.Single(x => x.UserId == "e1").Body.Should().Contain("Ana Anić");
    }

    [Fact]
    public void A_booking_that_waits_for_the_salon_says_so_to_both()
    {
        var m = MessageComposer.ReservationCreated(Res, confirmed: false);
        m.Single(x => x.UserId == "c1").Title.Should().Be("Zahtjev za termin primljen");
        m.Single(x => x.UserId == "c1").Body.Should().Contain("čeka potvrdu");
        m.Single(x => x.UserId == "e1").Body.Should().Contain("Potvrdite");
    }

    [Fact]
    public void A_client_who_moved_their_own_booking_is_not_told_the_salon_moved_it()
    {
        var m = MessageComposer.ReservationRescheduled(Res, "06.01.2030. u 10:00", "Client", awaitsConfirmation: true);
        m.Single(x => x.UserId == "c1").Body.Should().StartWith("Promijenili ste termin").And.Contain("čeka potvrdu");
        m.Single(x => x.UserId == "e1").Body.Should().Contain("Ana Anić").And.Contain("Potvrdite");

        var bySalon = MessageComposer.ReservationRescheduled(Res, "06.01.2030. u 10:00");
        bySalon.Single(x => x.UserId == "c1").Body.Should().StartWith("Vaš termin je pomjeren");
    }

    [Fact]
    public void A_confirmation_and_a_decline_go_to_the_client_with_the_reason()
    {
        MessageComposer.ReservationConfirmed(Res).Single().UserId.Should().Be("c1");
        var declined = MessageComposer.ReservationDeclined(Res, "frizer je na godišnjem").Single();
        declined.UserId.Should().Be("c1");
        declined.Title.Should().Be("Termin nije prihvaćen");
        declined.Body.Should().Contain("frizer je na godišnjem");
    }

    [Fact]
    public void What_the_admin_decides_reaches_the_barber_too()
    {
        MessageComposer.ReservationConfirmed(Res, "Admin").Select(x => x.UserId).Should().BeEquivalentTo("c1", "e1");
        MessageComposer.ReservationDeclined(Res, "zatvoreno", "Admin").Select(x => x.UserId).Should().BeEquivalentTo("c1", "e1");
    }

    [Fact]
    public void A_blocked_client_is_not_addressed_in_the_message_to_the_barber()
    {
        var m = MessageComposer.ReservationCancelled(Res, "Admin", MessageComposer.BlockedClientReason);
        m.Single(x => x.UserId == "e1").Body.Should().Contain("nalog klijenta je blokiran").And.NotContain("Vaš nalog");
        m.Single(x => x.UserId == "c1").Body.Should().Contain("Vaš nalog je blokiran");
    }

    [Fact]
    public void A_finished_or_missed_visit_and_a_handed_over_order_are_announced_to_the_client()
    {
        MessageComposer.ReservationClosed(Res, noShow: false).Single().Title.Should().Be("Hvala na posjeti");
        MessageComposer.ReservationClosed(Res, noShow: true).Single().Title.Should().Be("Propušten termin");
        MessageComposer.OrderFulfilled(Order).Single().Title.Should().Be("Narudžba preuzeta");
        MessageComposer.OrderFulfilled(Order with { DeliverTo = "Titova 1, Mostar" }).Single().Body.Should().Contain("Titova 1, Mostar");
    }

    [Fact]
    public void When_the_client_cancels_the_barber_is_told_and_the_client_gets_no_email()
    {
        var m = MessageComposer.ReservationCancelled(Res, "Client", null);
        m.Single(x => x.UserId == "e1").SendEmail.Should().BeTrue();
        m.Single(x => x.UserId == "c1").SendEmail.Should().BeFalse("they just did it themselves");
    }

    [Fact]
    public void When_the_salon_cancels_the_client_is_told_with_the_reason()
    {
        var m = MessageComposer.ReservationCancelled(Res, "Admin", "frizer je bolestan");
        m.Single(x => x.UserId == "c1").Body.Should().Contain("frizer je bolestan");
        m.Select(x => x.UserId).Should().BeEquivalentTo("c1", "e1");
    }

    [Fact]
    public void When_the_barber_cancels_only_the_client_is_told()
    {
        MessageComposer.ReservationCancelled(Res, "Employee", null).Select(x => x.UserId).Should().BeEquivalentTo("c1");
    }

    [Fact]
    public void Reschedule_mentions_old_and_new_time()
    {
        var m = MessageComposer.ReservationRescheduled(Res, "06.01.2030. u 09:00");
        m.Should().OnlyContain(x => x.Body.Contains("06.01.2030. u 09:00") && x.Body.Contains("07.01.2030. u 10:00"));
    }

    [Fact]
    public void A_changed_address_is_told_to_the_old_and_the_new_one_and_a_changed_password_to_the_owner()
    {
        var m = MessageComposer.EmailWasChanged(new EmailChanged("c1", "Ana Anić", "stara@x.ba", "nova@x.ba"));
        m.Single(x => x.Email == "stara@x.ba").Body.Should().Contain("nova@x.ba");
        m.Single(x => x.UserId == "c1").InApp.Should().BeFalse();

        var password = MessageComposer.PasswordWasChanged(new PasswordChanged("c1", "Ana Anić", "Admin")).Single();
        password.UserId.Should().Be("c1");
        password.Body.Should().Contain("Administrator");
    }

    [Fact]
    public void Another_barber_is_named_to_the_client_and_both_barbers_are_told()
    {
        var previous = new Party("e0", "Tarik Mujkić", "tarik@x.ba");

        var m = MessageComposer.ReservationRescheduled(Res, Res.LocalStart, previousBarber: previous);

        m.Select(x => x.UserId).Should().BeEquivalentTo("c1", "e1", "e0");
        m.Single(x => x.UserId == "c1").Body.Should().Contain("ostaje u isto vrijeme")
            .And.Contain("Tarik Mujkić").And.Contain("Kerim Begić").And.NotContain("pomjeren");
        m.Single(x => x.UserId == "e1").Body.Should().Contain("Preuzimate").And.Contain("Ana Anić");
        m.Single(x => x.UserId == "e0").Body.Should().Contain("prebačen").And.Contain("Kerim Begić");

        MessageComposer.ReservationRescheduled(Res, "06.01.2030. u 09:00", previousBarber: previous)
            .Single(x => x.UserId == "c1").Body.Should().Contain("pomjeren s 06.01.2030. u 09:00");
    }

    [Fact]
    public void Time_off_over_a_booking_cancels_it_and_asks_the_client_to_book_again()
    {
        var m = MessageComposer.ReservationCancelledByTimeOff(Res);
        var client = m.Single(x => x.UserId == "c1");
        client.Kind.Should().Be("ReservationCancelled");
        client.Body.Should().Contain("07.01.2030. u 10:00").And.Contain(Barber.Name)
            .And.Contain("otkazan").And.Contain("rezervirate novi termin");
        m.Single(x => x.UserId == "e1").Body.Should().Contain("zbog vašeg odsustva");
    }

    [Fact]
    public void A_client_who_picks_another_barber_is_not_told_the_salon_did_it()
    {
        var previous = new Party("e0", "Tarik Mujkić", "tarik@x.ba");
        var m = MessageComposer.ReservationRescheduled(Res, "06.01.2030. u 09:00", "Client", false, previous);

        m.Select(x => x.UserId).Should().BeEquivalentTo("c1", "e1", "e0");
        m.Single(x => x.UserId == "c1").Body.Should().Contain("Promijenili ste").And.Contain("Kerim Begić").And.NotContain("umjesto");
        m.Single(x => x.UserId == "e1").Body.Should().Contain("Ana Anić");
        m.Single(x => x.UserId == "e0").Body.Should().Contain("Ana Anić").And.Contain("drugog frizera");
    }

    [Fact]
    public void The_email_change_code_goes_only_to_the_new_address_and_never_into_the_app_inbox()
    {
        var m = MessageComposer.EmailChangeCode(new EmailChangeRequested("c1", "Ana Anić", "nova@x.ba", "sealed"), "KOD-123").Single();
        m.Email.Should().Be("nova@x.ba");
        m.InApp.Should().BeFalse();
        m.Body.Should().Contain("KOD-123").And.Contain("Ana Anić");
    }

    [Theory]
    [InlineData(ReminderKind.Day, "sutra")]
    [InlineData(ReminderKind.Hours, "uskoro")]
    public void Reminders_go_to_the_client_only(ReminderKind kind, string word)
    {
        var m = MessageComposer.Reminder(Res, kind).Single();
        m.UserId.Should().Be("c1");
        m.Title.Should().Contain(word);
        m.Body.Should().Contain("potvrđen termin");
    }

    [Theory]
    [InlineData(ReminderKind.Day)]
    [InlineData(ReminderKind.Hours)]
    public void A_reminder_for_a_booking_that_still_waits_says_it_is_not_confirmed_yet(ReminderKind kind)
    {
        var m = MessageComposer.Reminder(Res, kind, pending: true).Single();
        m.UserId.Should().Be("c1");
        m.Title.Should().Contain("čeka potvrdu");
        m.Body.Should().Contain("još nije potvrđen").And.Contain("07.01.2030. u 10:00").And.Contain("Kerim Begić");
        m.Body.Should().NotContain("Podsjećamo vas na potvrđen");
    }

    [Fact]
    public void A_card_order_asks_to_pay_and_an_on_receipt_order_says_where()
    {
        MessageComposer.OrderPlaced(Order, "Card").First().Body.Should().Contain("čeka plaćanje");
        MessageComposer.OrderPlaced(Order, "OnReceipt").First().Body.Should().Contain("pri preuzimanju");
    }

    [Fact]
    public void A_delivered_order_names_the_address_to_the_client_and_the_salon()
    {
        var delivery = Order with { DeliverTo = "Ferhadija 12, Sarajevo" };
        var placed = MessageComposer.OrderPlaced(delivery, "OnReceipt");
        placed.First().Body.Should().Contain("Ferhadija 12, Sarajevo").And.Contain("pri dostavi");
        placed.Single(m => m.ToAdmins).Body.Should().Contain("Dostava: Ferhadija 12, Sarajevo");
        MessageComposer.OrderPaid(delivery).First().Body.Should().Contain("šaljemo na adresu");
    }

    [Fact]
    public void A_cancelled_order_gives_the_reason_when_the_salon_cancels()
    {
        MessageComposer.OrderCancelled(Order, "Admin", " Proizvod je oštećen. ").Single().Body
            .Should().Contain("Razlog: Proizvod je oštećen.");
        MessageComposer.OrderCancelled(Order, "Admin", null).Single().Body.Should().NotContain("Razlog");
        MessageComposer.OrderCancelled(Order, "Client").Single().Body.Should().NotContain("Razlog");
    }

    [Fact]
    public void No_order_message_shows_the_database_id()
    {
        var all = MessageComposer.OrderPlaced(Order, "Card")
            .Concat(MessageComposer.OrderPlaced(Order, "OnReceipt"))
            .Concat(MessageComposer.OrderPaid(Order))
            .Concat(MessageComposer.OrderCancelled(Order, "Admin", "Razlog"))
            .Concat(MessageComposer.OrderCancelled(Order, "System"));

        foreach (var m in all)
        {
            m.Body.Should().NotContain("#").And.NotContain(" 9 ");
            m.Body.Should().Contain("08.11.2026.");
        }
    }

    [Fact]
    public void New_orders_alert_the_admins_in_app_only()
    {
        var admin = MessageComposer.OrderPlaced(Order, "OnReceipt").Single(x => x.ToAdmins);
        admin.SendEmail.Should().BeFalse();
        admin.InApp.Should().BeTrue();
    }

    [Fact]
    public void Low_stock_goes_to_the_admins_and_sold_out_is_worded_differently()
    {
        var low = MessageComposer.LowStock(new ProductLowStock(1, "Vosak", 2, 5)).Single();
        low.ToAdmins.Should().BeTrue();
        low.Body.Should().Contain("ostalo 2");
        MessageComposer.LowStock(new ProductLowStock(1, "Vosak", 0, 5)).Single().Body.Should().Contain("rasprodan");
    }

    [Fact]
    public void The_existing_account_notice_goes_to_the_address_by_email_only()
    {
        var m = MessageComposer.ExistingAccountAttempt(new RegistrationAttemptedForExistingAccount("ana@x.ba", "Ana")).Single();
        m.Email.Should().Be("ana@x.ba");
        m.InApp.Should().BeFalse();
    }

    [Fact]
    public void The_reset_mail_carries_the_token()
    {
        var m = MessageComposer.PasswordReset(new PasswordResetRequested("c1", "ana@x.ba", "Ana", "sealed-value"), "TOKEN-123").Single();
        m.Body.Should().Contain("TOKEN-123");
        m.InApp.Should().BeFalse("a password token must never sit in an inbox");
    }

    [Theory]
    [InlineData("Frizer je bolestan", "Frizer je bolestan.")]
    [InlineData("Frizer je bolestan.", "Frizer je bolestan.")]
    [InlineData("  Hvala!  ", "Hvala!")]
    [InlineData("Zašto?", "Zašto?")]
    public void A_typed_reason_ends_with_one_full_stop_never_two(string reason, string expected)
    {
        MessageComposer.EndSentence(reason).Should().Be(expected);
        MessageComposer.OrderCancelled(Order, "Admin", reason).Single().Body.Should().Contain($"Razlog: {expected} ").And.NotContain("..");
        MessageComposer.ReservationDeclined(Res, reason).Single().Body.Should().Contain($"Razlog: {expected} ").And.NotContain("..");
    }
}

public class EmailTemplateTests
{
    [Fact]
    public void User_text_is_escaped_so_it_cannot_inject_markup()
    {
        var html = EmailTemplate.Html("<b>Naslov</b>", "Zdravo <script>alert(1)</script> & \"dobro\"");
        html.Should().NotContain("<script>").And.NotContain("<b>Naslov</b>");
        html.Should().Contain("&lt;script&gt;").And.Contain("&lt;b&gt;Naslov&lt;/b&gt;").And.Contain("&amp;");
    }

    [Fact]
    public void Paragraphs_and_line_breaks_are_kept()
    {
        var html = EmailTemplate.Html("T", "Prvi red\nDrugi red\n\nNovi odlomak");
        html.Should().Contain("Prvi red<br>Drugi red");
        html.Split("<p ").Length.Should().Be(3); // two paragraphs
    }
}

public class AnnouncementValidatorTests
{
    private static readonly AnnouncementRequestValidator V = new();

    [Fact]
    public void A_group_announcement_is_valid() =>
        V.Validate(new AnnouncementRequest("Akcija", "Sve šišanje -10%", AnnouncementAudience.Clients)).IsValid.Should().BeTrue();

    [Fact]
    public void A_personal_message_needs_a_target() =>
        V.Validate(new AnnouncementRequest("Pozdrav", "Tekst", AnnouncementAudience.User)).IsValid.Should().BeFalse();

    [Fact]
    public void A_group_message_must_not_name_a_target() =>
        V.Validate(new AnnouncementRequest("Pozdrav", "Tekst", AnnouncementAudience.All, "u1")).IsValid.Should().BeFalse();

    [Theory]
    [InlineData("", "Tekst")]
    [InlineData("Naslov", "")]
    public void Title_and_body_are_required(string title, string body) =>
        V.Validate(new AnnouncementRequest(title, body, AnnouncementAudience.All)).IsValid.Should().BeFalse();

    [Fact]
    public void Lengths_are_limited() =>
        V.Validate(new AnnouncementRequest(new string('a', 121), "x", AnnouncementAudience.All)).IsValid.Should().BeFalse();
}
