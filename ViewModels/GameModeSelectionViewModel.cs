using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SnapBlast.Services;

namespace SnapBlast.ViewModels;

public partial class GameModeSelectionViewModel : ObservableObject
{
    private readonly QuizApiClient apiClient;

    [ObservableProperty]
    private string greeting = "Choose a game mode";

    [ObservableProperty]
    private bool isOffline;

    [ObservableProperty]
    private string signOutText = "Sign out";

    public GameModeSelectionViewModel(QuizApiClient apiClient)
    {
        this.apiClient = apiClient;
        Refresh();
    }

    public string WorkspaceText => IsOffline ? "Offline workspace · device only" : "Private account workspace · device only";

    public void Refresh()
    {
        IsOffline = apiClient.IsOffline;
        SignOutText = IsOffline ? "Sign in" : "Sign out";
        OnPropertyChanged(nameof(WorkspaceText));
        Greeting = IsOffline
            ? "Offline mode: AI features are unavailable"
            : string.IsNullOrWhiteSpace(apiClient.DisplayName)
                ? "Choose a game mode"
                : $"Welcome, {apiClient.DisplayName}";
    }

    // "//route" = absolute navigation to a ShellContent route declared in AppShell.xaml.
    [RelayCommand]
    private Task OpenBlockBlast() => Shell.Current.GoToAsync("//blockblast");

    [RelayCommand]
    private Task OpenMultipleChoice() => Shell.Current.GoToAsync("//multiplechoice");

    [RelayCommand] private Task OpenLibrary() => Shell.Current.GoToAsync("quizlibrary?mode=General");
    [RelayCommand] private Task OpenFlashcards() => Shell.Current.GoToAsync("studyplay?mode=Flashcards");
    [RelayCommand] private Task OpenIdentification() => Shell.Current.GoToAsync("studyplay?mode=Identification");
    [RelayCommand] private Task OpenProgress() => Shell.Current.GoToAsync("quizlibrary?screen=progress");
    [RelayCommand] private Task OpenMistakes() => Shell.Current.GoToAsync("quizlibrary?screen=review");
    public bool DarkMode { get => Preferences.Default.Get("study_dark",false); set { Preferences.Default.Set("study_dark",value); if(Application.Current is not null) Application.Current.UserAppTheme=value?AppTheme.Dark:AppTheme.Light; OnPropertyChanged(); } }
    public bool SoundEnabled { get => StudyFeedback.Sound; set { StudyFeedback.Sound=value; OnPropertyChanged(); } }
    public bool HapticsEnabled { get => StudyFeedback.Haptics; set { StudyFeedback.Haptics=value; OnPropertyChanged(); } }
    [RelayCommand]
    private async Task SignOut()
    {
        apiClient.SignOut();
        await Shell.Current.GoToAsync("//login");
    }
}

