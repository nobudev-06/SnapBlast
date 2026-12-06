namespace SnapBlast.Services;

public static class AiProviderPreference
{
    private const string Key = "snapblast_ai_provider";
    public static IReadOnlyList<string> Choices { get; } = new[] { "Gemini", "Groq" };
    public static string Current
    {
        get => Preferences.Default.Get(Key, "Gemini") == "Groq" ? "Groq" : "Gemini";
        set { if (Choices.Contains(value)) Preferences.Default.Set(Key, value); }
    }
}

