using Projekt_grupowy.ViewModels;

namespace Projekt_grupowy;

public partial class MainPage : ContentPage
{
    public MainPage(MainViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
