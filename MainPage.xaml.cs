using SnapBlast.ViewModels;

namespace SnapBlast;

public partial class MainPage : ContentPage
{
    private readonly MainViewModel viewModel;
    private readonly Views.BlastPlayView playView;

    public MainPage(MainViewModel viewModel)
    {
        InitializeComponent();
        this.viewModel = viewModel;
        BindingContext = viewModel;

        playView = this.FindByName<Views.BlastPlayView>("PlayView");
        playView.Engine = viewModel.Engine;
        playView.PieceDropped += (_, e) => viewModel.TryPlacePiece(e.Piece, e.Row, e.Column);
        playView.DropRejected += (_, _) => viewModel.StatusMessage = "That piece doesn't fit there. Drop it on empty squares.";
        playView.PieceInspected += piece => viewModel.FocusPiece(piece);

        viewModel.MoveResolved += result => playView.PlayEffects(result);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        playView.Refresh();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Picks up a quiz chosen in "My quizzes" and refreshes the offline state.
        try { await viewModel.OnAppearingAsync(); }
        catch(Exception ex) { await DisplayAlertAsync("Could not open quiz", SnapBlast.Services.StudyErrors.Friendly(ex), "OK"); }
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.BoardVersion))
        {
            playView.Refresh();
        }
    }
}

