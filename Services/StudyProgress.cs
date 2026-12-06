using System.Text.Json;
using SnapBlast.Models;
namespace SnapBlast.Services;

public sealed record StudyAttempt(DateTime Utc, string QuizId, string QuizTitle, string Mode, string Question, string Answer, bool Correct, double Seconds, string Given);
public sealed record StudySession(DateTime Utc, string QuizId, string QuizTitle, string Mode, int Score, int Correct, int Wrong, double Seconds, int BestStreak, int Lines, string Reason);
public sealed class StudyProgressData
{
    public List<StudyAttempt> Attempts { get; set; } = [];
    public List<StudySession> Sessions { get; set; } = [];
}
public static class StudyProgress
{
    private static readonly object Gate = new();
    private static string PathName => StudyProfile.FileFor(StudyProfile.Key, "study_progress_v1.json");
    public static string? LastError { get; private set; }
    private static StudyProgressData Read(string path) => File.Exists(path) ? JsonSerializer.Deserialize<StudyProgressData>(File.ReadAllText(path)) ?? new() : new();
    private static StudyProgressData Read() => Read(PathName);
    public static StudyProgressData Snapshot() { lock(Gate) { try { LastError=null; return Read(); } catch(Exception ex) { LastError = ex.Message; return new(); } } }
    private static void Update(Action<StudyProgressData> change)
    {
        lock(Gate) { try { var path=PathName; var data = Read(path); change(data); var temp = path + ".tmp"; File.WriteAllText(temp, JsonSerializer.Serialize(data)); File.Move(temp, path, true); LastError = null; } catch(Exception ex) { LastError = ex.Message; System.Diagnostics.Debug.WriteLine(ex); } }
    }
    public static void Attempt(string id, string title, string mode, string q, string a, bool correct, double seconds = 0, string given = "") => Update(d => d.Attempts.Add(new(DateTime.UtcNow,id,title,mode,q,a,correct,Math.Max(0,seconds),given)));
    public static void Session(string id,string title,string mode,int score,int correct,int wrong,double seconds,int streak=0,int lines=0,string reason="Completed") => Update(d => d.Sessions.Add(new(DateTime.UtcNow,id,title,mode,score,correct,wrong,Math.Max(0,seconds),streak,lines,reason)));
    public static void DeleteQuiz(string owner,string id)
    {
        lock(Gate) { var path=StudyProfile.FileFor(owner,"study_progress_v1.json"); if(!File.Exists(path))return; var data=Read(path); data.Attempts.RemoveAll(a=>a.QuizId==id); data.Sessions.RemoveAll(s=>s.QuizId==id); var temp=path+".tmp"; File.WriteAllText(temp,JsonSerializer.Serialize(data)); File.Move(temp,path,true); }
    }
    public static bool IsSample(string id) => id is "sample-blockblast" or "sample-multiplechoice";
    public static List<SavedQuestion> Missed(string? id = null) => Snapshot().Attempts.Where(a => id is null || a.QuizId == id).GroupBy(a => (a.QuizId,a.Question,a.Answer)).Select(g => g.OrderByDescending(a=>a.Utc).First()).Where(a=>!a.Correct).Select(a=>new SavedQuestion { Question=a.Question,Answer=a.Answer }).DistinctBy(a=>(a.Question,a.Answer)).ToList();
}
