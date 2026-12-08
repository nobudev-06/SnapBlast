namespace SnapBlast.Services;

public static class AiProviderPreference
{
    private const string Key = "snapblast_ai_provider";
    public static IReadOnlyList<string> Choices { get; } = new[] { "Gemini", "Groq", "OpenRouter" };
    public static string Current
    {
        get { var value = Preferences.Default.Get(Key, "Gemini"); return Choices.Contains(value) ? value : "Gemini"; }
        set { if (Choices.Contains(value)) Preferences.Default.Set(Key, value); }
    }
}

