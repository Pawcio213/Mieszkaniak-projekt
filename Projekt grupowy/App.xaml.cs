namespace Projekt_grupowy
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            UserAppTheme = AppTheme.Light;
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
#if UI_PREVIEW
            return PreviewStartup.CreateWindow();
#else
            var window = new Window(new AppShell());
#if WINDOWS
            window.Width = 1220;
            window.Height = 880;
            window.MinimumWidth = 680;
            window.MinimumHeight = 620;
#endif
            return window;
#endif
        }
    }
}
