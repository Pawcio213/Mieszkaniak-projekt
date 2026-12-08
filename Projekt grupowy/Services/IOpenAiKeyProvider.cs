namespace Projekt_grupowy.Services;

public interface IOpenAiKeyProvider
{
    Task<string?> GetApiKeyAsync(CancellationToken cancellationToken = default);
}
