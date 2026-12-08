namespace Projekt_grupowy.Services;

public sealed record OpenAiOptions
{
    public string Model { get; init; } = "gpt-6.2-astra";
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromMinutes(3);
    public TimeSpan SearchTimeout { get; init; } = TimeSpan.FromMinutes(6);
    public int MaxToolCalls { get; init; } = 12;
    public int MaxCandidates { get; init; } = 8;
    public int MaxPhotosPerOffer { get; init; } = 3;
    public int MaxRetries { get; init; } = 1;
    public bool AnalyzePhotos { get; init; } = true;

    public static OpenAiOptions FromEnvironment() => new()
    {
        Model = Environment.GetEnvironmentVariable("OPENAI_MODEL") is { Length: > 0 } model
            ? model.Trim() : "gpt-6.2-astra"
    };

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Model) || Model.Length > 100)
            throw new ArgumentException("Nieprawidłowa nazwa modelu OpenAI.");
        if (RequestTimeout <= TimeSpan.Zero || RequestTimeout > TimeSpan.FromMinutes(10)
            || SearchTimeout < RequestTimeout || SearchTimeout > TimeSpan.FromMinutes(20))
            throw new ArgumentException("Nieprawidłowe limity czasu wyszukiwania.");
        if (MaxCandidates is < 5 or > 12 || MaxToolCalls is < 1 or > 20
            || MaxPhotosPerOffer is < 1 or > 5 || MaxRetries is < 0 or > 2)
            throw new ArgumentException("Nieprawidłowe limity zapytań OpenAI.");
    }
}
