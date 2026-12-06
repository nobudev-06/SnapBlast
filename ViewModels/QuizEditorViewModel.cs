using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SnapBlast.Models;
using SnapBlast.Services;

namespace SnapBlast.ViewModels;

/// <summary>
/// Create or edit a custom quiz. Navigate with:
///   quizeditor?mode=BlockBlast              (new quiz)
///   quizeditor?mode=MultipleChoice&amp;id=... (edit a saved quiz)
/// </summary>
public partial class QuizEditorViewModel : ObservableObject, IQueryAttributable
{
    private readonly LocalQuizStore store;
    private readonly string profile=StudyProfile.Key;
    private string? quizId;
    private string loadedKey = string.Empty;
    private string target = "General";
    [ObservableProperty] private string subject = "Unsorted";

    public QuizEditorViewModel(LocalQuizStore store)
    {
        this.store = store;
        Items.CollectionChanged += (_, _) =>
        {
            Renumber();
            OnPropertyChanged(nameof(CountText));
        };
    }

    public ObservableCollection<EditableQuestionViewModel> Items { get; } = [];

    public QuizMode Mode { get; private set; } = QuizMode.BlockBlast;
    public bool IsMultipleChoice => Mode == QuizMode.MultipleChoice;
    public string PageTitle => $"{(quizId is null ? "New" : "Edit")} {(IsMultipleChoice ? "multiple choice" : "general")} quiz";
    public string AddItemText => IsMultipleChoice ? "+ Add question" : "+ Add pair";

    public string CountText => IsMultipleChoice
        ? $"{Items.Count} of up to {MaxItems} questions"
        : $"{Items.Count} pairs (at least {MinItems}, up to {MaxItems})";

    [ObservableProperty]
    private string quizTitle = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    private bool isBusy;

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool IsNotBusy => !IsBusy;

    private int MinItems => 1;
    private int MaxItems => IsMultipleChoice ? QuizLimits.MaxQuestions : QuizLimits.MaxBlockBlastPairs;
    private string ItemWord => IsMultipleChoice ? "question" : "pair";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        target = query.TryGetValue("target", out var targetValue) ? targetValue?.ToString() ?? "General" : "General";
        var modeText = query.TryGetValue("mode", out var modeValue) ? modeValue?.ToString() : null;
        var id = query.TryGetValue("id", out var idValue) ? idValue?.ToString() : null;

        // Shell can deliver the same query more than once; only react to a new one.
        var key = $"{modeText}|{id}";
        if (key == loadedKey)
        {
            return;
        }

        loadedKey = key;
        var mode = Enum.TryParse<QuizMode>(modeText, out var parsed) ? parsed : QuizMode.BlockBlast;

        if (string.IsNullOrEmpty(id))
        {
            StartNew(mode);
        }
        else
        {
            _ = LoadExistingAsync(id, mode);
        }
    }

    private void StartNew(QuizMode mode)
    {
        Mode = mode;
        quizId = null;
        Subject = "Unsorted";
        QuizTitle = string.Empty;
        Items.Clear();
        for (var index = 0; index < 3; index++)
        {
            Items.Add(CreateItem(null));
        }

        RefreshModeText();
    }

    private async Task LoadExistingAsync(string id, QuizMode fallbackMode)
    {
        try
        {
            var saved = await store.GetAsync(id);
            if (saved is null)
            {
                StartNew(fallbackMode);
                StatusMessage = "That quiz could not be found, so a new one was started.";
                return;
            }

            Mode = saved.Mode;
            quizId = saved.Id;
            Subject = saved.Subject;
            QuizTitle = saved.Title;
            Items.Clear();
            foreach (var item in saved.Items)
            {
                Items.Add(CreateItem(item));
            }

            RefreshModeText();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the quiz: {exception.Message}";
        }
    }

    private void RefreshModeText()
    {
        OnPropertyChanged(nameof(IsMultipleChoice));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(AddItemText));
        OnPropertyChanged(nameof(CountText));
        Renumber();
    }

    private EditableQuestionViewModel CreateItem(SavedQuestion? source) =>
        new(IsMultipleChoice, RemoveItem, source);

    private void Renumber()
    {
        var label = IsMultipleChoice ? "Question" : "Pair";
        for (var index = 0; index < Items.Count; index++)
        {
            Items[index].Heading = $"{label} {index + 1}";
            Items[index].CanRemove = Items.Count > MinItems;
        }
    }

    private string Plural(int count) => count == 1 ? $"1 {ItemWord}" : $"{count} {ItemWord}s";

    private void RemoveItem(EditableQuestionViewModel item)
    {
        if (Items.Count <= MinItems)
        {
            StatusMessage = $"A quiz needs at least {Plural(MinItems)}.";
            return;
        }

        Items.Remove(item);
        StatusMessage = string.Empty;
    }

    [RelayCommand]
    private void AddItem()
    {
        if (Items.Count >= MaxItems)
        {
            StatusMessage = IsMultipleChoice
                ? $"A quiz can have at most {MaxItems} questions."
                : $"A Block Blast quiz can have at most {MaxItems} pairs.";
            return;
        }

        Items.Add(CreateItem(null));
        StatusMessage = string.Empty;
    }

    /// <summary>Validates the form. Returns null (and sets StatusMessage) when something is wrong.</summary>
    private SavedQuiz? BuildQuiz()
    {
        var title = QuizTitle.Trim();
        if (title.Length == 0)
        {
            StatusMessage = "Give your quiz a title.";
            return null;
        }

        var label = IsMultipleChoice ? "Question" : "Pair";
        var items = new List<SavedQuestion>();

        for (var index = 0; index < Items.Count; index++)
        {
            var item = Items[index];
            var question = item.Question.Trim();
            var answer = item.Answer.Trim();
            var wrong = item.WrongAnswers
                .Select(entry => entry.Text.Trim())
                .Where(text => text.Length > 0 && !text.Equals(answer, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Rows left completely empty are ignored.
            if (question.Length == 0 && answer.Length == 0 && wrong.Count == 0)
            {
                continue;
            }

            if (question.Length == 0 || answer.Length == 0)
            {
                StatusMessage = IsMultipleChoice
                    ? $"{label} {index + 1} needs both a question and a correct answer."
                    : $"{label} {index + 1} needs both a term and a definition.";
                return null;
            }

            if (IsMultipleChoice && wrong.Count < QuizLimits.MinWrongAnswers)
            {
                StatusMessage = $"{label} {index + 1} needs exactly three different wrong answers.";
                return null;
            }

            items.Add(new SavedQuestion
            {
                Question = question,
                Answer = answer,
                WrongAnswers = IsMultipleChoice ? wrong : new List<string>()
            });
        }

        if (items.Count < MinItems)
        {
            StatusMessage = $"Add at least {Plural(MinItems)} to save this quiz.";
            return null;
        }

        return new SavedQuiz
        {
            Id = quizId ?? Guid.NewGuid().ToString("N"),
            Title = title,
            Mode = Mode,
            Subject = string.IsNullOrWhiteSpace(Subject) ? "Unsorted" : Subject.Trim(),
            Items = items
        };
    }

    [RelayCommand]
    private async Task Save()
    {
        if (IsBusy) return;
        var quiz = BuildQuiz();
        if (quiz is null) return;

        try
        {
            IsBusy = true;
            StudyProfile.Require(profile);
            await store.SaveAsync(quiz);
            await Shell.Current.GoToAsync("..");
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
    private async Task SaveAndPlay()
    {
        if (IsBusy) return;
        var quiz = BuildQuiz();
        if (quiz is null) return;

        try
        {
            IsBusy = true;
            StudyProfile.Require(profile);
            await store.SaveAsync(quiz);
            if(target is "Flashcards" or "Identification") { await Shell.Current.GoToAsync($"studyplay?mode={target}&id={quiz.Id}"); return; }
            if(target=="General")
            {
                var choices = new List<string>{"Flashcards","Identification"};
                if(quiz.Items.Count>=2)choices.Add("BlockBlast");
                if(quiz.Mode==QuizMode.MultipleChoice)choices.Add("MultipleChoice");
                var chosen=await Shell.Current.DisplayActionSheetAsync("Play with this quiz","Cancel",null,choices.ToArray());
                if(chosen is null || chosen=="Cancel"){await Shell.Current.GoToAsync("..");return;}
                target=chosen;
                if(target is "Flashcards" or "Identification") { await Shell.Current.GoToAsync($"studyplay?mode={target}&id={quiz.Id}"); return; }
            }
            if(target=="BlockBlast" && quiz.Items.Count<2){StatusMessage="Saved. Block Blast requires at least two pairs.";return;}
            store.PendingPlayId = quiz.Id;
            await Shell.Current.GoToAsync(target=="BlockBlast"?"//blockblast":"//multiplechoice");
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
    private Task Cancel() => Shell.Current.GoToAsync("..");
}

