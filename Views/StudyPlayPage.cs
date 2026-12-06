using System.Diagnostics;
using System.Text;
using SnapBlast.Models;
using SnapBlast.Services;
namespace SnapBlast.Views;

public sealed class StudyPlayPage : ContentPage,IQueryAttributable
{
    private readonly LocalQuizStore store;
    private string mode="Flashcards",id="",title="";
    private bool practice,loaded, revealed,answered;
    private string profile=StudyProfile.Key;
    private int index,correct;
    private readonly Stopwatch session=new(), response=new();
    private readonly VerticalStackLayout root=StudyUi.Stack();
    private readonly List<(string Id,string Title,SavedQuestion Item)> items=[];
    private readonly List<(string Id,string Title,SavedQuestion Item)> missed=[];
    public StudyPlayPage(LocalQuizStore store){this.store=store;StudyUi.Page(this);Content=new ScrollView{Content=root};}
    public void ApplyQueryAttributes(IDictionary<string,object> q){mode=q.TryGetValue("mode",out var m)?m.ToString()??"Flashcards":"Flashcards";id=q.TryGetValue("id",out var i)?i.ToString()??"":"";practice=q.TryGetValue("practice",out var p)&&p.ToString()=="1";}
    protected override async void OnAppearing(){base.OnAppearing();if(profile!=StudyProfile.Key){root.Clear();root.Add(StudyUi.Text("Your profile changed. Return to home to start a new session."));return;}if(loaded)return;loaded=true;try{await Load();}catch(Exception ex){root.Add(StudyUi.Text(StudyErrors.Friendly(ex)));}}
    private async Task Load()
    {
        if(practice){var allowed=(await store.GetAllAsync()).Select(q=>q.Id).ToHashSet();var data=StudyProgress.Snapshot();foreach(var a in data.Attempts.Where(a=>(allowed.Contains(a.QuizId)||StudyProgress.IsSample(a.QuizId))&&(id.Length==0||a.QuizId==id)).GroupBy(a=>(a.QuizId,a.Question,a.Answer)).Select(g=>g.OrderByDescending(a=>a.Utc).First()).Where(a=>!a.Correct))items.Add((a.QuizId,a.QuizTitle,new SavedQuestion{Question=a.Question,Answer=a.Answer}));title="Practice mistakes";}
        else if(id.Length>0){var q=await store.GetAsync(id);if(q is not null){title=q.Title;items.AddRange(q.Items.Select(i=>(q.Id,q.Title,i)));}}
        if(items.Count==0){Setup();return;}Begin();
    }
    private void Header(string subtitle){root.Clear();root.Add(StudyUi.Button("Home",()=>Shell.Current.GoToAsync("//gamemode_selection")));root.Add(StudyUi.Text(mode,26,true));root.Add(StudyUi.Text(subtitle));}
    private void Setup(){Header(practice?"No outstanding mistakes to practice.":"Choose or create a quiz before starting.");root.Add(StudyUi.Button("Choose / create / generate quiz",()=>Shell.Current.GoToAsync($"quizlibrary?mode={mode}"),true));}
    private void Begin(){index=correct=0;missed.Clear();session.Restart();ShowQuestion();}
    private void ShowQuestion()
    {
        Header(title);revealed=answered=false;response.Restart();var item=items[index].Item;
        root.Add(StudyUi.Text($"Question {index+1} of {items.Count} • {correct} correct",16,true));root.Add(new ProgressBar{Progress=(double)index/items.Count,ProgressColor=StudyUi.C("#9576D0")});
        root.Add(StudyUi.Card(StudyUi.Text(item.Question,23,true)));
        if(mode=="Flashcards"){
            root.Add(StudyUi.Button("Reveal answer",()=>{if(revealed)return Task.CompletedTask;revealed=true;root.Add(StudyUi.Card(StudyUi.Text(item.Answer,21,true)));root.Add(StudyUi.Button("I remembered",()=>Rate(true,"Self-rated known"),true));root.Add(StudyUi.Button("Still learning",()=>Rate(false,"Self-rated missed")));return Task.CompletedTask;},true));
        }else{
            var answer=new Editor{Placeholder="Type your answer",AutoSize=EditorAutoSizeOption.TextChanges,MinimumHeightRequest=90};StudyUi.Input(answer);root.Add(StudyUi.Field(answer));
            root.Add(StudyUi.Button("Check answer",()=>{if(string.IsNullOrWhiteSpace(answer.Text))return DisplayAlertAsync("Answer required","Type an answer or choose reveal.","OK");return Rate(Normalize(answer.Text)==Normalize(item.Answer),answer.Text);},true));root.Add(StudyUi.Button("I don't know / reveal",()=>Rate(false,"Skipped")));
        }
    }
    private static string Normalize(string value)=>string.Join(" ",value.Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant().TrimEnd('.','!','?').Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
    private Task Rate(bool ok,string given)
    {
        StudyProfile.Require(profile);if(answered)return Task.CompletedTask;answered=true;response.Stop();var entry=items[index];if(ok)correct++;else missed.Add(entry);
        StudyProgress.Attempt(entry.Id,entry.Title,mode,entry.Item.Question,entry.Item.Answer,ok,response.Elapsed.TotalSeconds,given);StudyFeedback.Play(ok?"correct":"wrong");
        Header(title);root.Add(StudyUi.Card(StudyUi.Text(ok?"Correct!":"Review this answer",23,true),StudyUi.Text(entry.Item.Question,17),StudyUi.Text(entry.Item.Answer,20,true),StudyUi.Text(mode=="Identification"&&!ok?"Your answer: "+given+"\nExact normalized text comparison; equivalent wording can be marked wrong.":"")));
        root.Add(StudyUi.Button(index+1==items.Count?"See results":"Next question",()=>{index++;if(index==items.Count)Finish();else ShowQuestion();return Task.CompletedTask;},true));return Task.CompletedTask;
    }
    private void Finish()
    {
        session.Stop();StudyProgress.Session(id,title,mode,correct,correct,items.Count-correct,session.Elapsed.TotalSeconds,reason:practice?"Practice complete":"Completed");StudyFeedback.Play("over");
        Header("Session complete");root.Add(StudyUi.Card(StudyUi.Text($"{correct} / {items.Count}",30,true),StudyUi.Text($"Accuracy {100.0*correct/items.Count:F1}% • {session.Elapsed:mm\\:ss} elapsed")));
        if(missed.Count>0){root.Add(StudyUi.Text("Review mistakes",20,true));foreach(var m in missed)root.Add(StudyUi.Card(StudyUi.Text(m.Item.Question,16,true),StudyUi.Text(m.Item.Answer)));root.Add(StudyUi.Button("Practice these mistakes",()=>{var copy=missed.ToList();items.Clear();items.AddRange(copy);practice=true;Begin();return Task.CompletedTask;},true));}
        root.Add(StudyUi.Button("Play again",()=>{Begin();return Task.CompletedTask;}));root.Add(StudyUi.Button("Choose another quiz",()=>Shell.Current.GoToAsync($"quizlibrary?mode={mode}")));
    }
}
