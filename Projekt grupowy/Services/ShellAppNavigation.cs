using Projekt_grupowy.Models;

namespace Projekt_grupowy.Services;

public sealed class ShellAppNavigation : IAppNavigation
{
    public Task ShowResultsAsync(ApartmentSearchResult result) => Shell.Current.GoToAsync(nameof(ResultsPage),
        new ShellNavigationQueryParameters { ["Result"] = result });

    public Task GoBackAsync() => Shell.Current.GoToAsync("..");

    public Task<bool> OpenListingAsync(string listingUrl)
    {
        var reference = ListingUrls.Parse(listingUrl);
        return reference is null ? Task.FromResult(false)
            : Browser.Default.OpenAsync(new Uri(reference.Url), BrowserLaunchMode.External);
    }
}
