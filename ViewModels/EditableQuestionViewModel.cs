using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SnapBlast.Models;

namespace SnapBlast.ViewModels;

/// <summary>One editable wrong-answer text box in the multiple-choice editor.</summary>
public partial class WrongAnswerEntryViewModel : ObservableObject
{
    private readonly Action<WrongAnswerEntryViewModel> removeSelf;

    public WrongAnswerEntryViewModel(string text, Action<WrongAnswerEntryViewModel> removeSelf)
    {
        Text = text;
        this.removeSelf = removeSelf;
    }

    [ObservableProperty]
    private string text = string.Empty;

    [ObservableProperty]
    private bool canRemove = true;

    [RelayCommand]
    private void Remove() => removeSelf(this);
}

/// <summary>
/// One row in the quiz editor: a term/definition pair (Block Blast)
/// or a question with a correct answer and wrong answers (multiple choice).
/// </summary>
public partial class EditableQuestionViewModel : ObservableObject
{
    private readonly Action<EditableQuestionViewModel> removeSelf;

    public EditableQuestionViewModel(bool isMultipleChoice, Action<EditableQuestionViewModel> removeSelf, SavedQuestion? source = null)
    {
        IsMultipleChoice = isMultipleChoice;
        this.removeSelf = removeSelf;
        WrongAnswers.CollectionChanged += (_, _) => RefreshWrongAnswerState();

        Question = source?.Question ?? string.Empty;
        Answer = source?.Answer ?? string.Empty;

        if (isMultipleChoice)
        {
            if (source is not null)
            {
                foreach (var wrong in source.WrongAnswers.Take(QuizLimits.MaxWrongAnswers))
                {
                    AddWrongAnswerCore(wrong);
                }
            }

            // New questions start with three empty slots; saved ones keep what they had (at least one).
            var minimumSlots = source is null ? QuizLimits.MaxWrongAnswers : QuizLimits.MinWrongAnswers;
            while (WrongAnswers.Count < minimumSlots)
            {
                AddWrongAnswerCore(string.Empty);
            }
        }
    }

    public bool IsMultipleChoice { get; }
    public string QuestionPlaceholder => IsMultipleChoice ? "Question" : "Term / question";
    public string AnswerPlaceholder => IsMultipleChoice ? "Correct answer" : "Definition / answer";

    public ObservableCollection<WrongAnswerEntryViewModel> WrongAnswers { get; } = [];

    [ObservableProperty]
    private string heading = string.Empty;

    [ObservableProperty]
    private string question = string.Empty;

    [ObservableProperty]
    private string answer = string.Empty;

    [ObservableProperty]
    private bool canRemove = true;

    public bool CanAddWrongAnswer => WrongAnswers.Count < QuizLimits.MaxWrongAnswers;

    [RelayCommand]
    private void Remove() => removeSelf(this);

    [RelayCommand]
    private void AddWrongAnswer()
    {
        if (CanAddWrongAnswer)
        {
            AddWrongAnswerCore(string.Empty);
        }
    }

    private void AddWrongAnswerCore(string text) =>
        WrongAnswers.Add(new WrongAnswerEntryViewModel(text, RemoveWrongAnswer));

    private void RemoveWrongAnswer(WrongAnswerEntryViewModel entry)
    {
        if (WrongAnswers.Count > QuizLimits.MinWrongAnswers)
        {
            WrongAnswers.Remove(entry);
        }
    }

    private void RefreshWrongAnswerState()
    {
        OnPropertyChanged(nameof(CanAddWrongAnswer));
        var canRemoveAny = WrongAnswers.Count > QuizLimits.MinWrongAnswers;
        foreach (var entry in WrongAnswers)
        {
            entry.CanRemove = canRemoveAny;
        }
    }
}
