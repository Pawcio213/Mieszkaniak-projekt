using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Projekt_grupowy.Services;

namespace Projekt_grupowy.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IApartmentSearchService _searchService;

    public MainViewModel(IApartmentSearchService searchService)
    {
        _searchService = searchService;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    private string _queryText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    private bool CanSearch() => !IsBusy && !string.IsNullOrWhiteSpace(QueryText);

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchAsync()
    {
        ErrorMessage = string.Empty;

        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
        {
            ErrorMessage = "Нет подключения к интернету. Проверьте сеть и попробуйте снова.";
            return;
        }

        IsBusy = true;
        try
        {
            var trimmedQuery = QueryText.Trim();
            var offers = await _searchService.SearchAsync(trimmedQuery);

            var topOffers = offers
                .OrderBy(o => o.Rank == 0 ? int.MaxValue : o.Rank)
                .Take(5)
                .ToList();

            await Shell.Current.GoToAsync(nameof(ResultsPage), new Dictionary<string, object>
            {
                ["Query"] = trimmedQuery,
                ["Offers"] = topOffers
            });
        }
        catch (HttpRequestException)
        {
            ErrorMessage = "Не удалось получить объявления от сервиса. Попробуйте повторить запрос.";
        }
        catch (TaskCanceledException)
        {
            ErrorMessage = "Превышено время ожидания ответа. Попробуйте ещё раз.";
        }
        catch (Exception)
        {
            ErrorMessage = "Произошла ошибка при поиске квартир. Попробуйте снова.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
