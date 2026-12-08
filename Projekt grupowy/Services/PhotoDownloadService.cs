namespace Projekt_grupowy.Services;

/// <summary>Separate unauthenticated transport. No API key is ever sent to photo hosts.</summary>
public sealed class PhotoDownloadService(HttpClient http)
{
    public const int MaxImageBytes = 8 * 1024 * 1024;

    public async Task<byte[]> DownloadAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!ListingUrls.TryPublicHttps(url, out var uri)) throw new ArgumentException("Invalid photo URL.", nameof(url));
        using var response = await PublicWeb.GetAsync(http, uri!, "image/jpeg,image/png,image/webp,image/gif", cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var type = response.Content.Headers.ContentType?.MediaType;
        if (type is not ("image/jpeg" or "image/png" or "image/webp" or "image/gif"))
            throw new InvalidDataException("The photo URL did not return a supported image.");
        var bytes = await PublicWeb.ReadLimitedAsync(response.Content, MaxImageBytes, cancellationToken).ConfigureAwait(false);
        if (bytes.Length == 0) throw new InvalidDataException("Empty photo.");
        return bytes;
    }
}
