using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SnapBlast.Game;
using SnapBlast.Models;
using SnapBlast.Services;

namespace SnapBlast.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private Quiz quiz = new()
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

    private readonly BlastEngine engine = new();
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
    public string HeartsText => new string('♥', Hearts) + new string('♡', BlastEngine.MaxHearts - Hearts);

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
        StartNewGame();
    }

    public BlastEngine Engine => engine;

    /// <summary>Raised after every placed piece so the board view can play its effects.</summary>
    public event Action<BlastPlaceResult>? MoveResolved;

    [RelayCommand]
    private Task BackToMenu() => Shell.Current.GoToAsync("//gamemode_selection");

    [RelayCommand]
    private void ToggleTools() => IsToolsVisible = !IsToolsVisible;

    [RelayCommand]
    private void PlayAgain() => StartNewGame();

    [RelayCommand]
    private Task CreateQuiz()
    {
        IsToolsVisible = false;
        return Shell.Current.GoToAsync($"quizeditor?mode={QuizMode.BlockBlast}");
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
        SelectedAiProvider = AiProviderPreference.Current;
        IsOnline = !apiClient.IsOffline;

        if (store.PendingPlayId is not { } id)
        {
            return;
        }

        store.PendingPlayId = null;
        var saved = await store.GetAsync(id);
        if (saved is not { Mode: QuizMode.BlockBlast })
        {
            return;
        }

        var loaded = saved.ToBlockBlastQuiz();
        if (loaded.Blocks.Count < QuizLimits.MinBlockBlastPairs)
        {
            StatusMessage = "That quiz needs at least two pairs to play.";
            return;
        }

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
        StatusMessage = $"Loaded \"{loaded.Title}\" ({loaded.Blocks.Count} pairs). Place a question, then drop its answer next to it.";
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
                StatusMessage = "The AI returned no quiz pairs. You can enter the pairs manually.";
                IsEditorVisible = true;
                IsToolsVisible = true;
                return;
            }

            CustomQuizTitle = generated.Title;
            QuizEntries.Clear();
            foreach (var block in generated.Blocks.Take(32))
            {
                QuizEntries.Add(new QuizEntryViewModel
                {
                    Term = block.Term,
                    Definition = block.Definition
                });
            }

            StatusMessage = $"Generated {generated.Blocks.Count} quiz pairs. Review them before starting the game.";
            IsEditorVisible = true;
            IsToolsVisible = true;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Quiz generation failed: {exception.Message}";
            IsEditorVisible = true;
            IsToolsVisible = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void StartCustomQuiz()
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
        StartNewGame();
        IsEditorVisible = false;
        IsToolsVisible = false;
        StatusMessage = $"Custom quiz loaded with {blocks.Length} pairs. Place a question, then drop its answer next to it.";
    }

    [RelayCommand]
    private void StartNewGame()
    {
        engine.StartNewGame(quiz.Blocks);
        Hearts = engine.Hearts;
        BestScore = Preferences.Default.Get(BestScoreKey(), 0);
        Score = 0;
        MatchedPairs = 0;
        Combo = 0;
        MatchFeedback = string.Empty;
        IsGameOver = false;
        GameOverText = string.Empty;
        IsToolsVisible = false;
        FocusTitle = "READING PANEL";
        FocusText = "Tap or drag any piece to read it in full here.";
        StatusMessage = "1) Place a QUESTION. 2) Drop its ANSWER touching only that question. Fill a row or column to blast it.";
        BoardVersion++;
    }

    /// <summary>Called by the page when the player touches a piece.</summary>
    public void FocusPiece(BlastPiece piece)
    {
        FocusTitle = piece.IsJunk ? "WRONG ANSWER (JUNK)" : piece.IsQuestion ? "QUESTION" : "ANSWER";
        FocusText = piece.Text;
    }

    public bool TryPlacePiece(BlastPiece piece, int row, int column)
    {
        if (IsBusy || IsGameOver) return false;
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
        StatusMessage = Describe(result);

        if (Score > BestScore)
        {
            BestScore = Score;
            Preferences.Default.Set(BestScoreKey(), BestScore);
        }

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

        if (result.Placed is { } placed)
        {
            var block = engine.Blocks[placed.PairIndex];
            if (result.LinkedPieces.Count > 0)
            {
                parts.Add($"✔ {block.Term} → {block.Definition}");
            }
            else if (result.WrongMatch)
            {
                parts.Add($"✗ That answer belongs to “{block.Term}”. It turned into junk. −1 heart ({Hearts} left).");
            }
        }

        var lines = result.ClearedRows.Count + result.ClearedColumns.Count;
        if (lines > 0)
        {
            parts.Add(lines == 1 ? "Line blasted!" : $"{lines} lines blasted!");
        }

        if (result.PerfectClear)
        {
            parts.Add("PERFECT CLEAR!");
        }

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
            parts.Add(Hearts == 0 ? "All hearts lost!" : "No room left for the pieces in your tray!");
        }

        return string.Join("  ", parts);
    }

    private void FinishGame()
    {
        IsGameOver = true;

        var reason = engine.Hearts == 0 ? "All three hearts lost." : "No pieces fit on the board.";
        var text = reason + "\n\n" + $"Score {engine.Score} (best {BestScore})\n" +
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

    private string BestScoreKey() => $"snapblast_best_{quiz.Title}";
}

