using System.Globalization;
using Ottoman.Contracts;
using Ottoman.Domain;

namespace Ottoman.Application.Notifications;

public record Party(string UserId, string Name, string? Email);

public record ReservationFacts(int Id, Party Client, Party Employee, string LocalStart, string Services, decimal TotalPrice);

/// <param name="Date">The day the order was made, in salon time ("08.11.2026."): how people name an order.</param>
/// <param name="DeliverTo">"Street 1, City" for a delivery; null when the client collects it in the salon.</param>
public record OrderFacts(int Id, Party Client, decimal Total, string Items, string Date, string? DeliverTo = null);

/// <summary>
/// One message for one recipient. Exactly one of <see cref="UserId"/>, <see cref="Email"/> or <see cref="ToAdmins"/>
/// says who gets it; the in-app inbox needs a user, so e-mail-only messages (e.g. to an unregistered address) skip it.
/// </summary>
public record Message(
    string Title,
    string Body,
    string Kind,
    string? UserId = null,
    string? Email = null,
    bool ToAdmins = false,
    bool InApp = true,
    bool SendEmail = true);

/// <summary>Turns domain events into the messages people receive. Pure: no I/O, no clock, easy to test.</summary>
public static class MessageComposer
{
    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture) + " KM";

    // ---------------------------------------------------------------- accounts

    public static IReadOnlyList<Message> Welcome(UserRegistered e) =>
    [
        new("Dobrodošli u Ottoman",
            $"Zdravo {e.FullName},\nvaš račun je kreiran. Sada možete rezervisati termine i naručivati proizvode.",
            "Welcome", UserId: e.UserId, InApp: false),
    ];

    public static IReadOnlyList<Message> ExistingAccountAttempt(RegistrationAttemptedForExistingAccount e) =>
    [
        new("Pokušaj registracije",
            $"Zdravo {e.FullName},\nneko se pokušao registrovati s ovom email adresom, ali račun već postoji. " +
            "Ako ste to bili vi, prijavite se ili iskoristite „Zaboravljena lozinka“. Ako niste, ignorišite ovu poruku.",
            "RegistrationAttempt", Email: e.Email, InApp: false),
    ];

    public static IReadOnlyList<Message> PasswordReset(PasswordResetRequested e, string token) =>
    [
        new("Resetovanje lozinke",
            $"Zdravo {e.FullName},\nprimili smo zahtjev za novu lozinku. U aplikaciji odaberite „Zaboravljena lozinka“ → „Imam kod“ " +
            $"i zalijepite ovaj kod:\n\n{token}\n\nAko niste tražili promjenu, ignorišite ovu poruku.",
            "PasswordReset", UserId: e.UserId, InApp: false),
    ];

    public static IReadOnlyList<Message> PasswordWasChanged(PasswordChanged e)
    {
        var how = e.By switch
        {
            "Admin" => "Administrator salona je postavio novu lozinku za vaš račun.",
            "Reset" => "Lozinka vašeg računa promijenjena je pomoću koda za resetovanje.",
            _ => "Lozinka vašeg računa je promijenjena.",
        };
        return
        [
            new("Lozinka promijenjena",
                $"Zdravo {e.FullName},\n{how} Ako ovo niste očekivali, odmah se obratite salonu.",
                "PasswordChanged", UserId: e.UserId, InApp: false),
        ];
    }

    public static IReadOnlyList<Message> EmailChangeCode(EmailChangeRequested e, string token) =>
    [
        new("Potvrda nove email adrese",
            $"Zdravo {e.FullName},\nzatražena je promjena email adrese vašeg Ottoman računa na ovu adresu. U aplikaciji " +
            $"(Račun → Promijeni email) unesite ovaj kod:\n\n{token}\n\nKod važi 5 minuta i može se iskoristiti jednom. Ako niste tražili promjenu, ignorišite ovu poruku.",
            "EmailChangeCode", Email: e.NewEmail, InApp: false),
    ];

    /// <summary>Both addresses are told: the old one is how the owner learns of a change they did not make.</summary>
    public static IReadOnlyList<Message> EmailWasChanged(EmailChanged e) =>
    [
        new("Email adresa promijenjena",
            $"Zdravo {e.FullName},\nemail adresa vašeg računa promijenjena je na {e.NewEmail}. " +
            "Ako ovo niste očekivali, odmah se obratite salonu.",
            "EmailChanged", Email: e.OldEmail, InApp: false),
        new("Nova email adresa potvrđena",
            $"Zdravo {e.FullName},\nova adresa je sada email vašeg Ottoman računa. Njome se prijavljujete.",
            "EmailChanged", UserId: e.UserId, InApp: false),
    ];

    // ---------------------------------------------------------------- reservations

    public static IReadOnlyList<Message> ReservationCreated(ReservationFacts f, bool confirmed = true) => confirmed
        ?
        [
            new("Termin potvrđen",
                $"Vaš termin je potvrđen: {f.LocalStart}, {f.Employee.Name} ({f.Services}). Ukupno {Money(f.TotalPrice)}.",
                "ReservationCreated", UserId: f.Client.UserId),
            new("Nova rezervacija",
                $"{f.Client.Name} je rezervisao/la termin: {f.LocalStart} ({f.Services}).",
                "ReservationCreated", UserId: f.Employee.UserId),
        ]
        :
        [
            new("Zahtjev za termin primljen",
                $"Vaš termin {f.LocalStart}, {f.Employee.Name} ({f.Services}) čeka potvrdu salona. Vrijeme je rezervisano za vas; javićemo vam kad bude potvrđen.",
                "ReservationCreated", UserId: f.Client.UserId),
            new("Nova rezervacija čeka potvrdu",
                $"{f.Client.Name} želi termin: {f.LocalStart} ({f.Services}). Potvrdite ga ili odbijte uz razlog.",
                "ReservationCreated", UserId: f.Employee.UserId),
        ];

    /// <summary>The reason written into bookings and orders cancelled because the client was blocked.</summary>
    public const string BlockedClientReason = "Vaš nalog je blokiran.";

    /// <param name="by">"Employee" when the barber did it; otherwise the admin did, and the barber is told too.</param>
    public static IReadOnlyList<Message> ReservationConfirmed(ReservationFacts f, string by = "Employee")
    {
        var list = new List<Message>
        {
            new("Termin potvrđen",
                $"Salon je potvrdio vaš termin: {f.LocalStart}, {f.Employee.Name} ({f.Services}). Ukupno {Money(f.TotalPrice)}.",
                "ReservationConfirmed", UserId: f.Client.UserId),
        };
        if (by == "Admin")
            list.Add(new("Termin potvrđen",
                $"Administrator je potvrdio termin klijenta {f.Client.Name} ({f.LocalStart}).",
                "ReservationConfirmed", UserId: f.Employee.UserId));
        return list;
    }

    /// <param name="by">As for <see cref="ReservationConfirmed"/>.</param>
    public static IReadOnlyList<Message> ReservationDeclined(ReservationFacts f, string? reason, string by = "Employee")
    {
        var list = new List<Message>
        {
            new("Termin nije prihvaćen",
                $"Salon nije mogao prihvatiti vaš termin ({f.LocalStart}, {f.Employee.Name}). Razlog: {EndSentence(reason)} Odaberite drugi termin u aplikaciji.",
                "ReservationCancelled", UserId: f.Client.UserId),
        };
        if (by == "Admin")
            list.Add(new("Termin odbijen",
                $"Administrator je odbio termin klijenta {f.Client.Name} ({f.LocalStart}). Razlog: {EndSentence(reason)}",
                "ReservationCancelled", UserId: f.Employee.UserId));
        return list;
    }

    public static IReadOnlyList<Message> ReservationClosed(ReservationFacts f, bool noShow) =>
    [
        noShow
            ? new("Propušten termin",
                $"Vaš termin ({f.LocalStart}, {f.Employee.Name}) je evidentiran kao propušten.",
                "ReservationNoShow", UserId: f.Client.UserId)
            : new("Hvala na posjeti",
                $"Vaš termin ({f.LocalStart}, {f.Employee.Name}) je završen. U aplikaciji možete ostaviti ocjenu.",
                "ReservationCompleted", UserId: f.Client.UserId),
    ];

    public static IReadOnlyList<Message> ReservationCancelled(ReservationFacts f, string cancelledBy, string? reason)
    {
        var why = string.IsNullOrWhiteSpace(reason) ? "" : $" Razlog: {EndSentence(reason)}";
        var list = new List<Message>();
        if (cancelledBy != "Client")
            list.Add(new("Termin otkazan",
                $"Vaš termin ({f.LocalStart}, {f.Employee.Name}) je otkazan od strane salona.{why}",
                "ReservationCancelled", UserId: f.Client.UserId));
        else
            list.Add(new("Termin otkazan",
                $"Otkazali ste termin ({f.LocalStart}, {f.Employee.Name}).",
                "ReservationCancelled", UserId: f.Client.UserId, SendEmail: false));

        // The blocked client is addressed as "you" in the reason; the barber reads about somebody else.
        if (reason == BlockedClientReason) why = " Razlog: nalog klijenta je blokiran.";
        if (cancelledBy != "Employee")
            list.Add(new("Termin otkazan",
                $"Termin klijenta {f.Client.Name} ({f.LocalStart}) je otkazan.{why}",
                "ReservationCancelled", UserId: f.Employee.UserId));
        return list;
    }

    /// <param name="by">"Client" when the client moved their own booking, otherwise the salon did.</param>
    /// <param name="awaitsConfirmation">The new time waits for the salon to confirm it.</param>
    /// <param name="previousBarber">Set when the appointment went to another barber (given by the salon, or chosen by the client).</param>
    public static IReadOnlyList<Message> ReservationRescheduled(
        ReservationFacts f, string oldLocalStart, string by = "Admin", bool awaitsConfirmation = false,
        Party? previousBarber = null)
    {
        var pending = awaitsConfirmation ? " Novi termin čeka potvrdu salona." : "";
        if (previousBarber is not null && by == "Client")
            return
            [
                new("Termin promijenjen",
                    $"Promijenili ste termin s {oldLocalStart} na {f.LocalStart}: frizer je sada {f.Employee.Name}.{pending}",
                    "ReservationRescheduled", UserId: f.Client.UserId, SendEmail: false),
                new(awaitsConfirmation ? "Novi termin čeka potvrdu" : "Novi termin",
                    $"{f.Client.Name} je prebacio/la termin kod vas ({f.LocalStart})." +
                    (awaitsConfirmation ? " Potvrdite ga ili odbijte uz razlog." : ""),
                    "ReservationRescheduled", UserId: f.Employee.UserId),
                new("Termin prebačen",
                    $"{f.Client.Name} je termin ({oldLocalStart}) prebacio/la na drugog frizera: {f.Employee.Name}.",
                    "ReservationRescheduled", UserId: previousBarber.UserId),
            ];
        if (previousBarber is not null)
        {
            var when = oldLocalStart == f.LocalStart
                ? $"Vaš termin ({f.LocalStart}) ostaje u isto vrijeme"
                : $"Vaš termin je pomjeren s {oldLocalStart} na {f.LocalStart}";
            return
            [
                new("Promjena frizera",
                    $"{when}, a umjesto frizera {previousBarber.Name} dočekat će vas {f.Employee.Name}.{pending}",
                    "ReservationRescheduled", UserId: f.Client.UserId),
                new("Dodijeljen vam je termin",
                    $"Preuzimate termin klijenta {f.Client.Name} ({f.LocalStart})." +
                    (awaitsConfirmation ? " Potvrdite ga ili odbijte uz razlog." : ""),
                    "ReservationRescheduled", UserId: f.Employee.UserId),
                new("Termin prebačen",
                    $"Termin klijenta {f.Client.Name} ({oldLocalStart}) prebačen je na drugog frizera: {f.Employee.Name}.",
                    "ReservationRescheduled", UserId: previousBarber.UserId),
            ];
        }
        if (by == "Client")
            return
            [
                new("Termin promijenjen",
                    $"Promijenili ste termin s {oldLocalStart} na {f.LocalStart} ({f.Employee.Name}).{pending}",
                    "ReservationRescheduled", UserId: f.Client.UserId, SendEmail: false),
                new(awaitsConfirmation ? "Promijenjen termin čeka potvrdu" : "Klijent je promijenio termin",
                    $"{f.Client.Name} je promijenio/la termin s {oldLocalStart} na {f.LocalStart}." +
                    (awaitsConfirmation ? " Potvrdite ga ili odbijte uz razlog." : ""),
                    "ReservationRescheduled", UserId: f.Employee.UserId),
            ];
        return
        [
            new("Termin pomjeren",
                $"Vaš termin je pomjeren s {oldLocalStart} na {f.LocalStart} ({f.Employee.Name}).{pending}",
                "ReservationRescheduled", UserId: f.Client.UserId),
            new("Termin pomjeren",
                $"Termin klijenta {f.Client.Name} je pomjeren s {oldLocalStart} na {f.LocalStart}.",
                "ReservationRescheduled", UserId: f.Employee.UserId),
        ];
    }

    /// <summary>The barber is away, so the salon cancelled the booking: the client is asked to book again.</summary>
    public static IReadOnlyList<Message> ReservationCancelledByTimeOff(ReservationFacts f) =>
    [
        new("Termin otkazan",
            $"Vaš termin ({f.LocalStart}, {f.Employee.Name}) je otkazan jer frizer u to vrijeme nije u salonu. " +
            "Molimo vas da rezervirate novi termin. Hvala na razumijevanju.",
            "ReservationCancelled", UserId: f.Client.UserId),
        new("Termin otkazan",
            $"Termin klijenta {f.Client.Name} ({f.LocalStart}) je otkazan zbog vašeg odsustva.",
            "ReservationCancelled", UserId: f.Employee.UserId),
    ];

    /// <param name="pending">
    /// The booking still waits for the salon: the client must not read it as a confirmed appointment, so the message
    /// says it is a request on hold. A confirmed booking gets the usual reminder.
    /// </param>
    public static IReadOnlyList<Message> Reminder(ReservationFacts f, ReminderKind kind, bool pending = false) => pending
        ?
        [
            new(kind == ReminderKind.Day ? "Zahtjev za sutrašnji termin još čeka potvrdu" : "Zahtjev za termin još čeka potvrdu",
                $"Vaš zahtjev za termin {f.LocalStart}, {f.Employee.Name} ({f.Services}) još nije potvrđen. " +
                "Vrijeme je rezervisano za vas; javićemo vam čim ga salon potvrdi ili odbije.",
                "Reminder", UserId: f.Client.UserId),
        ]
        :
        [
            new(kind == ReminderKind.Day ? "Podsjetnik: termin sutra" : "Podsjetnik: termin uskoro",
                $"Podsjećamo vas na potvrđen termin: {f.LocalStart}, {f.Employee.Name} ({f.Services}).",
                "Reminder", UserId: f.Client.UserId),
        ];

    // ---------------------------------------------------------------- shop

    public static IReadOnlyList<Message> OrderPlaced(OrderFacts f, string method) =>
    [
        new("Narudžba zaprimljena",
            method == "Card"
                ? $"Narudžba od {f.Date} ({f.Items}) čeka plaćanje. Ukupno {Money(f.Total)}."
                : f.DeliverTo is null
                    ? $"Narudžba od {f.Date} ({f.Items}) je zaprimljena. Plaćate pri preuzimanju u salonu: {Money(f.Total)}."
                    : $"Narudžba od {f.Date} ({f.Items}) je zaprimljena i biće dostavljena na adresu {f.DeliverTo}. Plaćate pri dostavi: {Money(f.Total)}.",
            "OrderPlaced", UserId: f.Client.UserId, SendEmail: method != "Card"),
        new("Nova narudžba",
            $"Narudžba klijenta {f.Client.Name} ({f.Date}): {f.Items}. {Money(f.Total)}." +
            (f.DeliverTo is null ? "" : $" Dostava: {f.DeliverTo}."),
            "OrderPlaced", ToAdmins: true, SendEmail: false),
    ];

    public static IReadOnlyList<Message> OrderPaid(OrderFacts f) =>
    [
        new("Plaćanje primljeno",
            $"Plaćanje za narudžbu od {f.Date} ({f.Items}) je primljeno ({Money(f.Total)}). " +
            (f.DeliverTo is null ? "Proizvode preuzimate u salonu." : $"Proizvode šaljemo na adresu {f.DeliverTo}."),
            "OrderPaid", UserId: f.Client.UserId),
        new("Narudžba plaćena",
            $"Narudžba klijenta {f.Client.Name} ({f.Date}) je plaćena karticom: {f.Items}.",
            "OrderPaid", ToAdmins: true, SendEmail: false),
    ];

    public static IReadOnlyList<Message> OrderFulfilled(OrderFacts f) =>
    [
        new(f.DeliverTo is null ? "Narudžba preuzeta" : "Narudžba dostavljena",
            f.DeliverTo is null
                ? $"Narudžbu od {f.Date} ({f.Items}) ste preuzeli u salonu. Hvala na kupovini."
                : $"Narudžba od {f.Date} ({f.Items}) je dostavljena na adresu {f.DeliverTo}. Hvala na kupovini.",
            "OrderFulfilled", UserId: f.Client.UserId),
    ];

    /// <summary>
    /// A reason typed by a person goes in the middle of a sentence. It gets its full stop only when it has no ending
    /// of its own, so "Frizer je bolestan." does not become "Frizer je bolestan..".
    /// </summary>
    public static string EndSentence(string? text)
    {
        var t = (text ?? "").Trim();
        return t.Length == 0 || t[^1] is '.' or '!' or '?' ? t : t + ".";
    }

    public static IReadOnlyList<Message> OrderCancelled(OrderFacts f, string cancelledBy, string? reason = null)
    {
        var why = string.IsNullOrWhiteSpace(reason) ? "" : $" Razlog: {EndSentence(reason)}";
        return
        [
            new(cancelledBy == "System" ? "Narudžba istekla" : "Narudžba otkazana",
                cancelledBy == "System"
                    ? $"Narudžba od {f.Date} ({f.Items}) nije plaćena na vrijeme pa je poništena."
                    : $"Narudžba od {f.Date} ({f.Items}) je otkazana.{why} Ako je plaćena karticom, novac se vraća.",
                "OrderCancelled", UserId: f.Client.UserId, SendEmail: cancelledBy != "System"),
        ];
    }

    public static IReadOnlyList<Message> LowStock(ProductLowStock e) =>
    [
        new("Niska zaliha",
            e.Stock == 0
                ? $"„{e.Name}“ je rasprodan."
                : $"„{e.Name}“: ostalo {e.Stock} kom (prag {e.Threshold}).",
            "ProductLowStock", ToAdmins: true),
    ];
}
