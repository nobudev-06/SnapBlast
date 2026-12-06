using SnapBlast.ViewModels;

namespace SnapBlast.Views;

public partial class MultipleChoiceGamePage : ContentPage
{
    private readonly MultipleChoiceViewModel viewModel;

    public MultipleChoiceGamePage(MultipleChoiceViewModel viewModel)
    {
        InitializeComponent();
        this.viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Picks up a quiz chosen in "My quizzes" and refreshes the offline state.
        try { await viewModel.OnAppearingAsync(); }
        catch(Exception ex) { await DisplayAlertAsync("Could not open quiz", SnapBlast.Services.StudyErrors.Friendly(ex), "OK"); }
    }
}

