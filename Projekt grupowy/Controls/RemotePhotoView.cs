using Projekt_grupowy.Services;

namespace Projekt_grupowy.Controls;

public sealed class RemotePhotoView : ContentView
{
    private static readonly PhotoDownloadService Downloader = new(PublicWeb.CreateClient());
    private readonly Image _image = new() { Aspect = Aspect.AspectFill, IsVisible = false };
    private readonly ActivityIndicator _spinner = new()
    {
        Color = Color.FromArgb("#176B50"), HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
    };
    private readonly Label _message = new()
    {
        Text = "Brak zdjęć w ogłoszeniu", TextColor = Color.FromArgb("#63736D"), FontSize = 13,
        HorizontalTextAlignment = TextAlignment.Center
    };
    private readonly VerticalStackLayout _placeholder;
    private CancellationTokenSource? _loading;

    public static readonly BindableProperty PhotoUrlProperty = BindableProperty.Create(nameof(PhotoUrl), typeof(string),
        typeof(RemotePhotoView), null, propertyChanged: (bindable, _, _) => ((RemotePhotoView)bindable).Reload());
    public static readonly BindableProperty ImageAspectProperty = BindableProperty.Create(nameof(ImageAspect), typeof(Aspect),
        typeof(RemotePhotoView), Aspect.AspectFill, propertyChanged: (bindable, _, value) =>
        {
            var view = (RemotePhotoView)bindable;
            view._image.Aspect = (Aspect)value;
            view._message.TextColor = Color.FromArgb((Aspect)value == Aspect.AspectFit ? "#B9C9C0" : "#63736D");
        });

    public string? PhotoUrl { get => (string?)GetValue(PhotoUrlProperty); set => SetValue(PhotoUrlProperty, value); }
    public Aspect ImageAspect { get => (Aspect)GetValue(ImageAspectProperty); set => SetValue(ImageAspectProperty, value); }

    public RemotePhotoView()
    {
        BackgroundColor = Color.FromArgb("#EAF0EC");
        _placeholder = new VerticalStackLayout
        {
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Spacing = 10,
            Padding = new Thickness(20),
            Children =
            {
                new Label { Text = "▧", FontSize = 40, TextColor = Color.FromArgb("#97ACA0"), HorizontalTextAlignment = TextAlignment.Center },
                _message
            }
        };
        Content = new Grid { Children = { _placeholder, _image, _spinner } };
        Loaded += (_, _) => Reload();
        Unloaded += (_, _) => StopLoading();
    }

    private void StopLoading()
    {
        _loading?.Cancel();
        _loading?.Dispose();
        _loading = null;
        _spinner.IsRunning = false;
        _spinner.IsVisible = false;
    }

    private void Reload()
    {
        StopLoading();
        _image.IsVisible = false;
        _image.Source = null;
        _placeholder.IsVisible = true;
        _message.Text = "Brak zdjęć w ogłoszeniu";
        if (string.IsNullOrWhiteSpace(PhotoUrl) || !IsLoaded) return;
        _placeholder.IsVisible = false;
        _spinner.IsVisible = true;
        _spinner.IsRunning = true;
        _loading = new CancellationTokenSource();
        _ = LoadAsync(PhotoUrl, _loading.Token);
    }

    private async Task LoadAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await Downloader.DownloadAsync(url, cancellationToken);
            if (cancellationToken.IsCancellationRequested) return;
            _image.Source = ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
            _image.IsVisible = true;
            _placeholder.IsVisible = false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                _image.IsVisible = false;
                _placeholder.IsVisible = true;
                _message.Text = "Nie udało się wczytać zdjęcia";
            }
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                _spinner.IsRunning = false;
                _spinner.IsVisible = false;
            }
        }
    }
}
