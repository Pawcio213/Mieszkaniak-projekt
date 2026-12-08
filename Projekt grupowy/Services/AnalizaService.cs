namespace Projekt_grupowy.Services;

public sealed record RentalCosts(decimal? RentPrice, decimal? Czynsz, decimal? RentPlusCzynsz, string Note);

/// <summary>Obliczenia w C#, bez oceniania ceny według niepotwierdzonych norm rynkowych.</summary>
public sealed class AnalizaService
{
    public RentalCosts CalculateCosts(decimal? advertisedPrice, decimal? czynsz, bool? priceIncludesCzynsz)
    {
        if (advertisedPrice is <= 0 || czynsz is < 0)
            throw new ArgumentOutOfRangeException(nameof(advertisedPrice), "Kwoty nie mogą być ujemne, a cena najmu musi być dodatnia.");
        if (advertisedPrice is null)
            return new(null, czynsz, null, "Cena najmu nie została podana. Media mogą być płatne osobno.");
        if (priceIncludesCzynsz is true)
        {
            if (czynsz > advertisedPrice)
                throw new ArgumentException("Czynsz jest większy niż podana kwota łączna.");
            return new(czynsz is null ? null : advertisedPrice - czynsz, czynsz, advertisedPrice,
                "Podana kwota obejmuje czynsz. Media mogą być płatne osobno.");
        }
        if (priceIncludesCzynsz is false && czynsz is not null)
            return new(advertisedPrice, czynsz, checked(advertisedPrice + czynsz),
                "Suma najmu i czynszu. Media mogą być płatne osobno.");
        return new(advertisedPrice, czynsz, null, czynsz is null
            ? "Czynsz nie został podany; łączny koszt jest nieznany. Media mogą być płatne osobno."
            : "Nie potwierdzono, czy czynsz jest wliczony w cenę; łączny koszt jest nieznany.");
    }

    public decimal? CalculatePricePerSquareMeter(decimal? monthlyCost, decimal? areaM2)
    {
        if (monthlyCost is null or < 0 || areaM2 is null or <= 0) return null;
        try { return decimal.Round(monthlyCost.Value / areaM2.Value, 2, MidpointRounding.AwayFromZero); }
        catch (OverflowException) { return null; }
    }
}
