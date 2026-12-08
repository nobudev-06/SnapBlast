using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SnapBlast.Game;
using SnapBlast.Models;
using SnapBlast.Services;

namespace SnapBlast.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private static Quiz SampleQuiz() => new()
    {
        Title = "Networking basics",
        Blocks =
        [
            new GameBlock { Term = "HTTP", Definition = "A protocol used to transfer web resources." },
            new GameBlock { Term = "DNS", Definition = "Translates domain names into IP addresses." },
            new GameBlock { Term = "IP address", Definition = "A numerical address that identifies a device on a network." },
            new GameBlock { Term = "Firewall", Definition = "Filters network traffic according to security rules." },
            new GameBlock { Term = "Router", Definition = "Forwards data packets between networks." }
        ]
    };

    private Quiz quiz = SampleQuiz();
    private string profile = StudyProfile.Key;
    private readonly BlastEngine engine = new();
    private readonly List<(string Question, string Answer, string Given, bool Correct, int Wave)> matchHistory = [];

    [RelayCommand]
    private async Task ViewMatchHistory()
    {
        StudyProfile.Require(profile);
        var snapshot = matchHistory.ToArray();
        var page = new SnapBlast.Views.MatchHistoryPage(snapshot);
        await Shell.Current.Navigation.PushModalAsync(page);
    }
    private string activeQuizId = "sample-blockblast";
    private readonly System.Diagnostics.Stopwatch sessionTimer = new();
    private bool announcedHighScore;
    private int startingBestScore;
    [ObservableProperty] private bool isPlaying;
    [RelayCommand] private void ShowSetup() { IsPlaying=false; IsGameOver=false; IsToolsVisible=false; StatusMessage="Choose how to start your quiz."; }
    [RelayCommand] private void UseSampleQuiz() { activeQuizId="sample-blockblast"; quiz=SampleQuiz(); Title=quiz.Title; StartNewGame(); }
    [RelayCommand] private Task ReviewMistakes() => Shell.Current.GoToAsync($"quizlibrary?screen=review&id={Uri.EscapeDataString(activeQuizId)}");
    [RelayCommand] private Task PracticeMistakes() => Shell.Current.GoToAsync($"studyplay?mode=Identification&practice=1&id={Uri.EscapeDataString(activeQuizId)}");

    private readonly QuizApiClient apiClient;
    private readonly LocalQuizStore store;

    public ObservableCollection<QuizEntryViewModel> QuizEntries { get; } =
    [
        new QuizEntryViewModel(),
        new QuizEntryViewModel(),
        new QuizEntryViewModel(),
        new QuizEntryViewModel(),
        new QuizEntryViewModel()
    ];

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private int score;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeartsText))]
    private int hearts = BlastEngine.MaxHearts;
    public string HeartsText => $"{Hearts} of {BlastEngine.MaxHearts} hearts";
    public string HeartOne => Hearts>=1?"mi_heart_full.png":"mi_heart_empty.png";
    public string HeartTwo => Hearts>=2?"mi_heart_full.png":"mi_heart_empty.png";
    public string HeartThree => Hearts>=3?"mi_heart_full.png":"mi_heart_empty.png";
    partial void OnHeartsChanged(int value){OnPropertyChanged(nameof(HeartOne));OnPropertyChanged(nameof(HeartTwo));OnPropertyChanged(nameof(HeartThree));}

    [ObservableProperty]
    private int matchedPairs;

    [ObservableProperty]
    private int combo;

    [ObservableProperty]
    private string matchFeedback = string.Empty;

    [ObservableProperty]
    private string customQuizTitle = string.Empty;

    [ObservableProperty]
    private bool isEditorVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    private bool isBusy;

    /// <summary>False in offline mode; bind AI buttons' IsVisible to this.</summary>
    [ObservableProperty]
    private bool isOnline = true;

    [ObservableProperty]
    private int bestScore;

    [ObservableProperty]
    private bool isToolsVisible;

    [ObservableProperty]
    private bool isGameOver;

    [ObservableProperty]
    private string gameOverText = string.Empty;

    /// <summary>Reading panel: the full text of the piece the player last touched.</summary>
    [ObservableProperty]
    private string focusTitle = "READING PANEL";

    [ObservableProperty]
    private string focusText = "Tap or drag any piece to read it in full here.";

    [ObservableProperty]
    private int boardVersion;

    public bool IsNotBusy => !IsBusy;
    public IReadOnlyList<string> AiProviders => AiProviderPreference.Choices;
    [ObservableProperty] private string selectedAiProvider = AiProviderPreference.Current;
    partial void OnSelectedAiProviderChanged(string value) => AiProviderPreference.Current = value;

    public MainViewModel(QuizApiClient apiClient, LocalQuizStore store)
    {
        this.apiClient = apiClient;
        this.store = store;
        IsOnline = !apiClient.IsOffline;
        Title = quiz.Title;
        CustomQuizTitle = quiz.Title;
        for (var index = 0; index < QuizEntries.Count && index < quiz.Blocks.Count; index++)
        {
            QuizEntries[index].Term = quiz.Blocks[index].Term;
            QuizEntries[index].Definition = quiz.Blocks[index].Definition;
        }
        ShowSetup();
    }

    public BlastEngine Engine => engine;

    /// <summary>Raised after every placed piece so the board view can play its effects.</summary>
    public event Action<BlastPlaceResult>? MoveResolved;

    [RelayCommand]
    private Task BackToMenu() { ShowSetup(); return Shell.Current.GoToAsync("//gamemode_selection"); }

    [RelayCommand]
    private void ToggleTools() => IsToolsVisible = !IsToolsVisible;

    [RelayCommand]
    private void PlayAgain() => StartNewGame();

    [RelayCommand]
    private Task CreateQuiz()
    {
        IsToolsVisible = false;
        return Shell.Current.GoToAsync($"quizeditor?mode={QuizMode.BlockBlast}&target=BlockBlast");
    }

    [RelayCommand]
    private Task OpenMyQuizzes()
    {
        IsToolsVisible = false;
        return Shell.Current.GoToAsync($"quizlibrary?mode={QuizMode.BlockBlast}");
    }

    /// <summary>Called by the page every time it appears.</summary>
    public async Task OnAppearingAsync()
    {
        if(profile!=StudyProfile.Key) { profile=StudyProfile.Key; ShowSetup(); quiz=SampleQuiz(); activeQuizId="sample-blockblast"; Title=quiz.Title; CustomQuizTitle=quiz.Title; QuizEntries.Clear(); foreach(var b in quiz.Blocks)QuizEntries.Add(new QuizEntryViewModel{Term=b.Term,Definition=b.Definition}); FocusText="Choose a quiz to start."; FocusTitle="READING PANEL"; GameOverText=""; BestScore=0; }
        else if(IsPlaying && !StudyProgress.IsSample(activeQuizId) && await store.GetAsync(activeQuizId) is null)ShowSetup();
        SelectedAiProvider = AiProviderPreference.Current;
        IsOnline = !apiClient.IsOffline;

        if (store.PendingPlayId is not { } id)
        {
            return;
        }

        store.PendingPlayId = null;
        var saved = await store.GetAsync(id);
        if (saved is null)
        {
            return;
        }

        var loaded = saved.ToBlockBlastQuiz();
        if (loaded.Blocks.Count < QuizLimits.MinBlockBlastPairs)
        {
            StatusMessage = "That quiz needs at least two pairs to play.";
            return;
        }

        activeQuizId = saved.Id;
        quiz = loaded;
        Title = loaded.Title;
        CustomQuizTitle = loaded.Title;
        QuizEntries.Clear();
        foreach (var block in loaded.Blocks)
        {
            QuizEntries.Add(new QuizEntryViewModel { Term = block.Term, Definition = block.Definition });
        }

        StartNewGame();
        IsEditorVisible = false;
        IsToolsVisible = false;
        StatusMessage = $"Loaded \"{loaded.Title}\" ({loaded.Blocks.Count} pairs). Match question and answer in either order, edge to edge.";
    }

    [RelayCommand]
    private async Task ImportQuizFromImage()
    {
        if (IsBusy) return;
        if (apiClient.IsOffline)
        {
            StatusMessage = QuizApiClient.OfflineMessage;
            return;
        }

        try
        {
            var file = await StudyFilePicker.PickAsync();
            if (file is null)
            {
                return;
            }

            await GenerateQuizFromDocument(file);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the file picker: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task CaptureQuizImage()
    {
        if (IsBusy) return;
        if (apiClient.IsOffline)
        {
            StatusMessage = QuizApiClient.OfflineMessage;
            return;
        }

        try
        {
            var file = await StudyFilePicker.CaptureAsync();
            if (file is null)
            {
                return;
            }

            await GenerateQuizFromDocument(file);
        }
        catch (PermissionException)
        {
            StatusMessage = "Camera permission was denied. Enable camera access in the device settings and try again.";
        }
        catch (FeatureNotSupportedException)
        {
            StatusMessage = "Camera capture is not available on this device. Use Import image or PDF instead.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the camera: {exception.Message}";
        }
    }

    private async Task GenerateQuizFromDocument(FileResult file)
    {
        try
        {
            IsBusy = true;
            StatusMessage = $"Generating quiz with {SelectedAiProvider}...";

            // Title is null so the AI picks one from the document
            // (CustomQuizTitle defaults to "Networking basics", which would be forced onto every quiz).
            var generated = await apiClient.GenerateQuizAsync(file, null, CancellationToken.None, SelectedAiProvider);
            if (generated is null || generated.Blocks.Count == 0)
            {
                StatusMessage = "The AI returned no quiz pairs. Try again or enter pairs manually.";
                return;
            }

            var saved = new SavedQuiz { Title=generated.Title, Mode=QuizMode.BlockBlast, Items=generated.Blocks.Select(b=>new SavedQuestion{Question=b.Term,Answer=b.Definition}).ToList() };
            await store.SaveAsync(saved);
            StatusMessage = $"Generated {saved.Items.Count} pairs. Review them before playing.";
            await Shell.Current.GoToAsync($"quizeditor?mode=BlockBlast&id={saved.Id}&target=BlockBlast");
        }
        catch (Exception exception)
        {
            StatusMessage = StudyErrors.Friendly(exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task StartCustomQuiz()
    {
        var blocks = QuizEntries
            .Select(entry => new GameBlock { Term = entry.Term.Trim(), Definition = entry.Definition.Trim() })
            .Where(block => !string.IsNullOrWhiteSpace(block.Term) && !string.IsNullOrWhiteSpace(block.Definition))
            .ToArray();

        if (blocks.Length < 2)
        {
            StatusMessage = "Add at least two complete question and answer pairs.";
            IsEditorVisible = true;
            IsToolsVisible = true;
            return;
        }

        quiz = new Quiz
        {
            Title = string.IsNullOrWhiteSpace(CustomQuizTitle) ? "Custom quiz" : CustomQuizTitle.Trim(),
            Blocks = blocks
        };
        Title = quiz.Title;
        var saved = new SavedQuiz { Title=quiz.Title,Mode=QuizMode.BlockBlast,Items=blocks.Select(b=>new SavedQuestion{Question=b.Term,Answer=b.Definition}).ToList() };
        try { StudyProfile.Require(profile); await store.SaveAsync(saved); activeQuizId=saved.Id; } catch(Exception ex){StatusMessage=StudyErrors.Friendly(ex);return;}
        StartNewGame();
        IsEditorVisible = false;
        IsToolsVisible = false;
        StatusMessage = $"Custom quiz loaded with {blocks.Length} pairs. Match question and answer in either order, edge to edge.";
    }

    [RelayCommand]
    private void StartNewGame()
    {
        StudyProfile.Require(profile);
        engine.StartNewGame(quiz.Blocks);
        matchHistory.Clear();
        IsPlaying=true;
        sessionTimer.Restart();
        Hearts = engine.Hearts;
        BestScore = Preferences.Default.Get(BestScoreKey(), 0);
        startingBestScore = BestScore;
        announcedHighScore = false;
        Score = 0;
        MatchedPairs = 0;
        Combo = 0;
        MatchFeedback = string.Empty;
        IsGameOver = false;
        GameOverText = string.Empty;
        IsToolsVisible = false;
        FocusTitle = "READING PANEL";
        FocusText = "Tap or drag any piece to read it in full here.";
        StatusMessage = "Match question and answer in either order. Touch a side, not a corner. Fill a row or column to blast it.";
        BoardVersion++;
    }

    /// <summary>Called by the page when the player touches a piece.</summary>
    public void FocusPiece(BlastPiece piece)
    {
        FocusTitle = piece.IsJunk ? "GREY JUNK BLOCK" : piece.IsQuestion ? "QUESTION" : "ANSWER";
        FocusText = piece.Text;
    }

    public bool TryPlacePiece(BlastPiece piece, int row, int column)
    {
        if (IsBusy || IsGameOver || !IsPlaying) return false;
        var wave = engine.Waves;
        var result = engine.Place(piece, row, column);
        if (!result.Success)
        {
            StatusMessage = "That piece doesn't fit there. Drop it on empty squares.";
            BoardVersion++;
            return false;
        }

        Score = engine.Score;
        Hearts = engine.Hearts;
        Combo = engine.Streak;
        MatchedPairs = engine.MatchedPairs;
        MatchFeedback = result.Headline;

        if (Score > BestScore)
        {
            BestScore = Score;
            Preferences.Default.Set(BestScoreKey(), BestScore);
        }

        if (!announcedHighScore && startingBestScore > 0 && Score > startingBestScore)
        {
            result.IsNewHighScore = true;
            announcedHighScore = true;
        }

        StatusMessage = Describe(result);

        if (result.InteractionQuestion is { } question && result.InteractionAnswer is { } answer)
        {
            var b = engine.Blocks[question.PairIndex];
            matchHistory.Add((b.Term, b.Definition, answer.Text, !result.WrongMatch, wave));
            StudyProgress.Attempt(activeQuizId, quiz.Title, "BlockBlast", b.Term, b.Definition,
                !result.WrongMatch, given: answer.Text);
        }
        if(!result.GameOver) { if(result.WrongMatch) StudyFeedback.Play("wrong"); else if(result.ClearedRows.Count+result.ClearedColumns.Count>0) StudyFeedback.Play("clear"); else if(result.LinkedPieces.Count>0) StudyFeedback.Play("correct"); }
        if (result.GameOver)
        {
            FinishGame();
        }

        MoveResolved?.Invoke(result);
        BoardVersion++;
        return true;
    }

    private string Describe(BlastPlaceResult result)
    {
        var parts = new List<string>();

        if (result.InteractionQuestion is { } question && result.InteractionAnswer is not null)
        {
            var block = engine.Blocks[question.PairIndex];
            if (result.LinkedPieces.Count > 0)
            {
                parts.Add($"Correct: {block.Term} — {block.Definition}");
            }
            else if (result.WrongMatch)
            {
                parts.Add($"Incorrect. {block.Term} → {block.Definition}. One heart lost ({Hearts} left)." + (result.GameOver ? "" : " Retry queued."));
            }
        }

        var lines = result.ClearedRows.Count + result.ClearedColumns.Count;
        if (lines > 0)
        {
            parts.Add(lines == 1 ? "Line blasted!" : $"{lines} lines blasted!");
        }

        if (result.PerfectClear && !result.WrongMatch)
        {
            parts.Add("PERFECT CLEAR!");
        }
        if (result.IsNewHighScore) parts.Add("New personal best!");

        if (result.Streak >= 2 && !result.WrongMatch)
        {
            parts.Add($"Streak ×{result.Streak}");
        }

        if (parts.Count == 0)
        {
            parts.Add(result.NewWave ? "New pieces ready." : "Placed.");
        }

        if (result.GameOver)
        {
            parts.Add(Hearts == 0 ? "All hearts lost!" : engine.NoUniqueBlocksAvailable ? "All usable questions and answers are already on the board." : "No room left for the pieces in your tray!");
        }

        return string.Join("  ", parts);
    }

    private void FinishGame()
    {
        IsGameOver = true;
        sessionTimer.Stop();
        StudyFeedback.Play("over");

        var reason = engine.Hearts == 0 ? "All three hearts lost." : engine.NoUniqueBlocksAvailable ? "All usable questions and answers are already on the board. Match the waiting pairs sooner next game." : "No pieces fit on the board.";
        StudyProgress.Session(activeQuizId,quiz.Title,"BlockBlast",engine.Score,engine.MatchedPairs,engine.WrongMatches,sessionTimer.Elapsed.TotalSeconds,engine.BestStreak,engine.LinesCleared,reason);
        var total=engine.MatchedPairs+engine.WrongMatches;
        var text = $"{(total==0?"No matches attempted":$"Match accuracy: {100.0*engine.MatchedPairs/total:F1}%")} • {engine.LinesCleared} lines cleared\n{sessionTimer.Elapsed:mm\\:ss} elapsed\n" + reason + "\n\n" + $"Score {engine.Score} (best {BestScore})\n" +
                   $"Matches {engine.MatchedPairs}  •  Wrong {engine.WrongMatches}  •  Best streak {engine.BestStreak}";

        var review = engine.MissedPairs
            .Take(3)
            .Select(index => $"• {engine.Blocks[index].Term} → {engine.Blocks[index].Definition}")
            .ToList();
        if (review.Count > 0)
        {
            text += "\n\nReview these:\n" + string.Join("\n", review);
        }

        GameOverText = text;
    }

    private string BestScoreKey() => $"snapblast_best_{StudyProfile.Key}_{activeQuizId}";
}

