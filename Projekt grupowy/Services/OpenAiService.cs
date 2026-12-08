using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Projekt_grupowy.Models;

namespace Projekt_grupowy.Services;

public sealed class OpenAiService : IApartmentSearchService
{
    private static readonly Uri Endpoint = new("https://api.openai.com/v1/responses");
    private readonly HttpClient _http;
    private readonly IOpenAiKeyProvider _keys;
    private readonly OpenAiOptions _options;
    private readonly AnalizaService _analiza;
    private readonly IListingMediaProvider? _listingMedia;

    public OpenAiService(HttpClient http, IOpenAiKeyProvider keys, OpenAiOptions options, AnalizaService analiza,
        IListingMediaProvider? listingMedia = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(analiza);
        options.Validate();
        (_http, _keys, _options, _analiza) = (http, keys, options, analiza);
        _listingMedia = listingMedia;
    }

    public async Task<ApartmentSearchResult> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 6000)
            throw new ArgumentException("Wpisz wymagania dotyczące mieszkania (maksymalnie 6000 znaków).", nameof(query));
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_options.SearchTimeout);
        try
        {
            return await SearchCoreAsync(query.Trim(), deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApartmentSearchException(SearchError.Timeout, "Wyszukiwanie trwało zbyt długo. Spróbuj zawęzić zapytanie.");
        }
    }

    private async Task<ApartmentSearchResult> SearchCoreAsync(string query, CancellationToken cancellationToken)
    {
        string? key;
        try
        {
            key = await _keys.GetApiKeyAsync(cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            throw new ApartmentSearchException(SearchError.CredentialStorage, "Nie udało się odczytać klucza API z urządzenia.");
        }
        if (string.IsNullOrWhiteSpace(key) || key.Any(char.IsWhiteSpace))
            throw new ApartmentSearchException(SearchError.MissingApiKey, "Ustaw własny klucz OpenAI API przed rozpoczęciem wyszukiwania.");

        var searchedAt = DateTimeOffset.UtcNow;
        var searchReply = await SendAsync(OpenAiRequests.Search(query, _options, searchedAt), key, cancellationToken).ConfigureAwait(false);
        var payload = OpenAiWire.Deserialize<SearchPayload>(searchReply.Text);
        if (payload.Offers is null || payload.Offers.Count > _options.MaxCandidates) throw OpenAiWire.InvalidResponse();
        var (sources, photos) = ReadEvidence(searchReply.Root);
        var warnings = new List<string>();
        var offers = Normalize(payload.Offers, sources, photos, warnings);
        if (_listingMedia is not null)
        {
            using var slots = new SemaphoreSlim(3);
            var enriched = await Task.WhenAll(offers.Select(async offer =>
            {
                await slots.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var media = await _listingMedia.GetAsync(offer.ListingUrl, cancellationToken).ConfigureAwait(false);
                    return media.IsUnavailable ? null : offer with
                    {
                        PhotoUrls = media.Photos.Concat(offer.PhotoUrls).Distinct(StringComparer.Ordinal).Take(20).ToList()
                    };
                }
                finally { slots.Release(); }
            })).ConfigureAwait(false);
            if (enriched.Any(o => o is null)) warnings.Add("Pominięto ogłoszenia usunięte z portalu. Wyniki wyszukiwarki mogą być nieaktualne.");
            offers = enriched.OfType<ApartmentOffer>().ToList();
        }

        if (_options.AnalyzePhotos && offers.Any(o => o.PhotoUrls.Count > 0))
        {
            try
            {
                var reply = await SendAsync(OpenAiRequests.Assess(query, offers, _options), key, cancellationToken).ConfigureAwait(false);
                offers = ApplyAssessments(offers, OpenAiWire.Deserialize<AssessmentPayload>(reply.Text));
            }
            catch (ApartmentSearchException)
            {
                // Zachowaj potwierdzone wyniki tekstowe, ale nigdy nie udawaj udanej oceny zdjęć.
                cancellationToken.ThrowIfCancellationRequested();
                warnings.Add("Nie udało się ocenić zdjęć. Ranking opiera się na treści ogłoszeń.");
            }
        }
        else if (offers.Count > 0)
        {
            warnings.Add(_options.AnalyzePhotos
                ? "Brak zdjęć z potwierdzonym powiązaniem z ogłoszeniami. Ranking opiera się na ich treści."
                : "Ocena zdjęć jest wyłączona. Ranking opiera się na treści ogłoszeń.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var ranked = offers.OrderByDescending(o => o.RelevanceScore)
            .ThenBy(o => o.RentPlusCzynsz ?? decimal.MaxValue)
            .ThenBy(o => o.Id, StringComparer.Ordinal)
            .Take(5).Select((offer, index) => offer with { Rank = index + 1 }).ToList();
        if (ranked.Count == 0)
            warnings.Add("Nie znaleziono potwierdzonych ofert spełniających wymagania. Podaj miasto lub zmień kryteria.");
        else if (ranked.Count < 5)
            warnings.Add($"Znaleziono {ranked.Count} potwierdzonych ofert. Nie uzupełniamy listy przypadkowymi ogłoszeniami.");
        return new(query, ranked.AsReadOnly(), warnings.AsReadOnly(), searchedAt);
    }

    private List<ApartmentOffer> Normalize(List<SearchCandidate> candidates,
        Dictionary<string, ListingReference> sources, Dictionary<string, List<string>> photos, List<string> warnings)
    {
        var normalized = new List<ApartmentOffer>();
        var rejected = 0;
        foreach (var candidate in candidates)
        {
            if (candidate is null) { rejected++; continue; }
            if (!candidate.MeetsRequiredCriteria) continue;
            var reference = ListingUrls.Parse(candidate.ListingUrl);
            if (reference is null || !sources.TryGetValue(reference.Id, out var source)
                || string.IsNullOrWhiteSpace(candidate.Title) || candidate.Title.Length > 500
                || string.IsNullOrWhiteSpace(candidate.RelevanceExplanation) || candidate.RelevanceExplanation.Length > 2000
                || candidate.RelevanceScore is < 0 or > 100 || candidate.AreaM2 is <= 0
                || candidate.PriceNote?.Length > 2000)
            {
                rejected++;
                continue;
            }

            RentalCosts costs;
            try { costs = _analiza.CalculateCosts(candidate.AdvertisedPrice, candidate.Czynsz, candidate.PriceIncludesCzynsz); }
            catch (Exception ex) when (ex is ArgumentException or OverflowException) { rejected++; continue; }
            normalized.Add(new()
            {
                Id = source.Id,
                Title = candidate.Title.Trim(),
                ListingUrl = source.Url,
                SourceKey = source.SourceKey,
                // Galeria może zawierać więcej zdjęć niż płatna analiza wizualna.
                PhotoUrls = photos.GetValueOrDefault(source.Id)?.Take(20).ToList() ?? [],
                RentPrice = costs.RentPrice,
                Czynsz = costs.Czynsz,
                RentPlusCzynsz = costs.RentPlusCzynsz,
                AreaM2 = candidate.AreaM2,
                RelevanceScore = candidate.RelevanceScore,
                RelevanceExplanation = candidate.RelevanceExplanation.Trim(),
                PriceNote = string.Join(" ", new[] { costs.Note, candidate.PriceNote?.Trim() }.Where(s => !string.IsNullOrEmpty(s)))
            });
        }
        if (rejected > 0 && normalized.Count == 0) throw OpenAiWire.InvalidResponse();
        if (rejected > 0) warnings.Add("Część wyników pominięto z powodu niepotwierdzonych linków lub nieprawidłowych danych.");
        return normalized.OrderByDescending(o => o.RelevanceScore).DistinctBy(o => o.Id).ToList();
    }

    private static (Dictionary<string, ListingReference> Sources, Dictionary<string, List<string>> Photos) ReadEvidence(JsonElement root)
    {
        var sources = new Dictionary<string, ListingReference>(StringComparer.Ordinal);
        var photos = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var searched = false;
        void AddSource(string? url)
        {
            if (ListingUrls.Parse(url) is { } reference) sources.TryAdd(reference.Id, reference);
        }
        foreach (var item in OpenAiWire.Array(root, "output"))
        {
            if (OpenAiWire.String(item, "type") == "web_search_call" && OpenAiWire.String(item, "status") == "completed")
            {
                if (item.TryGetProperty("action", out var action))
                {
                    if (OpenAiWire.String(action, "type") == "search") searched = true;
                    if (OpenAiWire.String(action, "type") == "open_page") AddSource(OpenAiWire.String(action, "url"));
                    foreach (var source in OpenAiWire.Array(action, "sources")) AddSource(OpenAiWire.String(source, "url"));
                }
                foreach (var result in OpenAiWire.Array(item, "results"))
                {
                    if (OpenAiWire.String(result, "type") != "image_result") continue;
                    var source = ListingUrls.Parse(OpenAiWire.String(result, "source_website_url"));
                    if (source is null || !ListingUrls.TryPublicHttps(OpenAiWire.String(result, "image_url"), out var image)) continue;
                    if (!photos.TryGetValue(source.Id, out var list)) photos[source.Id] = list = [];
                    if (!list.Contains(image!.AbsoluteUri, StringComparer.Ordinal)) list.Add(image.AbsoluteUri);
                }
            }
            if (OpenAiWire.String(item, "type") != "message") continue;
            foreach (var content in OpenAiWire.Array(item, "content"))
                foreach (var annotation in OpenAiWire.Array(content, "annotations"))
                    if (OpenAiWire.String(annotation, "type") == "url_citation") AddSource(OpenAiWire.String(annotation, "url"));
        }
        if (!searched) throw OpenAiWire.InvalidResponse();
        return (sources, photos);
    }

    private static List<ApartmentOffer> ApplyAssessments(List<ApartmentOffer> offers, AssessmentPayload payload)
    {
        if (payload.Assessments is null || payload.Assessments.Count != offers.Count) throw OpenAiWire.InvalidResponse();
        var byId = offers.ToDictionary(o => o.Id, StringComparer.Ordinal);
        var assessed = new Dictionary<string, ApartmentOffer>(StringComparer.Ordinal);
        foreach (var assessment in payload.Assessments)
        {
            if (assessment is null || string.IsNullOrWhiteSpace(assessment.Id)
                || !byId.TryGetValue(assessment.Id, out var offer) || assessed.ContainsKey(assessment.Id)
                || assessment.RelevanceScore is < 0 or > 100
                || string.IsNullOrWhiteSpace(assessment.RelevanceExplanation) || assessment.RelevanceExplanation.Length > 2000
                || assessment.PhotoAssessment?.Length > 2000
                || (offer.PhotoUrls.Count == 0 && assessment.PhotoAssessment is not null)) throw OpenAiWire.InvalidResponse();
            assessed.Add(offer.Id, offer with
            {
                RelevanceScore = assessment.RelevanceScore,
                RelevanceExplanation = assessment.RelevanceExplanation.Trim(),
                PhotoAssessment = assessment.PhotoAssessment?.Trim()
            });
        }
        return assessed.Values.ToList();
    }

    private async Task<ProviderReply> SendAsync(object payload, string key, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(payload);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.RequestTimeout);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                var responseBody = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode) return OpenAiWire.ReadReply(responseBody);

                var code = ReadErrorCode(responseBody);
                var error = MapError(response.StatusCode, code);
                var retryable = error.Error == SearchError.RateLimit
                    || (int)response.StatusCode is 500 or 502 or 503 or 504;
                var delay = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date is { } retryAt ? retryAt - DateTimeOffset.UtcNow : TimeSpan.FromSeconds(attempt + 1));
                if (!retryable || attempt >= _options.MaxRetries || delay > TimeSpan.FromSeconds(10)) throw error;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApartmentSearchException(SearchError.Timeout, "Przekroczono czas oczekiwania na odpowiedź OpenAI. Spróbuj ponownie.");
        }
        catch (HttpRequestException)
        {
            throw new ApartmentSearchException(SearchError.Network, "Nie można połączyć się z OpenAI. Sprawdź połączenie z internetem.");
        }
        catch (IOException)
        {
            throw new ApartmentSearchException(SearchError.Network, "Połączenie zostało przerwane podczas pobierania odpowiedzi.");
        }
    }

    private static string? ReadErrorCode(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("error", out var error) ? OpenAiWire.String(error, "code") : null;
        }
        catch (JsonException) { return null; }
    }

    private static ApartmentSearchException MapError(HttpStatusCode status, string? code) => status switch
    {
        HttpStatusCode.Unauthorized => new(SearchError.Authentication, "Klucz OpenAI API jest nieprawidłowy lub wygasł."),
        HttpStatusCode.Forbidden => new(SearchError.AccessDenied, "Brak dostępu do wybranego modelu lub narzędzia OpenAI."),
        HttpStatusCode.TooManyRequests when code is "insufficient_quota" or "billing_hard_limit_reached" =>
            new(SearchError.QuotaExceeded, "Brak dostępnego limitu lub środków na koncie OpenAI API."),
        HttpStatusCode.TooManyRequests => new(SearchError.RateLimit, "Osiągnięto limit zapytań OpenAI. Spróbuj ponownie za chwilę."),
        HttpStatusCode.RequestTimeout => new(SearchError.Timeout, "OpenAI nie odpowiedziało w wymaganym czasie."),
        _ when (int)status >= 500 => new(SearchError.ProviderUnavailable, "Usługa OpenAI jest chwilowo niedostępna."),
        _ when code is "invalid_image" or "invalid_image_url" or "image_parse_error" or "failed_to_download_image" =>
            new(SearchError.ImageUnavailable, "Nie udało się pobrać zdjęcia ogłoszenia do analizy."),
        _ => new(SearchError.InvalidRequest, "OpenAI odrzuciło żądanie. Sprawdź konfigurację modelu i dostęp do wyszukiwania.")
    };
}
