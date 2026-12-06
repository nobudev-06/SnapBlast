using System.Text.Json.Serialization;

namespace SnapBlast.Models;

public enum QuizMode
{
    BlockBlast,
    MultipleChoice
}

/// <summary>Size limits shared by the quiz editor and the saved-quiz loader.</summary>
public static class QuizLimits
{
    // Block Blast needs at least two pairs (a decoy is another pair's text). The game cycles through
    // the pairs endlessly, so there is no board-size limit any more.
    public const int MinBlockBlastPairs = 2;
    public const int MaxBlockBlastPairs = 10000;

    public const int MinQuestions = 1;
    public const int MaxQuestions = 10000;

    public const int MinWrongAnswers = 3;
    public const int MaxWrongAnswers = 3;
}

/// <summary>
/// One quiz saved on the device. Block Blast uses Question/Answer as Term/Definition;
/// multiple choice also uses WrongAnswers.
/// </summary>
public sealed class SavedQuiz
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public string Subject { get; set; } = "Unsorted";

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public QuizMode Mode { get; set; }

    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public List<SavedQuestion> Items { get; set; } = [];

    public Quiz ToBlockBlastQuiz() => new()
    {
        Title = Title,
        Blocks = Items
            .Select(item => new GameBlock { Term = item.Question, Definition = item.Answer })
            .ToArray()
    };

    public List<MultipleChoiceQuestion> ToMultipleChoiceQuestions() => Items
        .Where(item => item.WrongAnswers.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 3 && !item.WrongAnswers.Any(x => string.IsNullOrWhiteSpace(x) || x.Equals(item.Answer,StringComparison.OrdinalIgnoreCase)))
        .Select(item => new MultipleChoiceQuestion(item.Question, item.Answer, item.WrongAnswers.ToArray()))
        .ToList();
}

public sealed class SavedQuestion
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public List<string> WrongAnswers { get; set; } = [];
}

