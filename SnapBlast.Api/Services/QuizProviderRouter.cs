using SnapBlast.Api.Models;

namespace SnapBlast.Api.Services;

public sealed class QuizProviderRouter(GeminiQuizService gemini, GroqQuizService groq)
{
    /// <summary>Block Blast: term/definition pairs (distractors optional).</summary>
    public async Task<GeneratedQuizPayload> GenerateAsync(Stream document, string contentType, string? requestedTitle, string provider, CancellationToken cancellationToken)
    {
        var prompt = "Extract the study material and generate a quiz. Return ONLY valid JSON matching this schema: {\"title\":\"string\",\"blocks\":[{\"term\":\"question or concept\",\"definition\":\"correct answer or explanation\",\"distractors\":[\"optional wrong answer\"]}]}. Create 2 to 32 high-quality pairs. Do not include markdown fences. " + TitleHint(requestedTitle);
        var payload = await RequestAsync(document, contentType, prompt, provider, cancellationToken);
        if (string.IsNullOrWhiteSpace(payload.Title) || payload.Blocks is null || payload.Blocks.Count is < 2 or > 32 || payload.Blocks.Any(block => block is null || string.IsNullOrWhiteSpace(block.Term) || string.IsNullOrWhiteSpace(block.Definition)))
        {
            throw new InvalidOperationException("The selected AI returned an invalid quiz payload.");
        }

        return payload;
    }

    /// <summary>Multiple choice: each block is a question, its correct answer, and up to 3 wrong answers.</summary>
    public async Task<GeneratedQuizPayload> GenerateMultipleChoiceAsync(Stream document, string contentType, string? requestedTitle, string provider, CancellationToken cancellationToken)
    {
        var prompt = "Extract the study material from this document and write multiple-choice quiz questions about it. Return ONLY valid JSON matching this schema: {\"title\":\"string\",\"blocks\":[{\"term\":\"the question text\",\"definition\":\"the single correct answer\",\"distractors\":[\"wrong answer 1\",\"wrong answer 2\",\"wrong answer 3\"]}]}. Create 5 to 20 questions. Every question must have exactly 3 plausible but clearly incorrect distractors that are similar in length and style to the correct answer. Do not include markdown fences. " + TitleHint(requestedTitle);
        var payload = await RequestAsync(document, contentType, prompt, provider, cancellationToken);

        var blocks = (payload.Blocks ?? []).Where(block => block is not null).Select(ToMultipleChoiceBlock).OfType<GameBlockResponse>().Take(32).ToList();
        if (string.IsNullOrWhiteSpace(payload.Title) || blocks.Count < 2)
        {
            throw new InvalidOperationException("The selected AI returned too few usable multiple-choice questions.");
        }

        return new GeneratedQuizPayload { Title = payload.Title.Trim(), Blocks = blocks };
    }

    // Cleans one AI-generated question: trims, removes blank/duplicate/identical-to-answer distractors, keeps at most 3.
    private static GameBlockResponse? ToMultipleChoiceBlock(GameBlockResponse block)
    {
        var question = block.Term?.Trim();
        var answer = block.Definition?.Trim();
        if (string.IsNullOrEmpty(question) || string.IsNullOrEmpty(answer)) return null;

        var wrong = (block.Distractors ?? Array.Empty<string>())
            .Select(item => item?.Trim() ?? string.Empty)
            .Where(item => item.Length > 0 && !item.Equals(answer, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();

        return wrong.Count < 2 ? null : new GameBlockResponse { Term = question, Definition = answer, Distractors = wrong };
    }

    private static string TitleHint(string? requestedTitle) =>
        string.IsNullOrWhiteSpace(requestedTitle) ? string.Empty : $"Use this title: {requestedTitle.Trim()}.";

    private Task<GeneratedQuizPayload> RequestAsync(Stream document, string contentType, string prompt, string provider, CancellationToken cancellationToken) =>
        provider.Equals("Groq", StringComparison.OrdinalIgnoreCase)
            ? groq.RequestAsync(document, contentType, prompt, cancellationToken)
            : gemini.RequestAsync(document, contentType, prompt, cancellationToken);
}

