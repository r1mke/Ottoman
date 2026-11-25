namespace Ottoman.Domain;

/// <summary>
/// The one place for how long or how large a value people type may be. The request validators check these, the
/// database columns are sized from them, and the apps mirror them (FieldLimits in ottoman_core), so a value the form
/// accepts is never refused by the server or cut off by the database.
/// </summary>
public static class FieldLimits
{
    // People
    public const int PersonName = 100;
    public const int Email = 254;
    public const int Phone = 30;
    public const int PasswordMin = 8;
    public const int PasswordMax = 128;
    public const int Bio = 500;

    // Salon
    public const int SalonName = 150;
    public const int SalonDescription = 1000;
    public const int SalonAddress = 300;
    public const int MapsUrl = 500;
    public const int SocialUrl = 300;
    public const int Currency = 3;

    // Catalog
    public const int ServiceName = 150;
    public const int ServiceDescription = 1000;
    public const int ProductName = 200;
    public const int ProductDescription = 2000;

    /// <summary>A brand, product category, haircut style or barber title.</summary>
    public const int ShortName = 100;
    public const int ShortDescription = 500;
    public const int GalleryCaption = 200;

    // Messages and free text
    public const int AnnouncementTitle = 120;
    public const int AnnouncementBody = 2000;
    public const int ReviewComment = 1000;
    public const int ReviewReply = 1000;

    /// <summary>The client's note on a booking or an order.</summary>
    public const int Note = 500;
    public const int TimeOffReason = 200;

    /// <summary>A search term typed above a list.</summary>
    public const int Search = 100;

    // Numbers
    public const int ServicePriceMax = 10_000;
    public const int ProductPriceMax = 100_000;
    public const int StockMax = 100_000;
    public const int ServiceMinutesMin = 5;
    public const int ServiceMinutesMax = 480;
}
