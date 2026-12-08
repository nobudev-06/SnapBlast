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

        viewModel.MoveResolved += result =>
        {
            playView.PlayEffects(result);
            if (result.WrongMatch) AnimateLostHeart(viewModel.Hearts);
        };
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        playView.Refresh();
    }

    private void AnimateLostHeart(int heartsRemaining)
    {
        var icon = heartsRemaining switch { 2 => HeartThreeIcon, 1 => HeartTwoIcon, _ => HeartOneIcon };
        icon.AbortAnimation("HeartLoss");
        icon.Scale = 1;
        icon.Opacity = 1;
        var animation = new Animation();
        animation.Add(0, 0.35, new Animation(v => icon.Scale = v, 1, 1.35));
        animation.Add(0.35, 1, new Animation(v => icon.Scale = v, 1.35, 1));
        animation.Add(0, 0.35, new Animation(v => icon.Opacity = v, 1, 0.35));
        animation.Add(0.35, 1, new Animation(v => icon.Opacity = v, 0.35, 1));
        animation.Commit(icon, "HeartLoss", 16, 320, finished: (_, _) => { icon.Scale = 1; icon.Opacity = 1; });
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

