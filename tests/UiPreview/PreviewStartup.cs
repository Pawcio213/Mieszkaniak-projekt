// Included only in the explicit UiPreview build. No preview data ships in the normal application.
using Projekt_grupowy.Models;
using Projekt_grupowy.Services;
using Projekt_grupowy.ViewModels;

namespace Projekt_grupowy;

internal static class PreviewStartup
{
    public static Window CreateWindow()
    {
        var navigation = new PreviewNavigation();
        var vm = new ResultsViewModel(navigation);
        var page = new ResultsPage(vm);
        var window = new Window(page) { Title = "Mieszkaniak — podgląd testowy", Width = double.TryParse(Environment.GetEnvironmentVariable("MIESZKANIAK_PREVIEW_WIDTH"), out var width) ? Math.Clamp(width, 680, 2000) : 1220, Height = 880 };
        navigation.Window = window;
        page.Loaded += async (_, _) =>
        {
            using var http = PublicWeb.CreateClient();
            var media = new ListingMediaService(http);
            const string olx = "https://www.olx.pl/d/oferta/krakow-czyzyny-53-m-ul-wezyka-2-niezalezne-pokoje-osobna-kuchnia-balkon-CID3-ID1cMxaL.html";
            const string otodom = "https://www.otodom.pl/pl/oferta/ustawne-40m2-z-osobna-kuchnia-duzy-balkon-os-na-stoku-krakow-ID4EjtS";
            var results = await Task.WhenAll(media.GetAsync(olx), media.GetAsync(otodom));
            vm.ApplyResult(new("Podgląd testowy • Kraków, 2 pokoje, osobna kuchnia • zdjęcia z prawdziwych stron, przykładowe oceny i ceny",
            [
                new() { Id="olx:ID1cMxaL", Rank=1, Title="Czyżyny, ul. Wężyka — dwa niezależne pokoje i osobna kuchnia",
                    ListingUrl=olx, SourceKey="olx", PhotoUrls=results[0].Photos.ToList(), RentPrice=2900m, Czynsz=null, RentPlusCzynsz=null,
                    AreaM2=53m, RelevanceScore=91, RelevanceExplanation="Osobna kuchnia, dwa nieprzechodnie pokoje i balkon.",
                    PriceNote="Nie potwierdzono wysokości czynszu administracyjnego. Media mogą być rozliczane osobno." },
                new() { Id="otodom:ID4EjtS", Rank=2, Title="Ustawne mieszkanie z osobną kuchnią i dużym balkonem",
                    ListingUrl=otodom, SourceKey="otodom", PhotoUrls=results[1].Photos.ToList(), RentPrice=2600m, Czynsz=600m,
                    RentPlusCzynsz=3200m, AreaM2=40m, RelevanceScore=87, RelevanceExplanation="Dwa pokoje i oddzielna kuchnia w spokojnej okolicy.",
                    PriceNote="Przykładowe kwoty do sprawdzenia układu karty." },
                new() { Id="preview:empty", Rank=3, Title="Przykład oferty bez zdjęć i bez potwierdzonej ceny",
                    ListingUrl=olx, SourceKey="olx", PhotoUrls=[], AreaM2=null, RelevanceScore=70,
                    PriceNote="Stan testowy: brak danych nie jest zastępowany zerem." }
            ], ["Podgląd UI bez klucza i bez połączenia z OpenAI. To nie są wyniki wyszukiwania."], DateTimeOffset.UtcNow));
        };
        return window;
    }

    private sealed class PreviewNavigation : IAppNavigation
    {
        public Window Window { get; set; } = null!;
        public Task ShowResultsAsync(ApartmentSearchResult result) => Task.CompletedTask;
        public Task GoBackAsync()
        {
            var keys = new SessionOpenAiKeyProvider();
            var service = new OpenAiService(new HttpClient(), keys, new(), new());
            Window.Page = new MainPage(new MainViewModel(service, keys, this));
            return Task.CompletedTask;
        }
        public Task<bool> OpenListingAsync(string listingUrl) => Task.FromResult(true);
    }
}
