using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Projekt_grupowy.Services;

public sealed record ListingMedia(IReadOnlyList<string> Photos, bool IsUnavailable = false);

public interface IListingMediaProvider
{
    Task<ListingMedia> GetAsync(string listingUrl, CancellationToken cancellationToken = default);
}

/// <summary>Reads only the selected listing's public gallery/metadata. Never searches a local catalogue.</summary>
public sealed partial class ListingMediaService(HttpClient http) : IListingMediaProvider
{
    public async Task<ListingMedia> GetAsync(string listingUrl, CancellationToken cancellationToken = default)
    {
        var listing = ListingUrls.Parse(listingUrl);
        if (listing is null) return new([]);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            using var response = await PublicWeb.GetAsync(http, new Uri(listingUrl), "text/html",
                timeout.Token, listing.Id).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return new([], true);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentType?.MediaType is not ("text/html" or "application/xhtml+xml")) return new([]);
            var bytes = await PublicWeb.ReadLimitedAsync(response.Content, 4 * 1024 * 1024, timeout.Token).ConfigureAwait(false);
            return ParseHtml(Encoding.UTF8.GetString(bytes), listingUrl);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return new([]); }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or RegexMatchTimeoutException)
        { return new([]); }
    }

    internal static ListingMedia ParseHtml(string html, string listingUrl)
    {
        var listing = ListingUrls.Parse(listingUrl);
        if (listing is null) return new([]);
        var photos = new List<string>();
        var metadataPhotos = new List<string>();
        var pageMatches = false;
        bool Matches(string? value) => value is not null && Uri.TryCreate(new Uri(listingUrl), WebUtility.HtmlDecode(value), out var uri)
            && ListingUrls.Parse(uri.AbsoluteUri)?.Id == listing.Id;
        void Add(string? url, List<string> destination)
        {
            if (!ListingUrls.TryPublicHttps(WebUtility.HtmlDecode(url), out var uri)) return;
            // These are the portal's own CDN transformation URLs, not guessed image locations.
            var value = uri!.AbsoluteUri;
            if (uri.IdnHost.EndsWith(".olxcdn.com", StringComparison.OrdinalIgnoreCase)
                && uri.AbsolutePath.Contains("/image", StringComparison.Ordinal))
            {
                var index = value.IndexOf("/image", StringComparison.Ordinal);
                value = value[..(index + 6)] + ";s=1600x0;q=85";
            }
            if (!destination.Contains(value, StringComparer.Ordinal) && destination.Count < 20) destination.Add(value);
        }
        void AddImages(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.String) Add(value.GetString(), photos);
            else if (value.ValueKind == JsonValueKind.Array)
                foreach (var image in value.EnumerateArray()) AddImages(image);
            else if (value.ValueKind == JsonValueKind.Object)
                Add(OpenAiWire.String(value, "url") ?? OpenAiWire.String(value, "contentUrl"), photos);
        }
        void ReadJsonLd(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.Array) { foreach (var child in node.EnumerateArray()) ReadJsonLd(child); return; }
            if (node.ValueKind != JsonValueKind.Object) return;
            if (node.TryGetProperty("@graph", out var graph)) ReadJsonLd(graph);
            if (!Matches(OpenAiWire.String(node, "url") ?? OpenAiWire.String(node, "@id"))) return;
            pageMatches = true;
            if (node.TryGetProperty("image", out var images)) AddImages(images);
        }
        foreach (Match tag in MetaTags().Matches(html))
        {
            var attrs = Attributes(tag.Value);
            if (attrs.GetValueOrDefault("rel") == "canonical")
            {
                if (!Matches(attrs.GetValueOrDefault("href"))) return new([]);
                pageMatches = true;
            }
            if (attrs.GetValueOrDefault("property") == "og:url" && Matches(attrs.GetValueOrDefault("content"))) pageMatches = true;
            if (attrs.GetValueOrDefault("property") is "og:image" or "og:image:secure_url")
                Add(attrs.GetValueOrDefault("content"), metadataPhotos);
        }
        foreach (Match script in Scripts().Matches(html))
        {
            var attrs = Attributes(script.Groups[1].Value);
            if (attrs.GetValueOrDefault("type") != "application/ld+json" && attrs.GetValueOrDefault("id") != "__NEXT_DATA__") continue;
            try
            {
                using var json = JsonDocument.Parse(script.Groups[2].Value);
                if (attrs.GetValueOrDefault("id") != "__NEXT_DATA__") { ReadJsonLd(json.RootElement); continue; }
                if (!json.RootElement.TryGetProperty("props", out var props) || !props.TryGetProperty("pageProps", out var page)
                    || !page.TryGetProperty("ad", out var ad)) continue;
                if (!Matches(OpenAiWire.String(ad, "url"))) continue;
                pageMatches = true;
                if (ad.TryGetProperty("shouldShowExpiredAdPage", out var expired) && expired.ValueKind == JsonValueKind.True) return new([], true);
                if (ad.TryGetProperty("images", out var images)) AddImages(images);
            }
            catch (JsonException) { /* One malformed metadata block must not hide other valid blocks. */ }
        }
        if (!pageMatches) return new([]);
        // OLX's initial state contains the complete gallery; JSON-LD may have only a preview.
        // Decode JSON only. Never execute scripts from listing pages.
        if (listing.SourceKey == "olx" && OlxState().Match(html) is { Success: true } state)
        {
            try
            {
                var jsonText = JsonSerializer.Deserialize<string>(state.Groups[1].Value);
                using var json = JsonDocument.Parse(jsonText ?? "{}");
                if (json.RootElement.TryGetProperty("ad", out var store) && store.TryGetProperty("ad", out var ad)
                    && Matches(OpenAiWire.String(ad, "url")))
                {
                    if (ad.TryGetProperty("isActive", out var active) && active.ValueKind == JsonValueKind.False) return new([], true);
                    if (ad.TryGetProperty("photos", out var fullGallery)) AddImages(fullGallery);
                }
            }
            catch (JsonException) { }
        }
        // OLX renders the full listing gallery here; JSON-LD often includes only the first five photos.
        if (listing.SourceKey == "olx")
            foreach (Match tag in ImageTags().Matches(html))
            {
                var attrs = Attributes(tag.Value);
                if (attrs.GetValueOrDefault("data-testid") == "swiper-image") Add(attrs.GetValueOrDefault("src"), photos);
            }
        if (photos.Count == 0) photos.AddRange(metadataPhotos);
        return new(photos);
    }

    private static Dictionary<string, string> Attributes(string tag)
        => AttributePattern().Matches(tag).Cast<Match>().GroupBy(m => m.Groups[1].Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => WebUtility.HtmlDecode(g.First().Groups[2].Success ? g.First().Groups[2].Value : g.First().Groups[3].Value), StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex("<(?:meta|link)\\b[^>]*>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex MetaTags();
    [GeneratedRegex("<img\\b[^>]*>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex ImageTags();
    [GeneratedRegex("<script\\b([^>]*)>(.*?)</script\\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex Scripts();
    [GeneratedRegex("([\\w:-]+)\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)')", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex AttributePattern();
    [GeneratedRegex("window\\.__PRERENDERED_STATE__\\s*=\\s*(\"(?:\\\\.|[^\"\\\\])*\")", RegexOptions.Singleline, 1000)]
    private static partial Regex OlxState();
}
