using System.Text.Json;
using SnapBlast.Models;
namespace SnapBlast.Services;
public sealed class LocalQuizStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? pendingId, pendingOwner;
    public string? PendingPlayId
    {
        get => pendingOwner == StudyProfile.Key ? pendingId : null;
        set { pendingOwner = StudyProfile.Key; pendingId = value; }
    }
    public async Task<IReadOnlyList<SavedQuiz>> GetAllAsync(QuizMode? mode = null)
    {
        var owner=StudyProfile.Key; await gate.WaitAsync();
        try { StudyProfile.Require(owner); var all=await LoadAsync(owner); StudyProfile.Require(owner); return all.Where(q=>mode is null || q.Mode==mode).OrderByDescending(q=>q.UpdatedUtc).ToList(); }
        finally { gate.Release(); }
    }
    public async Task<SavedQuiz?> GetAsync(string id) => (await GetAllAsync()).FirstOrDefault(q=>q.Id==id);
    public async Task SaveAsync(SavedQuiz quiz)
    {
        var owner=StudyProfile.Key; await gate.WaitAsync();
        try { StudyProfile.Require(owner); var all=await LoadAsync(owner); StudyProfile.Require(owner); quiz.UpdatedUtc=DateTime.UtcNow; var index=all.FindIndex(q=>q.Id==quiz.Id); if(index<0)all.Add(quiz);else all[index]=quiz; await PersistAsync(owner,all); }
        finally { gate.Release(); }
    }
    public async Task DeleteAsync(string id)
    {
        var owner=StudyProfile.Key; await gate.WaitAsync();
        try { StudyProfile.Require(owner); var all=await LoadAsync(owner); StudyProfile.Require(owner); if(all.RemoveAll(q=>q.Id==id)>0)await PersistAsync(owner,all); StudyProgress.DeleteQuiz(owner,id); Preferences.Default.Remove($"snapblast_best_{owner}_{id}"); }
        finally { gate.Release(); }
    }
    private static async Task<List<SavedQuiz>> LoadAsync(string owner)
    {
        var path=StudyProfile.FileFor(owner,"saved_quizzes.json"); if(!File.Exists(path))return [];
        try { await using var stream=File.OpenRead(path); return await JsonSerializer.DeserializeAsync<List<SavedQuiz>>(stream,JsonOptions)??[]; }
        catch(JsonException ex){throw new InvalidOperationException("Saved quizzes could not be read. The original file was kept.",ex);}
    }
    private static async Task PersistAsync(string owner,List<SavedQuiz> all)
    {
        var path=StudyProfile.FileFor(owner,"saved_quizzes.json"); var temp=path+".tmp"; await File.WriteAllTextAsync(temp,JsonSerializer.Serialize(all,JsonOptions)); File.Move(temp,path,true);
    }
}
