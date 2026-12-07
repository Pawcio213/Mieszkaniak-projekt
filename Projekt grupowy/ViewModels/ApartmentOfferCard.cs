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
    }

    public string RankText => $"№{Offer.Rank}";
    public string Title => string.IsNullOrWhiteSpace(Offer.Title) ? "Без названия" : Offer.Title;
    public string ListingUrl => Offer.ListingUrl;

    public string MainPhotoUrl => Offer.PhotoUrls.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u)) ?? "photo_placeholder.png";
    public bool HasMultiplePhotos => Offer.PhotoUrls.Count > 1;
    public string PhotoCounterText => $"1/{Offer.PhotoUrls.Count}";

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
        _ => string.IsNullOrWhiteSpace(Offer.SourceKey) ? "Источник" : Offer.SourceKey
    };

    public string AreaText => Offer.AreaM2.HasValue
        ? $"{Offer.AreaM2.Value:0.##} м²"
        : "Площадь не указана";

    public string RelevanceText => $"{Offer.RelevanceScore}/100";

    public string RentText => Offer.RentPrice.HasValue
        ? $"{FormatMoney(Offer.RentPrice.Value)} zł/мес."
        : "Не указана";

    public string CzynszText => Offer.Czynsz switch
    {
        null => "Не указан",
        0m => "0 zł/мес. (без чинша)",
        _ => $"{FormatMoney(Offer.Czynsz.Value)} zł/мес."
    };

    public bool IsTotalConfirmed => Offer.Czynsz.HasValue && (Offer.RentPlusCzynsz.HasValue || Offer.RentPrice.HasValue);

    public string TotalPriceText
    {
        get
        {
            if (IsTotalConfirmed)
            {
                var total = Offer.RentPlusCzynsz ?? (Offer.RentPrice!.Value + Offer.Czynsz!.Value);
                return $"Аренда + czynsz: {FormatMoney(total)} zł/мес.";
            }

            return Offer.RentPrice.HasValue
                ? $"От {FormatMoney(Offer.RentPrice.Value)} zł/мес. + czynsz (не подтверждён)"
                : "Итоговая сумма не подтверждена";
        }
    }

    public bool HasPriceNote => !string.IsNullOrWhiteSpace(Offer.PriceNote);
    public string PriceNote => Offer.PriceNote ?? string.Empty;

    private static string FormatMoney(decimal value) =>
        value.ToString("#,0.##", PlCulture);
}
