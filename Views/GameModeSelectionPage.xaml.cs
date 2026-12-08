using SnapBlast.ViewModels;

namespace SnapBlast.Views;

public partial class GameModeSelectionPage : ContentPage
{
    private readonly GameModeSelectionViewModel viewModel;

    public GameModeSelectionPage(GameModeSelectionViewModel viewModel)
    {
        InitializeComponent();
        this.viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Shell keeps this page alive, so refresh the greeting every time it's shown.
        viewModel.Refresh();
        if(SnapBlast.Services.QuizTransfer.HasPending && SnapBlast.Services.StudyProfile.IsActive)
        {
            try { await Shell.Current.GoToAsync("quizlibrary?mode=General"); }
            catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }
    }
}
