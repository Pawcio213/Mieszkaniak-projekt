using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Projekt_grupowy.Services;

namespace Projekt_grupowy.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IApartmentSearchService _search;
    private readonly SessionOpenAiKeyProvider _keys;
    private readonly IAppNavigation _navigation;

    public MainViewModel(IApartmentSearchService search, SessionOpenAiKeyProvider keys, IAppNavigation navigation)
        => (_search, _keys, _navigation) = (search, keys, navigation);

    private string _queryText = string.Empty;
    private string _apiKey = string.Empty;
    private bool _isBusy;
    private string _errorMessage = string.Empty;
    private string _statusMessage = string.Empty;

    public string QueryText
    {
        get => _queryText;
        set { if (SetProperty(ref _queryText, value)) SearchCommand.NotifyCanExecuteChanged(); }
    }
    public string ApiKey { get => _apiKey; set => SetProperty(ref _apiKey, value); }
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(IsNotBusy));
            SearchCommand.NotifyCanExecuteChanged();
        }
    }
    public string ErrorMessage
    {
        get => _errorMessage;
        private set { if (SetProperty(ref _errorMessage, value)) OnPropertyChanged(nameof(HasError)); }
    }
    public string StatusMessage
    {
        get => _statusMessage;
        private set { if (SetProperty(ref _statusMessage, value)) OnPropertyChanged(nameof(HasStatus)); }
    }

    public bool IsNotBusy => !IsBusy;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    private bool CanSearch() => !IsBusy && !string.IsNullOrWhiteSpace(QueryText);

    [RelayCommand(CanExecute = nameof(CanSearch), IncludeCancelCommand = true)]
    private async Task SearchAsync(CancellationToken cancellationToken)
    {
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;
        try
        {
            _keys.SetApiKey(ApiKey);
            var result = await _search.SearchAsync(QueryText.Trim(), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await _navigation.ShowResultsAsync(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StatusMessage = "Wyszukiwanie anulowane. Możesz zmienić wymagania i spróbować ponownie.";
        }
        catch (ApartmentSearchException error) { ErrorMessage = error.Message; }
        catch (ArgumentException) { ErrorMessage = "Opisz wymagania dotyczące mieszkania: od 1 do 6000 znaków."; }
        catch (Exception) { ErrorMessage = "Nie udało się zakończyć wyszukiwania. Spróbuj ponownie."; }
        finally { IsBusy = false; }
    }
}
