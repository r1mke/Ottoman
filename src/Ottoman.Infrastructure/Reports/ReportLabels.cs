using Ottoman.Domain;

namespace Ottoman.Infrastructure.Reports;

/// <summary>What the report tables and their exports call each state.</summary>
public static class ReportLabels
{
    public static string Of(ReservationStatus status) => status switch
    {
        ReservationStatus.Pending => "Na čekanju",
        ReservationStatus.Confirmed => "Potvrđen",
        ReservationStatus.Completed => "Završen",
        ReservationStatus.Cancelled => "Otkazan",
        ReservationStatus.NoShow => "Nije došao",
        _ => status.ToString(),
    };

    public static string Of(OrderStatus status) => status switch
    {
        OrderStatus.PendingPayment => "Čeka plaćanje",
        OrderStatus.Placed => "Zaprimljena",
        OrderStatus.Fulfilled => "Isporučena",
        OrderStatus.Cancelled => "Otkazana",
        _ => status.ToString(),
    };

    public static string Of(PaymentMethod method) => method switch
    {
        PaymentMethod.Card => "Kartica",
        PaymentMethod.OnReceipt => "Pri preuzimanju / dostavi",
        _ => method.ToString(),
    };
}
