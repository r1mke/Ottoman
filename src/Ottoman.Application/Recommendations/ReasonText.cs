using Ottoman.Domain.Recommendations;

namespace Ottoman.Application.Recommendations;

public enum RecommendedKind
{
    Product,
    Service,
    Barber,
}

/// <summary>The explanation shown with a recommendation, in words the client understands.</summary>
public record RecommendationReason(string Kind, string? SourceName, string Text);

public record Recommended<T>(T Item, RecommendationReason Reason);

/// <summary>Turns the engine's <see cref="Reason"/> into the one thing a client needs: what the suggestion follows from. Pure.</summary>
public static class ReasonText
{
    public static RecommendationReason Compose(Reason reason, string? sourceName, RecommendedKind kind)
    {
        var text = reason.Kind switch
        {
            ReasonKind.Popular => "Popularno u salonu. Čim nešto kupite ili rezervišete, preporuke će biti lične.",
            ReasonKind.SimilarToItem => $"Slično kao „{sourceName}“",
            _ => Opening(kind, sourceName),
        };
        return new RecommendationReason(reason.Kind.ToString(), sourceName, text);
    }

    private static string Opening(RecommendedKind kind, string? name) => (kind, name) switch
    {
        (_, null or "") => "Slično onome što ste već birali",
        (RecommendedKind.Product, _) => $"Jer ste kupili „{name}“",
        (RecommendedKind.Service, _) => $"Jer ste koristili uslugu „{name}“",
        _ => $"Jer ste bili kod frizera {name}",
    };
}
