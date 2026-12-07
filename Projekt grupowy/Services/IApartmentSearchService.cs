using Projekt_grupowy.Models;

namespace Projekt_grupowy.Services;

public interface IApartmentSearchService
{
    Task<List<ApartmentOffer>> SearchAsync(string query, CancellationToken cancellationToken = default);
}
