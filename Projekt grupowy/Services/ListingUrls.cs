using System.Net;
using System.Text.RegularExpressions;

namespace Projekt_grupowy.Services;

internal sealed record ListingReference(string Id, string Url, string SourceKey);

internal static partial class ListingUrls
{
    public static readonly string[] AllowedDomains = ["otodom.pl", "olx.pl"];

    public static ListingReference? Parse(string? value)
    {
        if (!TryPublicHttps(value, out var uri)) return null;
        var host = uri!.IdnHost;
        var path = uri.AbsolutePath.TrimEnd('/');
        var source = IsHost(host, "otodom.pl") && path.StartsWith("/pl/oferta/", StringComparison.OrdinalIgnoreCase)
            ? "otodom"
            : IsHost(host, "olx.pl") && (path.StartsWith("/d/oferta/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/oferta/", StringComparison.OrdinalIgnoreCase)) ? "olx" : null;
        if (source is null || path.EndsWith("/oferta", StringComparison.OrdinalIgnoreCase)) return null;
        var canonical = new UriBuilder(uri) { Host = source + ".pl", Query = "", Fragment = "", Path = path }.Uri.AbsoluteUri;
        var match = OfferIdRegex().Match(path);
        var id = source + ":" + (match.Success ? match.Groups[1].Value : path);
        return new(id, canonical, source);
    }

    public static bool TryPublicHttps(string? value, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096
            || !Uri.TryCreate(value, UriKind.Absolute, out var candidate)
            || candidate.Scheme != Uri.UriSchemeHttps || !candidate.IsDefaultPort
            || candidate.UserInfo.Length != 0 || candidate.IsLoopback
            || candidate.HostNameType != UriHostNameType.Dns
            || IPAddress.TryParse(candidate.IdnHost, out _)
            || !candidate.IdnHost.Contains('.') || candidate.IdnHost.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || candidate.IdnHost.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || candidate.IdnHost.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)) return false;
        uri = candidate;
        return true;
    }

    private static bool IsHost(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase)
        || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"(ID[A-Za-z0-9]+)(?:\.html)?$", RegexOptions.CultureInvariant)]
    private static partial Regex OfferIdRegex();
}
