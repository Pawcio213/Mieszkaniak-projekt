using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Projekt_grupowy.Models;
using Projekt_grupowy.Services;

namespace Projekt_grupowy.ViewModels;

public partial class ResultsViewModel : ObservableObject
{
    private readonly IAppNavigation _navigation;
    public ResultsViewModel(IAppNavigation navigation) => _navigation = navigation;

    private string _query = string.Empty;
    private string _warningsText = string.Empty;
    private string _errorMessage = string.Empty;
    private ApartmentOfferCard? _galleryCard;
    private int _photoIndex;

    public string Query { get => _query; private set => SetProperty(ref _query, value); }
    public string WarningsText
    {
        get => _warningsText;
        private set { if (SetProperty(ref _warningsText, value)) OnPropertyChanged(nameof(HasWarnings)); }
    }
    public string ErrorMessage
    {
        get => _errorMessage;
        private set { if (SetProperty(ref _errorMessage, value)) OnPropertyChanged(nameof(HasError)); }
    }
    public ApartmentOfferCard? GalleryCard
    {
        get => _galleryCard;
        private set
        {
            if (!SetProperty(ref _galleryCard, value)) return;
            OnPropertyChanged(nameof(IsGalleryOpen));
            OnPropertyChanged(nameof(IsGalleryClosed));
            OnPropertyChanged(nameof(GalleryTitle));
            NotifyGalleryPhoto();
        }
    }
    public int PhotoIndex
    {
        get => _photoIndex;
        private set { if (SetProperty(ref _photoIndex, value)) NotifyGalleryPhoto(); }
    }

    private void NotifyGalleryPhoto()
    {
        OnPropertyChanged(nameof(GalleryPhotoUrl));
        OnPropertyChanged(nameof(GalleryCounter));
        PreviousPhotoCommand.NotifyCanExecuteChanged();
        NextPhotoCommand.NotifyCanExecuteChanged();
    }

    public ObservableCollection<ApartmentOfferCard> Cards { get; } = [];
    public bool HasResults => Cards.Count > 0;
    public bool IsEmpty => !HasResults;
    public bool HasWarnings => !string.IsNullOrWhiteSpace(WarningsText);
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public string ResultsCountText => $"Znalezione oferty: {Cards.Count}";
    public bool IsGalleryOpen => GalleryCard is not null;
    public bool IsGalleryClosed => !IsGalleryOpen;
    public string GalleryTitle => GalleryCard?.Title ?? string.Empty;
    public string? GalleryPhotoUrl => GalleryCard is { } card && PhotoIndex >= 0 && PhotoIndex < card.PhotoUrls.Count
        ? card.PhotoUrls[PhotoIndex] : null;
    public string GalleryCounter => GalleryCard is { } card ? $"{PhotoIndex + 1} / {card.PhotoUrls.Count}" : string.Empty;

    public void ApplyResult(ApartmentSearchResult result)
    {
        CloseGallery();
        Query = result.Query;
        WarningsText = string.Join(Environment.NewLine, result.Warnings);
        ErrorMessage = string.Empty;
        Cards.Clear();
        foreach (var offer in result.Offers.OrderBy(o => o.Rank).Take(5)) Cards.Add(new(offer));
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ResultsCountText));
    }

    [RelayCommand]
    private async Task GoBackAsync()
    {
        try { await _navigation.GoBackAsync(); }
        catch (Exception) { ErrorMessage = "Nie udało się wrócić do wyszukiwania."; }
    }

    [RelayCommand]
    private async Task OpenListingAsync(ApartmentOfferCard? card)
    {
        if (card is null) return;
        ErrorMessage = string.Empty;
        try
        {
            if (!await _navigation.OpenListingAsync(card.ListingUrl))
                ErrorMessage = "Nie udało się otworzyć ogłoszenia.";
        }
        catch (Exception) { ErrorMessage = "Nie udało się otworzyć przeglądarki. Spróbuj ponownie."; }
    }

    [RelayCommand]
    private void OpenGallery(ApartmentOfferCard? card)
    {
        if (card is null || card.PhotoUrls.Count == 0) return;
        PhotoIndex = 0;
        GalleryCard = card;
    }

    [RelayCommand]
    private void CloseGallery() { GalleryCard = null; PhotoIndex = 0; }

    private bool CanPreviousPhoto() => GalleryCard is not null && PhotoIndex > 0;
    private bool CanNextPhoto() => GalleryCard is { } card && PhotoIndex < card.PhotoUrls.Count - 1;

    [RelayCommand(CanExecute = nameof(CanPreviousPhoto))]
    private void PreviousPhoto() { if (CanPreviousPhoto()) PhotoIndex--; }

    [RelayCommand(CanExecute = nameof(CanNextPhoto))]
    private void NextPhoto() { if (CanNextPhoto()) PhotoIndex++; }
}
