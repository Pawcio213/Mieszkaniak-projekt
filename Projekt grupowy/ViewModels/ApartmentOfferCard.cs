using System.Globalization;
using Projekt_grupowy.Models;

namespace Projekt_grupowy.ViewModels;

public class ApartmentOfferCard
{
    private static readonly CultureInfo PlCulture = new("pl-PL");

    public ApartmentOffer Offer { get; }

    public ApartmentOfferCard(ApartmentOffer offer)
    {
        Offer = offer;
        PhotoUrls = offer.PhotoUrls.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct(StringComparer.Ordinal).ToList();
    }

    public string RankText => $"#{Offer.Rank}";
    public string Title => string.IsNullOrWhiteSpace(Offer.Title) ? "Oferta bez tytułu" : Offer.Title;
    public string ListingUrl => Offer.ListingUrl;

    public IReadOnlyList<string> PhotoUrls { get; }
    public string? MainPhotoUrl => PhotoUrls.FirstOrDefault();
    public bool HasPhotos => PhotoUrls.Count > 0;
    public string PhotosButtonText => HasPhotos ? $"Zobacz zdjęcia ({PhotoUrls.Count})" : "Brak zdjęć";
    public string HeadlinePrice => Offer.RentPlusCzynsz is { } total ? $"{FormatMoney(total)} zł"
        : Offer.RentPrice is { } rent ? $"{FormatMoney(rent)} zł" : "Cena niepodana";
    public string HeadlinePriceNote => IsTotalConfirmed ? "miesięcznie · najem + czynsz" : "cena z ogłoszenia · bez potwierdzonej sumy";
    public bool HasMultiplePhotos => PhotoUrls.Count > 1;
    public string PhotoCounterText => $"1/{PhotoUrls.Count}";

    public string SourceLogo => Offer.SourceKey?.Trim().ToLowerInvariant() switch
    {
        "otodom" => "source_otodom.png",
        "olx" => "source_olx.png",
        _ => "source_default.png"
    };

    public string SourceName => Offer.SourceKey?.Trim().ToLowerInvariant() switch
    {
        "otodom" => "Otodom",
        "olx" => "OLX",
        _ => string.IsNullOrWhiteSpace(Offer.SourceKey) ? "Źródło" : Offer.SourceKey
    };

    public string AreaText => Offer.AreaM2.HasValue
        ? $"{Offer.AreaM2.Value.ToString("0.##", PlCulture)} m²"
        : "Brak metrażu";

    public string RelevanceText => $"{Offer.RelevanceScore}/100";

    public string RentText => Offer.RentPrice.HasValue
        ? $"{FormatMoney(Offer.RentPrice.Value)} zł/mies."
        : "Nie podano";

    public string CzynszText => Offer.Czynsz switch
    {
        null => "Nie podano",
        0m => "0 zł/mies. (brak opłaty)",
        _ => $"{FormatMoney(Offer.Czynsz.Value)} zł/mies."
    };

    public bool IsTotalConfirmed => Offer.RentPlusCzynsz.HasValue;

    public string TotalPriceText
    {
        get
        {
            if (IsTotalConfirmed)
            {
                var total = Offer.RentPlusCzynsz!.Value;
                return $"Najem + czynsz: {FormatMoney(total)} zł/mies.";
            }

            return Offer.RentPrice.HasValue
                ? $"Cena w ogłoszeniu: {FormatMoney(Offer.RentPrice.Value)} zł/mies. · suma niepotwierdzona"
                : "Łączny koszt niepotwierdzony";
        }
    }

    public bool HasPriceNote => !string.IsNullOrWhiteSpace(Offer.PriceNote);
    public string PriceNote => Offer.PriceNote ?? string.Empty;
    public bool HasExplanation => !string.IsNullOrWhiteSpace(Offer.RelevanceExplanation);
    public string Explanation => Offer.RelevanceExplanation ?? string.Empty;
    public bool HasPhotoAssessment => !string.IsNullOrWhiteSpace(Offer.PhotoAssessment);
    public string PhotoAssessment => Offer.PhotoAssessment ?? string.Empty;

    private static string FormatMoney(decimal value) =>
        value.ToString("#,0.##", PlCulture);
}
