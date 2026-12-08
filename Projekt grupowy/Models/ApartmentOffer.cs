namespace Projekt_grupowy.Models;

/// <summary>Shared offer contract. All monthly amounts are in PLN.</summary>
public sealed record ApartmentOffer
{
    public required string Id { get; init; }
    public int Rank { get; init; }
    public required string Title { get; init; }
    public required string ListingUrl { get; init; }
    public required string SourceKey { get; init; }
    public List<string> PhotoUrls { get; init; } = [];
    public decimal? RentPrice { get; init; }
    public decimal? Czynsz { get; init; }
    public decimal? RentPlusCzynsz { get; init; }
    public decimal? AreaM2 { get; init; }
    public int RelevanceScore { get; init; }
    public string? PriceNote { get; init; }
    public string? RelevanceExplanation { get; init; }
    public string? PhotoAssessment { get; init; }
    // Reserved extensions from person 1. No unsupported market-price claims.
    public string? PriceThresholdInfo { get; init; }
    public string? TenantAdvice { get; init; }
}
