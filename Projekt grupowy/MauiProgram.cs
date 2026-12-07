using Microsoft.Extensions.Logging;
using Projekt_grupowy.Services;
using Projekt_grupowy.ViewModels;

namespace Projekt_grupowy;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        builder.Services.AddSingleton<IApartmentSearchService, FakeApartmentSearchService>();
        builder.Services.AddTransient<MainViewModel>();
        builder.Services.AddTransient<ResultsViewModel>();
        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<ResultsPage>();

        return builder.Build();
    }
}
