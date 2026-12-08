using System.Net;
using FluentValidation;
using Ottoman.Application.Common;
using Ottoman.Domain;

namespace Ottoman.Application.Notifications;

/// <param name="Category">For a message that came from an announcement: its category (the apps show it as a label).</param>
public record NotificationDto(
    long Id, string Title, string Body, string Kind, DateTime CreatedAtUtc, bool IsRead, string? ImageUrl = null,
    AnnouncementCategory? Category = null);

public record UnreadCountDto(int Count);

public record AnnouncementRequest(
    string Title,
    string Body,
    AnnouncementAudience Audience,
    string? TargetUserId = null,
    bool SendEmail = false,
    AnnouncementCategory Category = AnnouncementCategory.News,
    DateTime? ExpiresAtUtc = null);

/// <summary>What the admin may change after sending: the text, the category and the end date. Never re-sends anything.</summary>
public record UpdateAnnouncementRequest(string Title, string Body, AnnouncementCategory Category, DateTime? ExpiresAtUtc);

public record AnnouncementHideRequest(bool? Hidden);

public class AnnouncementHideRequestValidator : AbstractValidator<AnnouncementHideRequest>
{
    public AnnouncementHideRequestValidator() =>
        RuleFor(x => x.Hidden).NotNull().WithMessage("Navedite da li se obavijest skriva ili prikazuje.");
}

public class UpdateAnnouncementRequestValidator : AbstractValidator<UpdateAnnouncementRequest>
{
    public UpdateAnnouncementRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.AnnouncementTitle).WithName("Naslov");
        RuleFor(x => x.Body).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.AnnouncementBody).WithName("Poruka");
        RuleFor(x => x.Category).IsInEnum().WithName("Kategorija");
    }
}

/// <summary>Whether recipients still see an announcement. Pure, so the inbox query and the admin list agree.</summary>
public static class AnnouncementVisibility
{
    public const string ExpiryInPast = "Datum isteka mora biti u budućnosti.";

    public static bool Visible(bool isHidden, DateTime? expiresAtUtc, DateTime nowUtc) =>
        !isHidden && (expiresAtUtc is null || expiresAtUtc > nowUtc);

    public static bool Expired(DateTime? expiresAtUtc, DateTime nowUtc) => expiresAtUtc is { } e && e <= nowUtc;
}

public class AnnouncementRequestValidator : AbstractValidator<AnnouncementRequest>
{
    public AnnouncementRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.AnnouncementTitle).WithName("Naslov");
        RuleFor(x => x.Body).NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.AnnouncementBody).WithName("Poruka");
        RuleFor(x => x.Audience).IsInEnum();
        RuleFor(x => x.Category).IsInEnum().WithName("Kategorija");
        RuleFor(x => x.TargetUserId).NotEmpty()
            .When(x => x.Audience == AnnouncementAudience.User)
            .WithMessage("Odaberite korisnika kojem šaljete poruku.");
        RuleFor(x => x.TargetUserId).Empty()
            .When(x => x.Audience != AnnouncementAudience.User)
            .WithMessage("Pojedinačni primalac se navodi samo za publiku „Korisnik“.");
    }
}

public record AnnouncementDto(
    int Id,
    string Title,
    string Body,
    AnnouncementAudience Audience,
    bool SendEmail,
    int RecipientCount,
    DateTime CreatedAtUtc,
    string? ImageUrl = null,
    AnnouncementCategory Category = AnnouncementCategory.News,
    DateTime? ExpiresAtUtc = null,
    bool IsHidden = false,
    bool IsExpired = false,
    DateTime? UpdatedAtUtc = null);

/// <summary>The signed-in user's inbox plus the admin's announcements.</summary>
public interface INotificationService
{
    Task<PagedResult<NotificationDto>> ListAsync(string userId, bool unreadOnly, PageQuery page, CancellationToken ct);
    Task<int> UnreadCountAsync(string userId, CancellationToken ct);
    Task<Result<bool>> MarkReadAsync(string userId, long id, CancellationToken ct);
    Task<int> MarkAllReadAsync(string userId, CancellationToken ct);

    /// <param name="image">The picture of the news item, if the admin chose one.</param>
    Task<Result<AnnouncementDto>> CreateAnnouncementAsync(string adminId, AnnouncementRequest request, Stream? image, CancellationToken ct);
    /// <param name="search">Matches the title or the text.</param>
    Task<PagedResult<AnnouncementDto>> ListAnnouncementsAsync(string? search, PageQuery page, CancellationToken ct);
    Task<Result<AnnouncementDto>> GetAnnouncementAsync(int id, CancellationToken ct);

    /// <summary>Changes text, category and end date. Recipients see the new text in their inbox; nothing is sent again.</summary>
    Task<Result<AnnouncementDto>> UpdateAnnouncementAsync(int id, UpdateAnnouncementRequest request, CancellationToken ct);

    /// <summary>Hides it from (or shows it again to) every recipient. A status change, the row stays.</summary>
    Task<Result<AnnouncementDto>> SetAnnouncementHiddenAsync(int id, bool hidden, CancellationToken ct);

    /// <summary>Replaces (stream) or removes (null) the picture.</summary>
    Task<Result<AnnouncementDto>> SetAnnouncementImageAsync(int id, Stream? image, CancellationToken ct);
}

/// <summary>Sends one e-mail. Implemented with SMTP in the worker; faked in tests.</summary>
public interface IEmailSender
{
    Task SendAsync(string toEmail, string toName, string subject, string htmlBody, string textBody, CancellationToken ct);
}

/// <summary>The single place user-controlled text is escaped for HTML (names, notes, tokens, product names).</summary>
public static class EmailTemplate
{
    /// <summary>The Content-Id of the logo a sender attaches to every message built by <see cref="Html"/>.</summary>
    public const string LogoContentId = "ottoman-logo";

    private const string Ink = "#14181d";
    private const string Amber = "#e0a43a";
    private const string Font = "'Segoe UI',Roboto,Helvetica,Arial,sans-serif";

    /// <summary>
    /// Tables and inline styles on purpose: mail clients (Outlook, Gmail) drop style sheets and modern layout.
    /// </summary>
    public static string Html(string title, string body)
    {
        var heading = WebUtility.HtmlEncode(title);
        var paragraphs = body.Replace("\r", "").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => $"<p style=\"margin:0 0 16px;font-size:15px;line-height:1.65;color:#45454f\">{WebUtility.HtmlEncode(p).Replace("\n", "<br>")}</p>");
        const string table = "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"";
        return "<!doctype html><html lang=\"bs\"><head><meta charset=\"utf-8\">" +
               "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
               "<meta name=\"color-scheme\" content=\"light\"></head>" +
               $"<body style=\"margin:0;padding:0;background:#f2f1ee;font-family:{Font};color:{Ink}\">" +
               $"{table} style=\"background:#f2f1ee\"><tr><td align=\"center\" style=\"padding:32px 12px\">" +
               $"{table} style=\"max-width:560px;background:#ffffff;border:1px solid #e6e4df;border-radius:16px;overflow:hidden\">" +
               $"<tr><td style=\"height:6px;background:{Amber};font-size:0;line-height:0\">&nbsp;</td></tr>" +
               "<tr><td align=\"center\" style=\"padding:28px 32px 22px;border-bottom:1px solid #eeece7\">" +
               // The logo is attached to the mail itself (see the sender); the alt text is what shows when images are off.
               $"<img src=\"cid:{LogoContentId}\" alt=\"OTTOMAN\" width=\"184\" style=\"display:block;border:0;font-weight:800;letter-spacing:3px\">" +
               "</td></tr><tr><td style=\"padding:30px 32px 18px\">" +
               $"<h1 style=\"margin:0 0 18px;font-size:22px;line-height:1.35;font-weight:700;color:{Ink}\">{heading}</h1>" +
               string.Concat(paragraphs) +
               "</td></tr>" +
               $"<tr><td align=\"center\" style=\"padding:20px 32px;background:{Ink};font-size:12px;line-height:1.6;color:#b9b9c2\">" +
               $"<div style=\"color:{Amber};font-weight:700;letter-spacing:3px\">OTTOMAN</div>" +
               "<div>Automatska poruka iz aplikacije Ottoman. Na nju nije potrebno odgovarati.</div>" +
               "</td></tr></table></td></tr></table></body></html>";
    }
}
