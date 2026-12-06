using Microsoft.Extensions.DependencyInjection;

namespace SnapBlast
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();

            // The pages use fixed light colours, so ignore the system dark theme
            // (otherwise default text turns white on light surfaces).
            UserAppTheme = Preferences.Default.Get("study_dark", false) ? AppTheme.Dark : AppTheme.Light;
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            return new Window(new AppShell());
        }
    }
}

