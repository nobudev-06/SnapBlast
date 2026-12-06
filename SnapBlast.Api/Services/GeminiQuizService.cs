using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SnapBlast.Api.Models;

namespace SnapBlast.Api.Services;

public sealed class GeminiQuizService(HttpClient httpClient, IOptions<GeminiOptions> options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<GeneratedQuizPayload> RequestAsync(Stream document, string contentType, string prompt, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.ApiKey)) throw new InvalidOperationException("Gemini:ApiKey is not configured.");

        await using var memory = new MemoryStream();
        await document.CopyToAsync(memory, cancellationToken);
        var encoded = Convert.ToBase64String(memory.ToArray());
        var request = new
        {
            contents = new[] { new { parts = new object[] { new { text = prompt }, new { inline_data = new { mime_type = contentType, data = encoded } } } } },
            generationConfig = new { response_mime_type = "application/json", temperature = 0.3 }
        };

        using var response = await httpClient.PostAsJsonAsync($"v1beta/models/{settings.Model}:generateContent?key={Uri.EscapeDataString(settings.ApiKey)}", request, JsonOptions, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Surface Google's own error text (bad key, retired model name, quota...) instead of a bare status code.
            throw new HttpRequestException($"Gemini returned HTTP {(int)response.StatusCode}. Check quota, model and API key; try again or choose Groq.");
        }

        using var json = JsonDocument.Parse(body);
        if (!json.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("Gemini returned no result (the document may have been blocked).");
        }

        if(candidates[0].TryGetProperty("finishReason",out var reason) && reason.GetString()=="MAX_TOKENS") throw new InvalidOperationException("Gemini ran out of output tokens. Try a smaller source section.");
        var text = candidates[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString();
        return JsonSerializer.Deserialize<GeneratedQuizPayload>(StripCodeFence(text ?? string.Empty), JsonOptions)
            ?? throw new InvalidOperationException("Gemini returned an empty quiz.");
    }

    // Models sometimes wrap JSON in ```json fences even when told not to.
    internal static string StripCodeFence(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```")) return trimmed;
        var firstNewLine = trimmed.IndexOf('\n');
        var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        return firstNewLine >= 0 && lastFence > firstNewLine ? trimmed[(firstNewLine + 1)..lastFence].Trim() : trimmed;
    }
}
