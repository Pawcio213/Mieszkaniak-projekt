using Projekt_grupowy.Models;
using Projekt_grupowy.ViewModels;

namespace Projekt_grupowy;

public partial class ResultsPage : ContentPage, IQueryAttributable
{
    private readonly ResultsViewModel _viewModel;
    public ResultsPage(ResultsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("Result", out var result) && result is ApartmentSearchResult searchResult)
            _viewModel.ApplyResult(searchResult);
    }

    protected override bool OnBackButtonPressed()
    {
        if (!_viewModel.IsGalleryOpen) return base.OnBackButtonPressed();
        _viewModel.CloseGalleryCommand.Execute(null);
        return true;
    }
}
