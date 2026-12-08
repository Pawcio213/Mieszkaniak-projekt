using Microsoft.Extensions.Logging;
using Projekt_grupowy.Services;
using Projekt_grupowy.ViewModels;

namespace Projekt_grupowy;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().ConfigureFonts(fonts =>
        {
            fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
        });
#if DEBUG
        builder.Logging.AddDebug();
#endif
        builder.Services.AddSingleton(OpenAiOptions.FromEnvironment());
        builder.Services.AddSingleton<SessionOpenAiKeyProvider>();
        builder.Services.AddSingleton<IOpenAiKeyProvider>(sp => sp.GetRequiredService<SessionOpenAiKeyProvider>());
        builder.Services.AddSingleton<AnalizaService>();
        builder.Services.AddSingleton<IListingMediaProvider>(_ => new ListingMediaService(PublicWeb.CreateClient()));
        builder.Services.AddSingleton(_ => new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false
        }) { Timeout = Timeout.InfiniteTimeSpan });
        builder.Services.AddSingleton<OpenAiService>();
        builder.Services.AddSingleton<IApartmentSearchService>(sp => sp.GetRequiredService<OpenAiService>());
        builder.Services.AddSingleton<IAppNavigation, ShellAppNavigation>();
        builder.Services.AddTransient<MainViewModel>();
        builder.Services.AddTransient<ResultsViewModel>();
        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<ResultsPage>();
        return builder.Build();
    }
}
