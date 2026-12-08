using System.Text.Json;
using System.Text.Json.Serialization;

namespace Projekt_grupowy.Services;

internal sealed record SearchPayload
{
    [JsonRequired] public List<SearchCandidate> Offers { get; init; } = [];
}

internal sealed record SearchCandidate
{
    [JsonRequired] public string ListingUrl { get; init; } = "";
    [JsonRequired] public string Title { get; init; } = "";
    [JsonRequired] public decimal? AdvertisedPrice { get; init; }
    [JsonRequired] public decimal? Czynsz { get; init; }
    [JsonRequired] public bool? PriceIncludesCzynsz { get; init; }
    [JsonRequired] public decimal? AreaM2 { get; init; }
    [JsonRequired] public int RelevanceScore { get; init; }
    [JsonRequired] public string RelevanceExplanation { get; init; } = "";
    [JsonRequired] public string? PriceNote { get; init; }
    [JsonRequired] public bool MeetsRequiredCriteria { get; init; }
}

internal sealed record AssessmentPayload
{
    [JsonRequired] public List<OfferAssessment> Assessments { get; init; } = [];
}

internal sealed record OfferAssessment
{
    [JsonRequired] public string Id { get; init; } = "";
    [JsonRequired] public int RelevanceScore { get; init; }
    [JsonRequired] public string RelevanceExplanation { get; init; } = "";
    [JsonRequired] public string? PhotoAssessment { get; init; }
}

internal sealed record ProviderReply(string Text, JsonElement Root);

internal static class OpenAiWire
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32
    };

    public static T Deserialize<T>(string text) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, JsonOptions) ?? throw InvalidResponse();
        }
        catch (JsonException) { throw InvalidResponse(); }
    }

    public static ProviderReply ReadReply(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 64 });
            var root = document.RootElement;
            var status = String(root, "status");
            if (status == "incomplete")
                throw new ApartmentSearchException(SearchError.IncompleteResponse,
                    "Odpowiedź wyszukiwania jest niepełna. Spróbuj zawęzić zapytanie.");
            if (status != "completed") throw InvalidResponse();
            var texts = new List<string>();
            foreach (var item in Array(root, "output"))
            {
                if (String(item, "type") != "message") continue;
                foreach (var content in Array(item, "content"))
                {
                    if (String(content, "type") == "refusal")
                        throw new ApartmentSearchException(SearchError.Refused,
                            "Model nie przetworzył zapytania. Opisz wymagania dotyczące mieszkania inaczej.");
                    if (String(content, "type") == "output_text" && String(content, "text") is { } text)
                        texts.Add(text);
                }
            }
            if (texts.Count == 0 || texts.All(string.IsNullOrWhiteSpace)) throw InvalidResponse();
            return new(string.Concat(texts), root.Clone());
        }
        catch (JsonException) { throw InvalidResponse(); }
    }

    public static string? String(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static IEnumerable<JsonElement> Array(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];

    public static ApartmentSearchException InvalidResponse() => new(SearchError.InvalidResponse,
        "Otrzymano nieprawidłowe lub niepotwierdzone dane ofert. Spróbuj ponownie.");
}
