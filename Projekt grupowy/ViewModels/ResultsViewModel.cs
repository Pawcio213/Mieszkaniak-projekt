using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Projekt_grupowy.Models;

namespace Projekt_grupowy.ViewModels;

[QueryProperty(nameof(Query), "Query")]
[QueryProperty(nameof(Offers), "Offers")]
public partial class ResultsViewModel : ObservableObject
{
    [ObservableProperty]
    private string _query = string.Empty;

    [ObservableProperty]
    private List<ApartmentOffer> _offers = new();

    public ObservableCollection<ApartmentOfferCard> Cards { get; } = new();

    public bool HasResults => Cards.Count > 0;
    public bool IsEmpty => Cards.Count == 0;
    public string ResultsCountText => $"Найдено предложений: {Cards.Count}";

    partial void OnOffersChanged(List<ApartmentOffer> value)
    {
        Cards.Clear();
        if (value != null)
        {
            foreach (var offer in value.Take(5))
            {
                Cards.Add(new ApartmentOfferCard(offer));
            }
        }

        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ResultsCountText));
    }

    [RelayCommand]
    private async Task GoBackAsync()
    {
        await Shell.Current.GoToAsync("..");
    }

    [RelayCommand]
    private async Task OpenListingAsync(ApartmentOfferCard? card)
    {
        if (card == null || string.IsNullOrWhiteSpace(card.ListingUrl))
            return;

        if (Uri.TryCreate(card.ListingUrl, UriKind.Absolute, out var uri))
        {
            await Launcher.Default.OpenAsync(uri);
        }
    }
}
