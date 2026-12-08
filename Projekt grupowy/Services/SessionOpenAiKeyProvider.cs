namespace Projekt_grupowy.Services;

/// <summary>Ręcznie wpisany klucz pozostaje wyłącznie w pamięci procesu.</summary>
public sealed class SessionOpenAiKeyProvider : IOpenAiKeyProvider
{
    private string? _sessionKey;

    public void SetApiKey(string? apiKey) => _sessionKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();

    public Task<string?> GetApiKeyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_sessionKey ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY")?.Trim());
    }
}
