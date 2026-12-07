using System.Text.Json.Serialization;

namespace Projekt_grupowy.Models;

public class ApartmentOffer
{
    public string Id { get; set; } = string.Empty;
    public int Rank { get; set; }                       // 1–5
    public string Title { get; set; } = string.Empty;
    public string ListingUrl { get; set; } = string.Empty;
    public string SourceKey { get; set; } = string.Empty; // np. "otodom", "olx"
    public List<string> PhotoUrls { get; set; } = new();  // pierwsze = zdjęcie główne

    public decimal? RentPrice { get; set; }       // PLN / mies., null = nieznana
    public decimal? Czynsz { get; set; }          // null = nieznany, 0 = potwierdzony brak
    public decimal? RentPlusCzynsz { get; set; }  // uzupełnia serwis osoby 2
    public decimal? AreaM2 { get; set; }          // null = nieznana

    public int RelevanceScore { get; set; }       // 0–100
    public string? PriceNote { get; set; }        // np. "media wg liczników"
    public string? PriceThresholdInfo { get; set; } // porównanie ceny z progiem rynkowym
    public string? TenantAdvice { get; set; }       // krótka rada dla mieszkańca
}