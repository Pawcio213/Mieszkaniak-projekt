using System.Net;
using System.Net.Http.Headers;
using Projekt_grupowy.Models;
using Projekt_grupowy.Services;
using Projekt_grupowy.ViewModels;

if (args.FirstOrDefault() == "--photos-live")
{
    using var http = PublicWeb.CreateClient();
    var media = await new ListingMediaService(http).GetAsync(args[1]);
    Console.WriteLine($"Unavailable: {media.IsUnavailable}; gallery photos: {media.Photos.Count}");
    if (media.IsUnavailable) return 0;
    if (media.Photos.Count == 0) throw new Exception("No real photos found");
    foreach (var url in media.Photos.Take(3))
    {
        var bytes = await new PhotoDownloadService(http).DownloadAsync(url);
        Console.WriteLine($"Downloaded image: {bytes.Length} bytes");
    }
    return 0;
}

var tests = new List<(string Name, Func<Task> Run)>();
void Test(string name, Func<Task> run) => tests.Add((name, run));

Test("Blank query disables search; success forwards complete result and manual session key", async () =>
{
    var keys = new SessionOpenAiKeyProvider();
    var nav = new Navigation();
    var expected = Result([Offer()], ["Additional fees unknown"]);
    var service = new Search(async (query, _) =>
    {
        Equal("Krakow", query);
        Equal("test-key-not-real", await keys.GetApiKeyAsync());
        return expected;
    });
    var vm = new MainViewModel(service, keys, nav);
    Check(!vm.SearchCommand.CanExecute(null), "Empty query allowed");
    vm.QueryText = "   ";
    Check(!vm.SearchCommand.CanExecute(null), "Whitespace query allowed");
    vm.QueryText = "  Krakow  ";
    vm.ApiKey = " test-key-not-real ";
    Check(vm.SearchCommand.CanExecute(null), "Valid query disabled");
    await vm.SearchCommand.ExecuteAsync(null);
    Check(ReferenceEquals(expected, nav.Result), "Result envelope or warnings lost");
    Check(!vm.IsBusy && vm.IsNotBusy && !vm.HasError, "Search did not reset UI");
});

Test("Generated cancel command interrupts the service and never navigates", async () =>
{
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var nav = new Navigation();
    var vm = new MainViewModel(new Search(async (_, token) =>
    {
        entered.SetResult();
        await Task.Delay(Timeout.Infinite, token);
        return Result([]);
    }), new(), nav) { QueryText = "Krakow" };
    var running = vm.SearchCommand.ExecuteAsync(null);
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
    Check(vm.IsBusy && !vm.SearchCommand.CanExecute(null), "Duplicate search enabled");
    Check(vm.SearchCancelCommand.CanExecute(null), "Cancel disabled");
    vm.SearchCancelCommand.Execute(null);
    await running.WaitAsync(TimeSpan.FromSeconds(3));
    Check(nav.Result is null && !vm.IsBusy && vm.HasStatus && !vm.HasError, "Cancellation UI failed");
});

Test("A service that finishes after cancellation cannot navigate", async () =>
{
    var completion = new TaskCompletionSource<ApartmentSearchResult>();
    var nav = new Navigation();
    var vm = new MainViewModel(new Search((_, _) => completion.Task), new(), nav) { QueryText = "Krakow" };
    var running = vm.SearchCommand.ExecuteAsync(null);
    vm.SearchCancelCommand.Execute(null);
    completion.SetResult(Result([Offer()]));
    await running;
    Check(nav.Result is null && vm.HasStatus, "Cancelled result opened");
});

Test("Typed errors are visible; a later successful search clears them", async () =>
{
    var attempts = 0;
    var vm = new MainViewModel(new Search((_, _) => ++attempts == 1
        ? Task.FromException<ApartmentSearchResult>(new ApartmentSearchException(SearchError.Authentication, "Invalid key"))
        : Task.FromResult(Result([]))), new(), new Navigation()) { QueryText = "Krakow" };
    await vm.SearchCommand.ExecuteAsync(null);
    Equal("Invalid key", vm.ErrorMessage);
    Check(vm.HasError && !vm.IsBusy && vm.SearchCommand.CanExecute(null), "Error left UI locked");
    await vm.SearchCommand.ExecuteAsync(null);
    Check(!vm.HasError, "Old error retained");
});

Test("Missing key uses the real service without making any HTTP request", async () =>
{
    var previous = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
    Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
    try
    {
        var handler = new Handler(_ => throw new Exception("Unexpected network request"));
        using var http = new HttpClient(handler);
        var keys = new SessionOpenAiKeyProvider();
        IApartmentSearchService service = new OpenAiService(http, keys, new(), new());
        var nav = new Navigation();
        var vm = new MainViewModel(service, keys, nav) { QueryText = "Krakow" };
        await vm.SearchCommand.ExecuteAsync(null);
        Check(vm.HasError && !vm.IsBusy && nav.Result is null, "Missing-key state failed");
        Equal(0, handler.Calls);
    }
    finally { Environment.SetEnvironmentVariable("OPENAI_API_KEY", previous); }
});

Test("Session key overrides environment, can be cleared, and is not shared across providers", async () =>
{
    var previous = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
    Environment.SetEnvironmentVariable("OPENAI_API_KEY", "env-test-key");
    try
    {
        var keys = new SessionOpenAiKeyProvider();
        Equal("env-test-key", await keys.GetApiKeyAsync());
        keys.SetApiKey(" session-test-key ");
        Equal("session-test-key", await keys.GetApiKeyAsync());
        Equal("env-test-key", await new SessionOpenAiKeyProvider().GetApiKeyAsync());
        keys.SetApiKey("");
        Equal("env-test-key", await keys.GetApiKeyAsync());
    }
    finally { Environment.SetEnvironmentVariable("OPENAI_API_KEY", previous); }
});

Test("Results retain warnings, show only five ranks, and reset to an empty search", () =>
{
    var vm = new ResultsViewModel(new Navigation());
    vm.ApplyResult(Result(Enumerable.Range(1, 7).Reverse().Select(n => Offer(n)).ToArray(), ["Unconfirmed fee"]));
    Equal(5, vm.Cards.Count);
    Check(vm.Cards.Select(c => c.Offer.Rank).SequenceEqual([1, 2, 3, 4, 5]), "Wrong order");
    Check(vm.HasResults && !vm.IsEmpty && vm.HasWarnings, "Result state lost");
    Equal("Unconfirmed fee", vm.WarningsText);
    vm.OpenGalleryCommand.Execute(vm.Cards[0]);
    vm.ApplyResult(Result([]));
    Check(vm.IsEmpty && !vm.HasWarnings && !vm.IsGalleryOpen, "Stale results/gallery retained");
    return Task.CompletedTask;
});

Test("Gallery opens the right photos, respects bounds, and never opens a browser", () =>
{
    var nav = new Navigation();
    var vm = new ResultsViewModel(nav);
    var card = new ApartmentOfferCard(Offer());
    vm.OpenGalleryCommand.Execute(card);
    Check(vm.IsGalleryOpen && !vm.IsGalleryClosed, "Gallery not opened");
    Equal(card.PhotoUrls[0], vm.GalleryPhotoUrl);
    Check(!vm.PreviousPhotoCommand.CanExecute(null) && vm.NextPhotoCommand.CanExecute(null), "First-photo bounds wrong");
    vm.PreviousPhotoCommand.Execute(null);
    Equal(0, vm.PhotoIndex);
    vm.NextPhotoCommand.Execute(null);
    Equal(card.PhotoUrls[1], vm.GalleryPhotoUrl);
    Check(!vm.NextPhotoCommand.CanExecute(null) && vm.PreviousPhotoCommand.CanExecute(null), "Last-photo bounds wrong");
    vm.NextPhotoCommand.Execute(null);
    Equal(1, vm.PhotoIndex);
    vm.CloseGalleryCommand.Execute(null);
    Check(vm.IsGalleryClosed && vm.GalleryPhotoUrl is null, "Gallery failed to close");
    Equal(0, nav.Opened.Count);
    vm.OpenGalleryCommand.Execute(new ApartmentOfferCard(Offer() with { PhotoUrls = [] }));
    Check(vm.IsGalleryClosed, "Empty gallery opened");
    return Task.CompletedTask;
});

Test("External link command handles browser failures and back navigation", async () =>
{
    var nav = new Navigation { OpenResult = false };
    var vm = new ResultsViewModel(nav);
    var card = new ApartmentOfferCard(Offer());
    await vm.OpenListingCommand.ExecuteAsync(card);
    Equal(card.ListingUrl, nav.Opened.Single());
    Check(vm.HasError, "Browser failure hidden");
    nav.OpenResult = true;
    await vm.OpenListingCommand.ExecuteAsync(card);
    Check(!vm.HasError, "Old browser failure retained");
    await vm.GoBackCommand.ExecuteAsync(null);
    Equal(1, nav.BackCalls);
});

Test("Cards never invent totals and retain a confirmed inclusive amount without breakdown", () =>
{
    var unconfirmed = new ApartmentOfferCard(Offer() with { RentPrice = 2800m, Czynsz = 600m, RentPlusCzynsz = null });
    Check(!unconfirmed.IsTotalConfirmed && !unconfirmed.TotalPriceText.Contains("3400"), "UI guessed total");
    var inclusive = new ApartmentOfferCard(Offer() with { RentPrice = null, Czynsz = null, RentPlusCzynsz = 3400m });
    Check(inclusive.IsTotalConfirmed && !inclusive.TotalPriceText.Contains("niepotwierdz"), "Known total hidden");
    var card = new ApartmentOfferCard(Offer() with { PhotoUrls = ["", "https://images.example/a.jpg", "https://images.example/a.jpg"] });
    Equal(1, card.PhotoUrls.Count);
    Check(!card.HasMultiplePhotos, "Duplicate photos counted");
    return Task.CompletedTask;
});

Test("Photo transport returns image bytes without an API authorization header", async () =>
{
    var handler = new Handler(request =>
    {
        Check(request.Headers.Authorization is null, "API key leaked to photo host");
        return ImageResponse([1, 2, 3]);
    });
    using var http = new HttpClient(handler);
    var bytes = await new PhotoDownloadService(http).DownloadAsync("https://images.example/a.jpg");
    Check(bytes.SequenceEqual(new byte[] { 1, 2, 3 }), "Image bytes changed");
});

Test("Missing images and HTML pages fail cleanly for the placeholder UI", async () =>
{
    using var missing = new HttpClient(new Handler(_ => new(HttpStatusCode.NotFound)));
    await Throws<HttpRequestException>(() => new PhotoDownloadService(missing).DownloadAsync("https://images.example/a.jpg"));
    using var html = new HttpClient(new Handler(_ => new(HttpStatusCode.OK) { Content = new StringContent("<html>Blocked</html>") }));
    await Throws<InvalidDataException>(() => new PhotoDownloadService(html).DownloadAsync("https://images.example/a.jpg"));
});

Test("Empty, oversized and private-host photos are rejected", async () =>
{
    using var empty = new HttpClient(new Handler(_ => ImageResponse([])));
    await Throws<InvalidDataException>(() => new PhotoDownloadService(empty).DownloadAsync("https://images.example/a.jpg"));
    using var large = new HttpClient(new Handler(_ =>
    {
        var response = ImageResponse([1]);
        response.Content.Headers.ContentLength = PhotoDownloadService.MaxImageBytes + 1;
        return response;
    }));
    await Throws<InvalidDataException>(() => new PhotoDownloadService(large).DownloadAsync("https://images.example/a.jpg"));
    var forbidden = new Handler(_ => throw new Exception("Private host was requested"));
    using var http = new HttpClient(forbidden);
    await Throws<ArgumentException>(() => new PhotoDownloadService(http).DownloadAsync("https://127.0.0.1/a.jpg"));
    Equal(0, forbidden.Calls);
});

Test("OLX gallery uses only the canonical listing, JSON-LD and marked gallery images", () =>
{
    const string url = "https://olx.pl/d/oferta/dom-CID3-ID123.html";
    var html = """
        <link rel='canonical' href='https://www.olx.pl/d/oferta/dom-CID3-ID123.html'>
        <meta property='og:image' content='https://images.example/main.jpg'>
        <script type="application/ld+json">{"@type":"Product","url":"https://olx.pl/d/oferta/dom-CID3-ID123.html","image":["https://images.example/1.jpg"]}</script>
        <script type="application/ld+json">{"url":"https://olx.pl/d/oferta/other-ID999.html","image":["https://images.example/wrong.jpg"]}</script>
        <img src='https://images.example/2.jpg?a=1&amp;b=2' data-testid='swiper-image'>
        <img src='https://images.example/recommendation.jpg'>
        """;
    var result = ListingMediaService.ParseHtml(html, url);
    Equal(2, result.Photos.Count);
    Check(result.Photos[1].Contains("a=1&b=2"), "HTML entities not decoded");
    Check(result.Photos.All(p => !p.Contains("wrong") && !p.Contains("recommendation")), "Unrelated listing photos leaked");
    Equal(0, ListingMediaService.ParseHtml(html, "https://olx.pl/d/oferta/other-ID777.html").Photos.Count);
    return Task.CompletedTask;
});

Test("Otodom gallery comes from the current ad and handles expired listings", () =>
{
    var html = """
        <script id="__NEXT_DATA__" type="application/json">{"props":{"pageProps":{"ad":{"url":"/pl/oferta/dom-ID42","shouldShowExpiredAdPage":false,"images":[{"url":"https://images.example/1.jpg"},{"url":"https://images.example/2.jpg"}]},"recommendations":{"images":[{"url":"https://images.example/wrong.jpg"}]}}}}</script>
        """;
    var media = ListingMediaService.ParseHtml(html, "https://www.otodom.pl/pl/oferta/dom-ID42");
    Equal(2, media.Photos.Count);
    Check(!media.IsUnavailable, "Active listing rejected");
    Check(ListingMediaService.ParseHtml(html.Replace(":false", ":true"), "https://otodom.pl/pl/oferta/dom-ID42").IsUnavailable, "Expired ad retained");
    return Task.CompletedTask;
});

Test("Metadata fallback needs matching canonical URL and rejects private photos", () =>
{
    const string url = "https://olx.pl/d/oferta/dom-ID1.html";
    var html = "<meta property='og:image' content='https://images.example/a.jpg'>";
    Equal(0, ListingMediaService.ParseHtml(html, url).Photos.Count);
    html += "<link href='https://olx.pl/d/oferta/dom-ID1.html' rel='canonical'>";
    Equal(1, ListingMediaService.ParseHtml(html, url).Photos.Count);
    Equal(0, ListingMediaService.ParseHtml(html.Replace("images.example", "localhost"), url).Photos.Count);
    return Task.CompletedTask;
});

Test("Listing 410 is removed; access denial leaves availability unknown", async () =>
{
    using var gone = new HttpClient(new Handler(_ => new(HttpStatusCode.Gone)));
    Check((await new ListingMediaService(gone).GetAsync("https://olx.pl/d/oferta/dom-ID1.html")).IsUnavailable, "Gone listing retained");
    using var denied = new HttpClient(new Handler(_ => new(HttpStatusCode.Forbidden)));
    Check(!(await new ListingMediaService(denied).GetAsync("https://olx.pl/d/oferta/dom-ID1.html")).IsUnavailable, "Access denial called deletion");
});

Test("Image redirects are followed without credentials; private redirects are blocked", async () =>
{
    var handler = new Handler(request =>
    {
        Check(request.Headers.Authorization is null, "Photo redirect leaked credentials");
        return request.RequestUri!.AbsolutePath == "/a.jpg"
            ? new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://images.example/b.jpg") } }
            : ImageResponse([1, 2, 3]);
    });
    using var http = new HttpClient(handler);
    Equal(3, (await new PhotoDownloadService(http).DownloadAsync("https://images.example/a.jpg")).Length);
    Equal(2, handler.Calls);
    using var bad = new HttpClient(new Handler(_ => new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://127.0.0.1/a.jpg") } }));
    await Throws<HttpRequestException>(() => new PhotoDownloadService(bad).DownloadAsync("https://images.example/a.jpg"));
});

Test("A listing redirect cannot substitute a different offer", async () =>
{
    var handler = new Handler(_ => new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://olx.pl/d/oferta/other-ID99.html") } });
    using var http = new HttpClient(handler);
    var result = await new ListingMediaService(http).GetAsync("https://olx.pl/d/oferta/dom-ID1.html");
    Equal(0, result.Photos.Count);
    Equal(1, handler.Calls);
});

Test("OLX state extends the gallery without executing JavaScript", () =>
{
    const string url = "https://olx.pl/d/oferta/dom-ID1.html";
    var state = System.Text.Json.JsonSerializer.Serialize(new { ad = new { ad = new { url, isActive = true,
        photos = new[] { "https://images.example/1.jpg", "https://images.example/2.jpg" } } } });
    var html = "<link rel='canonical' href='" + url + "'><script>window.__PRERENDERED_STATE__ = "
        + System.Text.Json.JsonSerializer.Serialize(state) + ";</script>";
    Equal(2, ListingMediaService.ParseHtml(html, url).Photos.Count);
    var expired = state.Replace(":true", ":false");
    Check(ListingMediaService.ParseHtml("<link rel='canonical' href='" + url + "'><script>window.__PRERENDERED_STATE__ = "
        + System.Text.Json.JsonSerializer.Serialize(expired) + ";</script>", url).IsUnavailable, "Expired state ignored");
    return Task.CompletedTask;
});

var failures = 0;
foreach (var (name, run) in tests)
{
    try { await run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception error) { failures++; Console.WriteLine($"FAIL {name}: {error}"); }
}
Console.WriteLine($"{tests.Count - failures}/{tests.Count} UI/transport tests passed.");
return failures == 0 ? 0 : 1;

static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}"); }
static async Task Throws<T>(Func<Task> run) where T : Exception
{
    try { await run(); } catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}");
}
static ApartmentOffer Offer(int rank = 1) => new()
{
    Id = $"otodom:ID{rank}", Rank = rank, Title = $"Apartment {rank}", SourceKey = "otodom",
    ListingUrl = $"https://www.otodom.pl/pl/oferta/test-ID{rank}", RelevanceScore = 90,
    PhotoUrls = ["https://images.example/1.jpg", "https://images.example/2.jpg"]
};
static ApartmentSearchResult Result(IReadOnlyList<ApartmentOffer> offers, IReadOnlyList<string>? warnings = null)
    => new("Krakow", offers, warnings ?? [], DateTimeOffset.UtcNow);
static HttpResponseMessage ImageResponse(byte[] bytes)
{
    var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
    response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
    return response;
}
sealed class Search(Func<string, CancellationToken, Task<ApartmentSearchResult>> run) : IApartmentSearchService
{
    public Task<ApartmentSearchResult> SearchAsync(string query, CancellationToken cancellationToken = default) => run(query, cancellationToken);
}
sealed class Navigation : IAppNavigation
{
    public ApartmentSearchResult? Result { get; private set; }
    public List<string> Opened { get; } = [];
    public bool OpenResult { get; set; } = true;
    public int BackCalls { get; private set; }
    public Task ShowResultsAsync(ApartmentSearchResult result) { Result = result; return Task.CompletedTask; }
    public Task GoBackAsync() { BackCalls++; return Task.CompletedTask; }
    public Task<bool> OpenListingAsync(string url) { Opened.Add(url); return Task.FromResult(OpenResult); }
}
sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        return Task.FromResult(respond(request));
    }
}
