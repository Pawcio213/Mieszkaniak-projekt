using Projekt_grupowy.Models;

namespace Projekt_grupowy.Services;

public class FakeApartmentSearchService : IApartmentSearchService
{
    public async Task<List<ApartmentOffer>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        await Task.Delay(1200, cancellationToken);

        return new List<ApartmentOffer>
        {
            new()
            {
                Id = "1",
                Rank = 1,
                Title = "2-pokojowe mieszkanie z balkonem, Kraków Krowodrza",
                ListingUrl = "https://www.otodom.pl",
                SourceKey = "otodom",
                PhotoUrls = new List<string>
                {
                    "https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?w=800",
                    "https://images.unsplash.com/photo-1502672260266-1c1ef2d93688?w=800"
                },
                RentPrice = 2800m,
                Czynsz = 650m,
                RentPlusCzynsz = 3450m,
                AreaM2 = 42m,
                RelevanceScore = 94,
                PriceNote = "Дополнительно свет и газ по счётчикам (~180 zł)"
            },
            new()
            {
                Id = "2",
                Rank = 2,
                Title = "Kawalerka po remoncie blisko AGH",
                ListingUrl = "https://www.olx.pl",
                SourceKey = "olx",
                PhotoUrls = new List<string>(),
                RentPrice = 2400m,
                Czynsz = null,
                RentPlusCzynsz = null,
                AreaM2 = 28.5m,
                RelevanceScore = 87,
                PriceNote = null
            }
        };
    }
}
