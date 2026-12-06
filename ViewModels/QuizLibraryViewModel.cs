using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SnapBlast.Models;
using SnapBlast.Services;

namespace SnapBlast.ViewModels;

/// <summary>One saved quiz in the "My quizzes" list.</summary>
public partial class SavedQuizItemViewModel : ObservableObject
{
    private readonly Func<SavedQuizItemViewModel, Task> play;
    private readonly Func<SavedQuizItemViewModel, Task> edit;
    private readonly Func<SavedQuizItemViewModel, Task> delete;

    public SavedQuizItemViewModel(
        SavedQuiz quiz,
        Func<SavedQuizItemViewModel, Task> play,
        Func<SavedQuizItemViewModel, Task> edit,
        Func<SavedQuizItemViewModel, Task> delete)
    {
        this.play = play;
        this.edit = edit;
        this.delete = delete;

        Id = quiz.Id;
        Title = quiz.Title;
        var count = quiz.Items.Count;
        var unit = quiz.Mode == QuizMode.BlockBlast ? "pair" : "question";
        Subtitle = $"{count} {unit}{(count == 1 ? string.Empty : "s")} • edited {quiz.UpdatedUtc.ToLocalTime():MMM d, yyyy}";
    }

    public string Id { get; }
    public string Title { get; }
    public string Subtitle { get; }

    [RelayCommand]
    private Task Play() => play(this);

    [RelayCommand]
    private Task Edit() => edit(this);

    [RelayCommand]
    private Task Delete() => delete(this);
}

/// <summary>
/// Lists the saved quizzes for one game mode. Navigate with: quizlibrary?mode=BlockBlast
/// </summary>
public partial class QuizLibraryViewModel : ObservableObject, IQueryAttributable
{
    private readonly LocalQuizStore store;

    public QuizLibraryViewModel(LocalQuizStore store)
    {
        this.store = store;
    }

    public ObservableCollection<SavedQuizItemViewModel> Quizzes { get; } = [];

    public QuizMode Mode { get; private set; } = QuizMode.BlockBlast;

    public string PageTitle => Mode == QuizMode.BlockBlast ? "My Block Blast quizzes" : "My multiple choice quizzes";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string statusMessage = string.Empty;

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    [ObservableProperty] private bool isBusy;
    private int pendingLoads;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("mode", out var value) && Enum.TryParse<QuizMode>(value?.ToString(), out var mode))
        {
            Mode = mode;
            OnPropertyChanged(nameof(PageTitle));
        }
    }

    /// <summary>Called every time the page appears, so edits made in the editor show up straight away.</summary>
    public async Task LoadAsync()
    {
        var mode = Mode;
        pendingLoads++;
        IsBusy = true;
        try
        {
            var saved = await store.GetAllAsync(mode);
            if (mode != Mode)
            {
                return; // the mode changed while loading; a newer load is running
            }

            Quizzes.Clear();
            foreach (var quiz in saved)
            {
                Quizzes.Add(new SavedQuizItemViewModel(quiz, PlayAsync, EditAsync, DeleteAsync));
            }

            StatusMessage = string.Empty;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not load your quizzes: {exception.Message}";
        }
        finally
        {
            IsBusy = --pendingLoads > 0;
        }
    }

    [RelayCommand]
    private Task CreateQuiz() => Shell.Current.GoToAsync($"quizeditor?mode={Mode}");

    [RelayCommand]
    private Task Back() => Shell.Current.GoToAsync("..");

    private Task PlayAsync(SavedQuizItemViewModel item)
    {
        // The game page picks this up in OnAppearing.
        store.PendingPlayId = item.Id;
        return Shell.Current.GoToAsync(Mode == QuizMode.BlockBlast ? "//blockblast" : "//multiplechoice");
    }

    private Task EditAsync(SavedQuizItemViewModel item) =>
        Shell.Current.GoToAsync($"quizeditor?mode={Mode}&id={item.Id}");

    private async Task DeleteAsync(SavedQuizItemViewModel item)
    {
        var confirmed = await Shell.Current.DisplayAlert(
            "Delete quiz",
            $"Delete \"{item.Title}\"? This can't be undone.",
            "Delete",
            "Cancel");
        if (!confirmed)
        {
            return;
        }

        try
        {
            await store.DeleteAsync(item.Id);
            Quizzes.Remove(item);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not delete the quiz: {exception.Message}";
        }
    }
}

