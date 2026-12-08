using System.Text.Json;
using SnapBlast.Models;
namespace SnapBlast.Services;

public static class QuizTransfer
{
    private const int MaxBytes = 10 * 1024 * 1024;
    private static byte[]? pending;
    public static bool HasPending => Volatile.Read(ref pending) is not null;
    public static void SetPending(byte[] bytes) => Interlocked.Exchange(ref pending, bytes);
    public static byte[]? TakePending() => Interlocked.Exchange(ref pending, null);
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    // Android document providers sometimes label JSON as plain text or binary.
    public static FilePickerFileType FileTypes { get; } = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        { DevicePlatform.Android, new[] { "*/*" } },
        { DevicePlatform.iOS, new[] { "public.data", "public.json" } },
        { DevicePlatform.MacCatalyst, new[] { "public.data", "public.json" } },
        { DevicePlatform.WinUI, new[] { ".json", ".snapblast", ".txt" } }
    });
    public static async Task<byte[]> ReadBytesAsync(Stream input)
    {
        using var buffer = new MemoryStream(); var chunk = new byte[8192]; int n;
        while ((n = await input.ReadAsync(chunk.AsMemory())) > 0)
        {
            if (buffer.Length + n > MaxBytes) throw new InvalidOperationException("Quiz file is larger than 10 MB.");
            await buffer.WriteAsync(chunk.AsMemory(0,n));
        }
        return buffer.ToArray();
    }
    private static bool Get(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
            foreach (var property in element.EnumerateObject())
                if (property.Name.Equals(name,StringComparison.OrdinalIgnoreCase)) { value=property.Value;return true; }
        value=default;return false;
    }
    private static string Text(JsonElement e,string name) => Get(e,name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
    public static SavedQuiz Parse(byte[] bytes)
    {
        if(bytes.Length==0 || bytes.Length>MaxBytes)throw new InvalidOperationException("Invalid quiz file size.");
        try
        {
            ReadOnlyMemory<byte> data=bytes;
            if(bytes.Length>=3&&bytes[0]==0xef&&bytes[1]==0xbb&&bytes[2]==0xbf)data=data[3..];
            using var doc=JsonDocument.Parse(data);
            var root=doc.RootElement;
            if(Get(root,"quiz",out var nested))root=nested;
            SavedQuiz q;
            if(Get(root,"items",out _))
                q=root.Deserialize<SavedQuiz>(Options)??throw new InvalidOperationException("Empty quiz file.");
            else if(Get(root,"blocks",out var blocks)&&blocks.ValueKind==JsonValueKind.Array)
            {
                q=new SavedQuiz { Title=Text(root,"title"), Subject=Text(root,"subject") };
                foreach(var b in blocks.EnumerateArray())
                {
                    var item=new SavedQuestion{Question=Text(b,"term"),Answer=Text(b,"definition")};
                    if(Get(b,"distractors",out var wrong)&&wrong.ValueKind==JsonValueKind.Array)
                        item.WrongAnswers=wrong.EnumerateArray().Select(x=>x.ValueKind==JsonValueKind.String?x.GetString()??"":"").ToList();
                    q.Items.Add(item);
                }
                q.Mode=q.Items.Any(i=>i.WrongAnswers.Count>0)?QuizMode.MultipleChoice:QuizMode.BlockBlast;
            }
            else throw new InvalidOperationException("This is not a supported SnapBlast quiz. Choose a JSON export, not an image or PDF.");
            Validate(q);return q;
        }
        catch(JsonException ex){throw new InvalidOperationException("Invalid SnapBlast JSON file. Ask the sender to export the quiz again.",ex);}
    }
    public static void Validate(SavedQuiz q)
    {
        if(string.IsNullOrWhiteSpace(q.Title)||!Enum.IsDefined(q.Mode)||q.Items is null||q.Items.Count==0||q.Items.Count>10000||q.Items.Any(i=>i is null||string.IsNullOrWhiteSpace(i.Question)||string.IsNullOrWhiteSpace(i.Answer)||i.WrongAnswers is null))throw new InvalidOperationException("The quiz file contains incomplete or unsupported questions.");
        q.Title=q.Title.Trim();q.Subject=string.IsNullOrWhiteSpace(q.Subject)?"Unsorted":q.Subject.Trim();
        foreach(var i in q.Items)
        {
            i.Question=i.Question.Trim();i.Answer=i.Answer.Trim();
            i.WrongAnswers=i.WrongAnswers.Select(x=>x?.Trim()??"").ToList();
            if(q.Mode==QuizMode.MultipleChoice&&(i.WrongAnswers.Count!=3||i.WrongAnswers.Any(x=>x.Length==0||x.Equals(i.Answer,StringComparison.OrdinalIgnoreCase))||i.WrongAnswers.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=3))
                throw new InvalidOperationException("Every multiple choice question needs exactly three different wrong answers.");
        }
    }
    public static async Task<string> ExportAsync(SavedQuiz q,string requestedName)
    {
        Validate(q);
        var name=requestedName.Trim();
        if(name.EndsWith(".json",StringComparison.OrdinalIgnoreCase))name=name[..^5];
        var invalid=Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToHashSet();
        name=new string(name.Select(c=>invalid.Contains(c)||char.IsControl(c)?'_':c).ToArray()).Trim(' ','.');
        if(name.Length>100)name=name[..100].Trim(' ','.');
        if(string.IsNullOrWhiteSpace(name))name="SnapBlast quiz";
        // Separate directories keep identical custom file names from overwriting previous shares.
        var folder=Path.Combine(FileSystem.CacheDirectory,"sharing-root",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        var path=Path.Combine(folder,name+".json");
        // Export only the quiz, never account data, study progress, or credentials.
        var payload=new {q.Title,q.Subject,Mode=q.Mode.ToString(),q.Items};
        var bytes=JsonSerializer.SerializeToUtf8Bytes(payload,Options);
        if(bytes.Length>MaxBytes)throw new InvalidOperationException("Quiz exceeds the 10 MB import limit.");
        await File.WriteAllBytesAsync(path,bytes);return path;
    }
}
