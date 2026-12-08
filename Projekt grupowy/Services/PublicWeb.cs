using System.Net;

namespace Projekt_grupowy.Services;

/// <summary>Public pages and images use their own transport, without API credentials or cookies.</summary>
internal static class PublicWeb
{
    public static HttpClient CreateClient() => new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false,
        AutomaticDecompression = DecompressionMethods.All
    }) { Timeout = TimeSpan.FromSeconds(20) };

    public static async Task<HttpResponseMessage> GetAsync(HttpClient http, Uri uri, string accept,
        CancellationToken token, string? listingId = null)
    {
        for (var hop = 0; hop <= 3; hop++)
        {
            if (!ListingUrls.TryPublicHttps(uri.AbsoluteUri, out _)
                || (listingId is not null && ListingUrls.Parse(uri.AbsoluteUri)?.Id != listingId))
                throw new HttpRequestException("Niedozwolony adres przekierowania.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("Mieszkaniak/1.0");
            request.Headers.Accept.ParseAdd(accept);
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect
                or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)) return response;
            var location = response.Headers.Location;
            response.Dispose();
            if (location is null || hop == 3) throw new HttpRequestException("Zbyt wiele przekierowań.");
            uri = new Uri(uri, location);
        }
        throw new HttpRequestException("Nie udało się pobrać zasobu.");
    }

    public static async Task<byte[]> ReadLimitedAsync(HttpContent content, int maximumBytes, CancellationToken token)
    {
        if (content.Headers.ContentLength > maximumBytes) throw new InvalidDataException("Zasób jest zbyt duży.");
        await using var input = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            if (output.Length + read > maximumBytes) throw new InvalidDataException("Zasób jest zbyt duży.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }
}
