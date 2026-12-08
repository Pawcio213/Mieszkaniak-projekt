namespace Projekt_grupowy.Models;

public sealed record ApartmentSearchResult(
    string Query,
    IReadOnlyList<ApartmentOffer> Offers,
    IReadOnlyList<string> Warnings,
    DateTimeOffset SearchedAt);
