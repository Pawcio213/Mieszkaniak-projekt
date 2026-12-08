using Projekt_grupowy.Models;

namespace Projekt_grupowy.Services;

public interface IAppNavigation
{
    Task ShowResultsAsync(ApartmentSearchResult result);
    Task GoBackAsync();
    Task<bool> OpenListingAsync(string listingUrl);
}
