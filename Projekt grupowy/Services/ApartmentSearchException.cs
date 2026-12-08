namespace Projekt_grupowy.Services;

public enum SearchError
{
    MissingApiKey, CredentialStorage, Network, Timeout, Authentication, AccessDenied,
    RateLimit, QuotaExceeded, ProviderUnavailable, InvalidRequest, InvalidResponse,
    IncompleteResponse, Refused, ImageUnavailable
}

/// <summary>Bezpieczny komunikat do UI; nie zawiera treści żądania ani klucza.</summary>
public sealed class ApartmentSearchException(SearchError error, string message) : Exception(message)
{
    public SearchError Error { get; } = error;
}
