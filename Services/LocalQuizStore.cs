using System.Text.Json;
using SnapBlast.Models;

namespace SnapBlast.Services;

/// <summary>
/// Saves custom quizzes to a JSON file in the app's private data folder, so they work
/// with no internet connection and survive app restarts.
/// </summary>
public sealed class LocalQuizStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly string filePath = Path.Combine(FileSystem.AppDataDirectory, "saved_quizzes.json");
    private List<SavedQuiz>? quizzes;

    /// <summary>
    /// Set by the quiz library / editor right before navigating to a game page.
    /// The game page reads and clears it in OnAppearing.
    /// </summary>
    public string? PendingPlayId { get; set; }

    public async Task<IReadOnlyList<SavedQuiz>> GetAllAsync(QuizMode? mode = null)
    {
        await gate.WaitAsync();
        try
        {
            var all = await LoadAsync();
            return all.Where(quiz => mode is null || quiz.Mode == mode).OrderByDescending(quiz => quiz.UpdatedUtc).ToList();
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<SavedQuiz?> GetAsync(string id)
    {   
        await gate.WaitAsync();
        try
        {
            var all = await LoadAsync();
            return all.FirstOrDefault(quiz => quiz.Id == id);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Inserts a new quiz or replaces the one with the same Id.</summary>
    public async Task SaveAsync(SavedQuiz quiz)
    {
        await gate.WaitAsync();
        try
        {
            var all = (await LoadAsync()).ToList();
            quiz.UpdatedUtc = DateTime.UtcNow;

            var index = all.FindIndex(existing => existing.Id == quiz.Id);
            if (index >= 0)
            {
                all[index] = quiz;
            }
            else
            {
                all.Add(quiz);
            }

            await PersistAsync(all);
            quizzes = all;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task DeleteAsync(string id)
    {
        await gate.WaitAsync();
        try
        {
            var all = (await LoadAsync()).ToList();
            if (all.RemoveAll(quiz => quiz.Id == id) > 0)
            {
                await PersistAsync(all);
                quizzes = all;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<List<SavedQuiz>> LoadAsync()
    {
        if (quizzes is not null)
        {
            return quizzes;
        }

        try
        {
            if (File.Exists(filePath))
            {
                await using var stream = File.OpenRead(filePath);
                quizzes = await JsonSerializer.DeserializeAsync<List<SavedQuiz>>(stream, JsonOptions) ?? [];
                return quizzes;
            }
        }
        catch (JsonException ex)
        {
            // Do not overwrite an unreadable library with an empty one.
            try { File.Copy(filePath, filePath + ".corrupt", overwrite: true); } catch (IOException) { }
            throw new InvalidOperationException("Saved quizzes could not be read. The original file was kept; restore a backup before saving new quizzes.", ex);
        }

        quizzes = [];
        return quizzes;
    }

    private async Task PersistAsync(List<SavedQuiz> all)
    {
        // Write to a temp file first so a crash mid-write cannot destroy the existing data.
        var tempPath = filePath + ".tmp";
        await File.WriteAllTextAsync(tempPath, JsonSerializer.Serialize(all, JsonOptions));
        File.Move(tempPath, filePath, overwrite: true);
    }
}

