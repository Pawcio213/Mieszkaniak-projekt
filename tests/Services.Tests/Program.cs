using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Projekt_grupowy.Services;

if (args.FirstOrDefault() == "--live")
{
    if (args.Length != 2) throw new ArgumentException("Użycie: --live \"miasto i wymagania\"");
    using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
    using var publicHttp = PublicWeb.CreateClient();
    var service = new OpenAiService(http, new EnvironmentKey(), OpenAiOptions.FromEnvironment(), new(), new ListingMediaService(publicHttp));
    var result = await service.SearchAsync(args[1]);
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    return 0;
}

var tests = new List<(string Name, Func<Task> Run)>();
void Test(string name, Func<Task> run) => tests.Add((name, run));

Test("POST Responses: required live web search, domain filters, schema and no key in body", async () =>
{
    using var fixture = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([Offer(1)]))));
    var result = await fixture.Service.SearchAsync("  Kraków, do 4000 zł z czynszem  ");
    Equal(1, result.Offers.Count);
    Equal("Kraków, do 4000 zł z czynszem", result.Query);
    var call = fixture.Handler.Calls.Single();
    Equal("https://api.openai.com/v1/responses", call.Url);
    Equal("POST", call.Method);
    Equal("Bearer test-key-not-real", call.Authorization);
    Check(!call.Body.Contains("test-key-not-real"), "Key leaked into JSON");
    using var body = JsonDocument.Parse(call.Body);
    var root = body.RootElement;
    Equal("required", root.GetProperty("tool_choice").GetString());
    Check(!root.GetProperty("store").GetBoolean(), "Responses must not be stored");
    var tool = root.GetProperty("tools")[0];
    Equal("web_search", tool.GetProperty("type").GetString());
    Check(tool.GetProperty("external_web_access").GetBoolean(), "Live web access required");
    Equal(2, tool.GetProperty("filters").GetProperty("allowed_domains").GetArrayLength());
    Equal("json_schema", root.GetProperty("text").GetProperty("format").GetProperty("type").GetString());
    Check(root.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean(), "Strict schema required");
    Equal(3450m, result.Offers[0].RentPlusCzynsz);
    Equal("otodom", result.Offers[0].SourceKey);
});

Test("Sort, deduplicate tracking URLs, cap at five and assign consecutive ranks", async () =>
{
    var offers = Enumerable.Range(1, 7).Select(n => Offer(n, score: 70 + n)).ToList();
    offers.Add(Offer(7, score: 99, url: Url(7) + "?utm_source=test#photo"));
    using var f = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse(offers))));
    var result = await f.Service.SearchAsync("Warszawa");
    Equal(5, result.Offers.Count);
    Equal("otodom:ID7", result.Offers[0].Id);
    Equal(99, result.Offers[0].RelevanceScore);
    Check(result.Offers.Select(o => o.Rank).SequenceEqual([1, 2, 3, 4, 5]), "Wrong ranks");
    Equal(5, result.Offers.Select(o => o.Id).Distinct().Count());
    Check(result.Offers.All(o => !o.ListingUrl.Contains('?')), "Tracking query retained");
});

Test("Unknown czynsz stays null, never a zero or an invented total", async () =>
{
    using var f = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([Offer(1, fee: null)]))));
    var offer = (await f.Service.SearchAsync("Kraków")).Offers.Single();
    Equal<decimal?>(null, offer.Czynsz);
    Equal<decimal?>(null, offer.RentPlusCzynsz);
    Equal(2800m, offer.RentPrice);
});

Test("Included czynsz is not counted twice, including when its breakdown is unknown", () =>
{
    var service = new AnalizaService();
    var known = service.CalculateCosts(3450m, 650m, true);
    Equal(2800m, known.RentPrice);
    Equal(3450m, known.RentPlusCzynsz);
    var unknown = service.CalculateCosts(3450m, null, true);
    Equal<decimal?>(null, unknown.RentPrice);
    Equal(3450m, unknown.RentPlusCzynsz);
    Equal<decimal?>(null, service.CalculateCosts(2800m, 650m, null).RentPlusCzynsz);
    Equal(2800m, service.CalculateCosts(2800m, 0m, false).RentPlusCzynsz);
    Equal<decimal?>(null, service.CalculateCosts(null, 650m, false).RentPlusCzynsz);
    return Task.CompletedTask;
});

Test("Zero/negative/missing area has no price-per-square-metre; decimal rounding", () =>
{
    var a = new AnalizaService();
    foreach (decimal? area in new decimal?[] { null, 0m, -1m })
        Equal<decimal?>(null, a.CalculatePricePerSquareMeter(3000m, area));
    Equal<decimal?>(null, a.CalculatePricePerSquareMeter(null, 40m));
    Equal(82.14m, a.CalculatePricePerSquareMeter(3450m, 42m));
    Equal<decimal?>(null, a.CalculatePricePerSquareMeter(-100m, 40m));
    return Task.CompletedTask;
});

Test("Reject invalid areas, negative fees and impossible included fees", async () =>
{
    using var f = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([
        Offer(1, area: 0), Offer(2, fee: -2), Offer(3, fee: 5000, included: true), Offer(4)
    ]))));
    var result = await f.Service.SearchAsync("Kraków");
    Equal(1, result.Offers.Count);
    Equal("otodom:ID4", result.Offers[0].Id);
    Check(result.Warnings.Any(w => w.Contains("pominięto")), "Missing validation warning");
});

Test("Fewer than five real results stay fewer; empty search is not an error", async () =>
{
    using var one = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([Offer(1)]))));
    Equal(1, (await one.Service.SearchAsync("Kraków")).Offers.Count);
    using var empty = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([]))));
    var result = await empty.Service.SearchAsync("Kraków");
    Equal(0, result.Offers.Count);
    Check(result.Warnings.Count > 0, "Empty search needs an explanation");
});

Test("Mandatory-criteria failures are excluded", async () =>
{
    var rejected = Offer(1);
    rejected["meets_required_criteria"] = false;
    using var f = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([rejected]))));
    Equal(0, (await f.Service.SearchAsync("Kraków, z kotem")).Offers.Count);
});

Test("Fabricated listing URL without matching tool evidence fails visibly", async () =>
{
    using var f = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([Offer(1)], sources: [Url(2)]))));
    await Error(SearchError.InvalidResponse, () => f.Service.SearchAsync("Kraków"));
});

Test("Missing web search cannot silently pass as a valid empty result", async () =>
{
    using var f = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([], searched: false))));
    await Error(SearchError.InvalidResponse, () => f.Service.SearchAsync("Kraków"));
});

Test("Allow only listing pages on supported hosts; reject deceptive or local URLs", () =>
{
    foreach (var url in new[]
    {
        "https://otodom.pl.attacker.example/pl/oferta/test-ID1.html", "http://otodom.pl/pl/oferta/test-ID1.html",
        "https://otodom.pl/pl/wyniki/wynajem/mieszkanie", "https://127.0.0.1/pl/oferta/test-ID1.html",
        "https://username@otodom.pl/pl/oferta/test-ID1.html", "https://otodom.pl:444/pl/oferta/test-ID1.html",
        "https://otodom.pl/pl/oferta/", "file:///C:/test.jpg"
    }) Check(ListingUrls.Parse(url) is null, "Unsafe/non-listing URL accepted: " + url);
    Equal("olx", ListingUrls.Parse("https://www.olx.pl/d/oferta/mieszkanie-IDabc.html")?.SourceKey);
    Check(!ListingUrls.TryPublicHttps("https://host.local/a.jpg", out _), "Local image accepted");
    return Task.CompletedTask;
});

Test("Photo provenance: only exact source listing images are sent to vision", async () =>
{
    var images = new[]
    {
        (Url(1), "https://images.example.com/one.jpg"),
        (Url(2), "https://images.example.com/two.jpg"),
        (Url(99), "https://images.example.com/unrelated.jpg"),
        (Url(1), "http://127.0.0.1/private.jpg"),
        (Url(1), "https://images.example.com/one.jpg")
    };
    using var f = new Fixture((_, call, _) => Task.FromResult(Json(call == 1
        ? SearchResponse([Offer(1, score: 80), Offer(2, score: 90)], images: images)
        : AssessmentResponse([(1, 99, "Widoczne zadbane wnętrze."), (2, 60, "Widoczne zużycie mebli.")]))));
    var result = await f.Service.SearchAsync("Kraków, zadbane wnętrze");
    Equal(2, f.Handler.Calls.Count);
    Equal("otodom:ID1", result.Offers[0].Id);
    Equal("Widoczne zadbane wnętrze.", result.Offers[0].PhotoAssessment);
    Equal(3450m, result.Offers[0].RentPlusCzynsz);
    Equal(1, result.Offers[0].PhotoUrls.Count);
    using var request = JsonDocument.Parse(f.Handler.Calls[1].Body);
    var content = request.RootElement.GetProperty("input")[0].GetProperty("content");
    var sentImages = content.EnumerateArray().Where(e => e.GetProperty("type").GetString() == "input_image").ToArray();
    Equal(2, sentImages.Length);
    Check(sentImages.All(i => !i.GetProperty("image_url").GetString()!.Contains("unrelated")), "Wrong listing photo sent");
    Check(!request.RootElement.TryGetProperty("tools", out _), "Assessment must not perform another web search");
});

Test("No photos: one API call, empty gallery and no fabricated visual assessment", async () =>
{
    using var f = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([Offer(1)]))));
    var result = await f.Service.SearchAsync("Kraków");
    Equal(1, f.Handler.Calls.Count);
    Equal(0, result.Offers[0].PhotoUrls.Count);
    Equal<string?>(null, result.Offers[0].PhotoAssessment);
    Check(result.Warnings.Any(w => w.Contains("Brak zdjęć")), "Missing photo warning");
});

Test("Image download failure preserves textual results and reports partial success", async () =>
{
    using var f = new Fixture((_, n, _) => Task.FromResult(n == 1
        ? Json(SearchResponse([Offer(1)], images: [(Url(1), "https://images.example.com/a.jpg")]))
        : Json("{\"error\":{\"code\":\"invalid_image_url\"}}", HttpStatusCode.BadRequest)));
    var result = await f.Service.SearchAsync("Kraków");
    Equal(1, result.Offers.Count);
    Equal<string?>(null, result.Offers[0].PhotoAssessment);
    Check(result.Warnings.Any(w => w.Contains("Nie udało się ocenić")), "Missing partial success warning");
});

Test("Foreign/duplicate assessment IDs cannot replace searched listings", async () =>
{
    using var f = new Fixture((_, n, _) => Task.FromResult(Json(n == 1
        ? SearchResponse([Offer(1)], images: [(Url(1), "https://images.example.com/a.jpg")])
        : AssessmentResponse([(99, 100, "Fałszywa ocena")]))));
    var result = await f.Service.SearchAsync("Kraków");
    Equal("otodom:ID1", result.Offers[0].Id);
    Equal(80, result.Offers[0].RelevanceScore);
    Equal<string?>(null, result.Offers[0].PhotoAssessment);
});

Test("Invalid JSON, missing fields, missing output and malformed envelopes are errors", async () =>
{
    foreach (var response in new[] { "not json", "[]", "{}", TextResponse("[]"), TextResponse("{\"offers\":null}"),
        TextResponse("{\"offers\":[{\"title\":\"incomplete\"}]}"), "{\"status\":\"completed\",\"output\":[]}" })
    {
        using var f = new Fixture((_, _, _) => Task.FromResult(Json(response)));
        await Error(SearchError.InvalidResponse, () => f.Service.SearchAsync("Kraków"));
    }
});

Test("Truncated response and model refusal have distinct errors", async () =>
{
    using var incomplete = new Fixture((_, _, _) => Task.FromResult(Json("{\"status\":\"incomplete\",\"output\":[]}")));
    await Error(SearchError.IncompleteResponse, () => incomplete.Service.SearchAsync("Kraków"));
    using var refusal = new Fixture((_, _, _) => Task.FromResult(Json("{\"status\":\"completed\",\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"refusal\",\"refusal\":\"no\"}]}]}")));
    await Error(SearchError.Refused, () => refusal.Service.SearchAsync("Kraków"));
});

foreach (var (status, error) in new[]
{
    (HttpStatusCode.Unauthorized, SearchError.Authentication), (HttpStatusCode.Forbidden, SearchError.AccessDenied),
    (HttpStatusCode.TooManyRequests, SearchError.RateLimit), (HttpStatusCode.BadRequest, SearchError.InvalidRequest),
    (HttpStatusCode.ServiceUnavailable, SearchError.ProviderUnavailable)
})
{
    Test($"HTTP {(int)status} maps to a safe {error} message without secrets", async () =>
    {
        using var f = new Fixture((_, _, _) => Task.FromResult(Json("{\"error\":{\"message\":\"test-key-not-real PRIVATE REQUEST\"}}", status)));
        var exception = await Error(error, () => f.Service.SearchAsync("Kraków"));
        Check(!exception.ToString().Contains("test-key-not-real") && !exception.ToString().Contains("PRIVATE REQUEST"), "Provider body leaked");
        Equal(1, f.Handler.Calls.Count);
    });
}

Test("Quota exhaustion is not retried", async () =>
{
    using var f = new Fixture((_, _, _) => Task.FromResult(Json("{\"error\":{\"code\":\"insufficient_quota\"}}", HttpStatusCode.TooManyRequests)), new() { MaxRetries = 2 });
    await Error(SearchError.QuotaExceeded, () => f.Service.SearchAsync("Kraków"));
    Equal(1, f.Handler.Calls.Count);
});

Test("Rate-limit retry is bounded and honours Retry-After", async () =>
{
    using var f = new Fixture((_, n, _) =>
    {
        var response = n == 1 ? Json("{}", HttpStatusCode.TooManyRequests) : Json(SearchResponse([Offer(1)]));
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
        return Task.FromResult(response);
    }, new() { MaxRetries = 1 });
    Equal(1, (await f.Service.SearchAsync("Kraków")).Offers.Count);
    Equal(2, f.Handler.Calls.Count);
    using var longDelay = new Fixture((_, _, _) =>
    {
        var response = Json("{}", HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
        return Task.FromResult(response);
    }, new() { MaxRetries = 2 });
    await Error(SearchError.RateLimit, () => longDelay.Service.SearchAsync("Kraków"));
    Equal(1, longDelay.Handler.Calls.Count);
});

Test("Network interruption has a distinct error and no automatic paid retry", async () =>
{
    using var f = new Fixture((_, _, _) => throw new HttpRequestException("private URL"), new() { MaxRetries = 2 });
    await Error(SearchError.Network, () => f.Service.SearchAsync("Kraków"));
    Equal(1, f.Handler.Calls.Count);
});

Test("Request timeout becomes a user-facing timeout", async () =>
{
    using var f = new Fixture(async (_, _, ct) => { await Task.Delay(Timeout.Infinite, ct); return Json("{}"); },
        new() { RequestTimeout = TimeSpan.FromMilliseconds(30), SearchTimeout = TimeSpan.FromSeconds(1) });
    await Error(SearchError.Timeout, () => f.Service.SearchAsync("Kraków"));
});

Test("User cancellation remains cancellation during search and photo assessment", async () =>
{
    foreach (var withPhotos in new[] { false, true })
    {
        using var cts = new CancellationTokenSource();
        using var f = new Fixture(async (_, n, ct) =>
        {
            if (withPhotos && n == 1) return Json(SearchResponse([Offer(1)], images: [(Url(1), "https://images.example.com/a.jpg")]));
            cts.Cancel();
            await Task.Delay(Timeout.Infinite, ct);
            return Json("{}");
        });
        try { await f.Service.SearchAsync("Kraków", cts.Token); throw new Exception("Cancellation swallowed"); }
        catch (OperationCanceledException) { }
    }
});

Test("Malformed HTTP error bodies are safely mapped", async () =>
{
    foreach (var body in new[] { "[]", "null", "not JSON" })
    {
        using var f = new Fixture((_, _, _) => Task.FromResult(Json(body, HttpStatusCode.BadRequest)));
        await Error(SearchError.InvalidRequest, () => f.Service.SearchAsync("Kraków"));
    }
});

Test("Gallery retains source photos while vision receives a bounded subset", async () =>
{
    var photos = Enumerable.Range(1, 7).Select(n => (Url(1), $"https://images.example.com/photo{n}.jpg"));
    using var f = new Fixture((_, n, _) => Task.FromResult(Json(n == 1
        ? SearchResponse([Offer(1)], images: photos) : AssessmentResponse([(1, 90, "Widoczny stan dobry.")]))));
    var result = await f.Service.SearchAsync("Kraków");
    Equal(7, result.Offers.Single().PhotoUrls.Count);
    using var request = JsonDocument.Parse(f.Handler.Calls[1].Body);
    Equal(3, request.RootElement.GetProperty("input")[0].GetProperty("content").EnumerateArray()
        .Count(e => e.GetProperty("type").GetString() == "input_image"));
});

Test("Extreme numeric values do not crash cost-per-area calculation", () =>
{
    Equal<decimal?>(null, new AnalizaService().CalculatePricePerSquareMeter(decimal.MaxValue, 0.00001m));
    return Task.CompletedTask;
});

Test("No key and empty query make no HTTP calls", async () =>
{
    using var f = new Fixture((_, _, _) => throw new Exception("Must not call HTTP"), key: null);
    await Error(SearchError.MissingApiKey, () => f.Service.SearchAsync("Kraków"));
    try { await f.Service.SearchAsync("  "); throw new Exception("Empty input accepted"); }
    catch (ArgumentException) { }
    Equal(0, f.Handler.Calls.Count);
});

Test("Listing metadata supplies photos even when web image search returns none", async () =>
{
    using var f = new Fixture((_, n, _) => Task.FromResult(Json(n == 1 ? SearchResponse([Offer(1)])
        : AssessmentResponse([(1, 85, "Jasny salon.")]))));
    var service = new OpenAiService(f.Http, new FixedKey("test-key-not-real"), new() { MaxRetries = 0 }, new(),
        new MediaProvider((_, _) => Task.FromResult(new ListingMedia(["https://images.example/real.jpg"]))));
    var result = await service.SearchAsync("Krakow");
    Equal(1, result.Offers[0].PhotoUrls.Count);
    Equal("Jasny salon.", result.Offers[0].PhotoAssessment);
    Equal(2, f.Handler.Calls.Count);
});

Test("Deleted listings are excluded before vision and ranking", async () =>
{
    using var f = new Fixture((_, _, _) => Task.FromResult(Json(SearchResponse([Offer(1), Offer(2)]))));
    var service = new OpenAiService(f.Http, new FixedKey("test-key-not-real"), new() { MaxRetries = 0 }, new(),
        new MediaProvider((url, _) => Task.FromResult(new ListingMedia([], url.Contains("ID1")))));
    var result = await service.SearchAsync("Krakow");
    Equal(1, result.Offers.Count);
    Equal("otodom:ID2", result.Offers[0].Id);
    Check(result.Warnings.Any(w => w.Contains("usunięte")), "Deletion warning missing");
});

var failures = 0;
foreach (var (name, run) in tests)
{
    try { await run(); Console.WriteLine("PASS " + name); }
    catch (Exception exception) { failures++; Console.WriteLine("FAIL " + name + "\n" + exception); }
}
Console.WriteLine($"\n{tests.Count - failures}/{tests.Count} passed.");
return failures == 0 ? 0 : 1;

static string Url(int id) => $"https://www.otodom.pl/pl/oferta/mieszkanie-ID{id}.html";

static Dictionary<string, object?> Offer(int id, int score = 80, decimal? price = 2800m,
    decimal? fee = 650m, bool? included = false, decimal? area = 42m, string? url = null) => new()
{
    ["listing_url"] = url ?? Url(id), ["title"] = $"Mieszkanie {id}", ["advertised_price"] = price,
    ["czynsz"] = fee, ["price_includes_czynsz"] = included, ["area_m2"] = area,
    ["relevance_score"] = score, ["relevance_explanation"] = "Pasuje do wymagań.",
    ["price_note"] = null, ["meets_required_criteria"] = true
};

static string SearchResponse(IEnumerable<Dictionary<string, object?>> candidates, string[]? sources = null,
    bool searched = true, IEnumerable<(string Source, string Image)>? images = null)
{
    var offers = candidates.ToArray();
    var output = new List<object>();
    if (searched) output.Add(new
    {
        type = "web_search_call", status = "completed",
        action = new { type = "search", sources = (sources ?? offers.Select(o => (string)o["listing_url"]!).ToArray()).Select(u => new { type = "url", url = u }) },
        results = (images ?? []).Select(i => new { type = "image_result", source_website_url = i.Source, image_url = i.Image })
    });
    output.Add(new { type = "message", content = new[] { new { type = "output_text", text = JsonSerializer.Serialize(new { offers }), annotations = System.Array.Empty<object>() } } });
    return JsonSerializer.Serialize(new { status = "completed", output });
}

static string TextResponse(string text) => JsonSerializer.Serialize(new
{
    status = "completed", output = new[] { new { type = "message", content = new[] { new { type = "output_text", text } } } }
});

static string AssessmentResponse(IEnumerable<(int Id, int Score, string? Photo)> values) => TextResponse(JsonSerializer.Serialize(new
{
    assessments = values.Select(v => new { id = $"otodom:ID{v.Id}", relevance_score = v.Score,
        relevance_explanation = "Dopasowanie po analizie zdjęć.", photo_assessment = v.Photo })
}));

static HttpResponseMessage Json(string content, HttpStatusCode status = HttpStatusCode.OK) =>
    new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };

static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; received {actual}");
}
static async Task<ApartmentSearchException> Error(SearchError expected, Func<Task> action)
{
    try { await action(); }
    catch (ApartmentSearchException exception) { Equal(expected, exception.Error); return exception; }
    throw new Exception($"Expected {expected} exception");
}

sealed class Fixture : IDisposable
{
    public RecordingHandler Handler { get; }
    public HttpClient Http { get; }
    public OpenAiService Service { get; }
    public Fixture(Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> respond,
        OpenAiOptions? options = null, string? key = "test-key-not-real")
    {
        Handler = new(respond);
        Http = new(Handler) { Timeout = Timeout.InfiniteTimeSpan };
        Service = new(Http, new FixedKey(key), options ?? new() { MaxRetries = 0 }, new());
    }
    public void Dispose() => Http.Dispose();
}

sealed record RecordedCall(string Url, string Method, string? Authorization, string Body);
sealed class RecordingHandler(Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public List<RecordedCall> Calls { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls.Add(new(request.RequestUri!.AbsoluteUri, request.Method.Method, request.Headers.Authorization?.ToString(),
            await request.Content!.ReadAsStringAsync(cancellationToken)));
        return await respond(request, Calls.Count, cancellationToken);
    }
}
sealed class FixedKey(string? key) : IOpenAiKeyProvider
{
    public Task<string?> GetApiKeyAsync(CancellationToken cancellationToken = default) => Task.FromResult(key);
}
sealed class EnvironmentKey : IOpenAiKeyProvider
{
    public Task<string?> GetApiKeyAsync(CancellationToken cancellationToken = default) => Task.FromResult(Environment.GetEnvironmentVariable("OPENAI_API_KEY"));
}

sealed class MediaProvider(Func<string, CancellationToken, Task<ListingMedia>> get) : IListingMediaProvider
{
    public Task<ListingMedia> GetAsync(string url, CancellationToken cancellationToken = default) => get(url, cancellationToken);
}
