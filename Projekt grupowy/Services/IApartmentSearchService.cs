using Projekt_grupowy.Models;

namespace Projekt_grupowy.Services;

public interface IApartmentSearchService
{
    Task<ApartmentSearchResult> SearchAsync(string query, CancellationToken cancellationToken = default);
}
