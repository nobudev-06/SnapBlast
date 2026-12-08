using System.Text.Json;
using SnapBlast.Models;
using SnapBlast.Services;
namespace SnapBlast.Views;

public sealed class StudyLibraryPage : ContentPage, IQueryAttributable
{
    private readonly LocalQuizStore store;
    private readonly QuizApiClient api;
    private string mode="General",screen="library",quizId="";
    private readonly VerticalStackLayout root=StudyUi.Stack();
    private VerticalStackLayout list=new(){Spacing=10};
    private SearchBar search=new(){Placeholder="Search titles, subjects, questions or answers"};
    private Picker subject=new(){Title="Subject folder"}, sort=new(){Title="Sort by"};
    private List<SavedQuiz> all=[];
    private bool busy;
    private readonly string profile=StudyProfile.Key;
    private Label status=StudyUi.Text("");
    private ActivityIndicator spinner=new(){Color=StudyUi.C("#9576D0"),HeightRequest=34,IsVisible=false};
    private readonly SemaphoreSlim buildGate = new(1,1);
    public StudyLibraryPage(LocalQuizStore store,QuizApiClient api)
    { this.store=store;this.api=api; StudyUi.Page(this);Content=new ScrollView{Content=root}; }
    public void ApplyQueryAttributes(IDictionary<string,object> q)
    { if(q.Count==0)return; mode=q.TryGetValue("mode",out var m)?m.ToString()??"General":"General"; screen=q.TryGetValue("screen",out var s)?s.ToString()??"library":"library";quizId=q.TryGetValue("id",out var i)?i.ToString()??"":""; }
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try { await Build(); if (screen == "library" && QuizTransfer.HasPending) await ImportPending(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); await DisplayAlertAsync("Library",StudyErrors.Friendly(ex),"OK"); }
    }
    private static bool Eligible(SavedQuiz q,string target)=>target switch {"BlockBlast"=>q.Items.Count>=2,"MultipleChoice"=>q.Mode==QuizMode.MultipleChoice && q.Items.Count>0 && q.ToMultipleChoiceQuestions().Count==q.Items.Count,_=>q.Items.Count>0};
    private async Task Build()
    {
        await buildGate.WaitAsync();
        try { await BuildCore(); } finally { buildGate.Release(); }
    }
    private async Task BuildCore()
    {
        StudyProfile.Require(profile);
        // The filter controls live inside a nested card. Never reparent them on Back.
        var previousSearch = search.Text;
        var previousSort = Math.Max(0, sort.SelectedIndex);
        var previousSubject = subject.SelectedItem as string;
        var previousStatus = status.Text;
        search.TextChanged -= SearchChanged; subject.SelectedIndexChanged -= FilterChanged; sort.SelectedIndexChanged -= FilterChanged;
        root.Clear();
        search = new SearchBar { Placeholder="Search titles, subjects, questions or answers", Text=previousSearch };
        subject = new Picker { Title="Subject folder" }; sort = new Picker { Title="Sort by" };
        list = new VerticalStackLayout { Spacing=10 };
        status = StudyUi.Text(previousStatus ?? "");
        spinner = new ActivityIndicator { Color=StudyUi.C("#9576D0"), HeightRequest=34, IsVisible=false }; root.Add(StudyUi.Button("Back",()=>Shell.Current.GoToAsync(".."))); root.Add(StudyUi.Text(screen=="progress"?"Study progress":screen=="review"?"Mistake review":mode=="General"?"Quiz library":$"{mode} • quizzes",26,true));
        if(screen=="progress" || screen=="review"){await Progress();return;}
        root.Add(StudyUi.Card(StudyUi.Text(api.IsOffline?"Offline library":"Account library",18,true),StudyUi.Text(api.IsOffline?"Stored only in the offline profile on this device. Older shared quizzes are kept here.":"Only this signed-in account’s quizzes are shown. Stored on this device.")));
        root.Add(StudyUi.Button("Create a quiz manually",CreateManual,true));
        if(!api.IsOffline){root.Add(StudyUi.Button("Generate from image or PDF",()=>Generate(false)));root.Add(StudyUi.Button("Generate from camera",()=>Generate(true)));}else root.Add(StudyUi.Text("Offline: AI generation is unavailable. Saved quizzes still work."));
        root.Add(StudyUi.Button("Import shared quiz file",Import));root.Add(spinner);root.Add(status);
        spinner.IsVisible=spinner.IsRunning=true;
        try { all=(await store.GetAllAsync()).Where(q=>Eligible(q,mode)).ToList(); } finally {spinner.IsVisible=spinner.IsRunning=false;}
        search.TextChanged-=SearchChanged;subject.SelectedIndexChanged-=FilterChanged;sort.SelectedIndexChanged-=FilterChanged;
        subject.ItemsSource=new[]{"All subjects"}.Concat(all.Select(q=>Folder(q)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x)).ToList();subject.SelectedIndex=previousSubject is null ? 0 : Math.Max(0,subject.Items.IndexOf(previousSubject));
        sort.ItemsSource=new[]{"Recently edited","Title A–Z","Most questions","Subject"};sort.SelectedIndex=Math.Min(previousSort,3);
        StudyUi.Picker(subject);StudyUi.Picker(sort);search.SetAppThemeColor(SearchBar.TextColorProperty,StudyUi.C("#30283E"),Colors.White);
        search.TextChanged+=SearchChanged;subject.SelectedIndexChanged+=FilterChanged;sort.SelectedIndexChanged+=FilterChanged;
        root.Add(StudyUi.Card(StudyUi.Text("Find a quiz",17,true),search,StudyUi.Text("Subject folder",13,true),subject,StudyUi.Text("Sort by",13,true),sort));root.Add(list);RenderList();
    }
    private static string Folder(SavedQuiz q)=>string.IsNullOrWhiteSpace(q.Subject)?"Unsorted":q.Subject;
    private void SearchChanged(object? s,TextChangedEventArgs e)=>RenderList();
    private void FilterChanged(object? s,EventArgs e)=>RenderList();
    private void RenderList()
    {
        list.Clear();var term=search.Text?.Trim()??"";
        IEnumerable<SavedQuiz> found=all.Where(q=>(subject.SelectedIndex<=0||Folder(q).Equals(subject.SelectedItem?.ToString(),StringComparison.OrdinalIgnoreCase)) && (q.Title.Contains(term,StringComparison.OrdinalIgnoreCase)||Folder(q).Contains(term,StringComparison.OrdinalIgnoreCase)||q.Items.Any(i=>i.Question.Contains(term,StringComparison.OrdinalIgnoreCase)||i.Answer.Contains(term,StringComparison.OrdinalIgnoreCase))));
        found=sort.SelectedIndex switch {1=>found.OrderBy(q=>q.Title,StringComparer.OrdinalIgnoreCase),2=>found.OrderByDescending(q=>q.Items.Count),3=>found.OrderBy(Folder).ThenBy(q=>q.Title),_=>found.OrderByDescending(q=>q.UpdatedUtc)};
        foreach(var group in found.GroupBy(Folder))
        {
            list.Add(StudyUi.Heading(group.Key,"folder"));
            foreach(var q in group)list.Add(StudyUi.Card(StudyUi.Text(q.Title,18,true),StudyUi.Text($"{q.Items.Count} questions  |  {(q.Mode==QuizMode.MultipleChoice?"Multiple choice":"General")}"),StudyUi.Button("Study",()=>Play(q),true),StudyUi.Button("Manage quiz",()=>Manage(q))));
        }
        if(list.Children.Count==0)list.Add(StudyUi.Text("No matching quizzes. Create or import one to get started."));
        if(mode=="MultipleChoice")list.Add(StudyUi.Text("Only quizzes with four valid options for every question appear here. Repair older quizzes in the general library."));
    }
    private async Task<QuizMode?> ChooseType()
    {
        if(mode=="MultipleChoice")return QuizMode.MultipleChoice;
        if(mode!="General")return QuizMode.BlockBlast;
        var choice=await DisplayActionSheetAsync("Quiz format","Cancel",null,"General (question + answer)","Multiple choice (4 choices)");
        return choice switch {"General (question + answer)"=>QuizMode.BlockBlast,"Multiple choice (4 choices)"=>QuizMode.MultipleChoice,_=>null};
    }
    private async Task CreateManual(){var t=await ChooseType();if(t is null)return;await Shell.Current.GoToAsync($"quizeditor?mode={t}&target={mode}");}
    private async Task Play(SavedQuiz q)
    {
        var target=mode;
        if(target=="General"){
            var options=new[]{"BlockBlast","Flashcards","Identification","MultipleChoice"}.Where(m=>Eligible(q,m)).ToArray();
            target=await DisplayActionSheetAsync("Choose a game","Cancel",null,options)??"Cancel";
        }
        if(!Eligible(q,target)||target=="Cancel")return;
        if(target=="BlockBlast"||target=="MultipleChoice"){store.PendingPlayId=q.Id;await Shell.Current.GoToAsync(target=="BlockBlast"?"//blockblast":"//multiplechoice");}
        else await Shell.Current.GoToAsync($"studyplay?mode={target}&id={Uri.EscapeDataString(q.Id)}");
    }
    private async Task Manage(SavedQuiz q)
    {
        var choice=await DisplayActionSheetAsync(q.Title,"Cancel","Delete","Edit","Move to subject folder","Export / share","Review mistakes","Practice mistakes");
        switch(choice){
            case "Edit": await Shell.Current.GoToAsync($"quizeditor?mode={q.Mode}&id={Uri.EscapeDataString(q.Id)}&target={mode}");break;
            case "Move to subject folder":var folder=await DisplayPromptAsync("Subject folder","Enter an existing or new subject name.",initialValue:Folder(q),maxLength:80);if(folder is not null){q.Subject=string.IsNullOrWhiteSpace(folder)?"Unsorted":folder.Trim();StudyProfile.Require(profile);await store.SaveAsync(q);await Build();}break;
            case "Export / share":await Export(q);break;
            case "Review mistakes":await Shell.Current.GoToAsync($"quizlibrary?screen=review&id={Uri.EscapeDataString(q.Id)}");break;
            case "Practice mistakes":await Shell.Current.GoToAsync($"studyplay?mode=Identification&practice=1&id={Uri.EscapeDataString(q.Id)}");break;
            case "Delete":if(await DisplayAlertAsync("Delete quiz?",q.Title+" and its mistake history, study sessions and high score will be removed from this profile.","Delete","Cancel")){StudyProfile.Require(profile);await store.DeleteAsync(q.Id);await Build();}break;
        }
    }
    private async Task Generate(bool camera)
    {
        if(busy)return;busy=true;root.IsEnabled=false;spinner.IsVisible=spinner.IsRunning=true;status.Text="Choose format and provider…";
        try{
            var type=await ChooseType();if(type is null){status.Text="";return;}
            var provider=await DisplayActionSheetAsync("AI provider","Cancel",null,AiProviderPreference.Choices.ToArray());if(provider is null||provider=="Cancel"){status.Text="";return;}AiProviderPreference.Current=provider;
            var file=camera?await StudyFilePicker.CaptureAsync():await StudyFilePicker.PickAsync();if(file is null){status.Text="";return;}
            status.Text=$"Generating with {provider}. Long documents may take several requests…";
            using var cts=new CancellationTokenSource(TimeSpan.FromMinutes(4));
            var data=type==QuizMode.MultipleChoice?await api.GenerateMultipleChoiceAsync(file,null,cts.Token,provider):await api.GenerateQuizAsync(file,null,cts.Token,provider);
            if(data is null||data.Blocks.Count==0)throw new InvalidOperationException("No questions were generated. Try a clearer document or another provider.");
            var q=new SavedQuiz{Mode=type.Value,Title=data.Title,Items=data.Blocks.Select(b=>new SavedQuestion{Question=b.Term,Answer=b.Definition,WrongAnswers=type==QuizMode.MultipleChoice?b.Distractors.ToList():[]}).ToList()};
            Validate(q);var folder=await DisplayPromptAsync("Subject folder","Name this subject (optional).",initialValue:"Unsorted",maxLength:80);q.Subject=string.IsNullOrWhiteSpace(folder)?"Unsorted":folder.Trim();StudyProfile.Require(profile);await store.SaveAsync(q);status.Text=$"Saved {q.Items.Count} questions. Review the generated answers before studying.";
            await Shell.Current.GoToAsync($"quizeditor?mode={q.Mode}&id={q.Id}&target={mode}");
        }catch(OperationCanceledException){status.Text="Generation cancelled or timed out. You can try again.";}catch(Exception ex){status.Text=StudyErrors.Friendly(ex);}finally{busy=false;root.IsEnabled=true;spinner.IsVisible=spinner.IsRunning=false;}
    }
    private static void Validate(SavedQuiz q) => QuizTransfer.Validate(q);
    private async Task Export(SavedQuiz q)
    {
        var name=await DisplayPromptAsync("Export quiz","Choose a file name (the quiz title will stay the same).",initialValue:q.Title,maxLength:100);
        if(name is null)return;
        var path=await QuizTransfer.ExportAsync(q,name);
        await Share.Default.RequestAsync(new ShareFileRequest{Title=q.Title,File=new ShareFile(path,"application/json")});
    }
    private async Task Import()
    {
        if(busy)return;
        busy=true;
        try
        {
            if(QuizTransfer.HasPending){await ImportPending();return;}
            var file=await FilePicker.Default.PickAsync(new PickOptions{PickerTitle="Choose a SnapBlast quiz file",FileTypes=QuizTransfer.FileTypes});
            if(file is null)return;
            await using var input=await file.OpenReadAsync();
            var q=QuizTransfer.Parse(await QuizTransfer.ReadBytesAsync(input));
            await ConfirmImport(q);
        }
        catch(OperationCanceledException) { }
        catch(Exception ex){status.Text=StudyErrors.Friendly(ex);System.Diagnostics.Debug.WriteLine(ex);}
        finally{busy=false;}
    }
    private async Task ImportPending()
    {
        var bytes=QuizTransfer.TakePending();
        if(bytes is null)return;
        try { await ConfirmImport(QuizTransfer.Parse(bytes)); }
        catch(Exception ex){status.Text=StudyErrors.Friendly(ex);System.Diagnostics.Debug.WriteLine(ex);}
    }
    private async Task ConfirmImport(SavedQuiz q)
    {
        if(!await DisplayAlertAsync("Import quiz?",$"{q.Title} • {q.Items.Count} questions. Save a new copy to the current profile?","Import","Cancel"))return;
        StudyProfile.Require(profile);
        q.Id=Guid.NewGuid().ToString("N");
        await store.SaveAsync(q);
        status.Text=Eligible(q,mode)?"Quiz imported as a new copy.":"Quiz imported. Open the General library to view it; this game requires a different quiz format.";
        await Build();
    }
    private async Task Progress()
    {
        var quizzes=(await store.GetAllAsync()).ToDictionary(q=>q.Id); var d=StudyProgress.Snapshot();
        bool Active(string id)=>quizzes.ContainsKey(id)||StudyProgress.IsSample(id);
        bool Selected(string id)=>quizId.Length==0||id==quizId;
        string FolderFor(string id)=>quizzes.TryGetValue(id,out var q)?Folder(q):"Sample quizzes";
        var a=d.Attempts.Where(x=>Active(x.QuizId)&&Selected(x.QuizId)).ToList();
        var sessions=d.Sessions.Where(x=>Selected(x.QuizId)&&(Active(x.QuizId)||x.QuizId=="" && x.Reason=="Practice complete")).ToList();
        var missed=a.GroupBy(x=>(x.QuizId,x.Question,x.Answer)).Select(g=>g.OrderByDescending(x=>x.Utc).First()).Where(x=>!x.Correct).ToList();
        if(StudyProgress.LastError is not null)root.Add(StudyUi.Text("Progress file could not be read. Your data has not been reset."));
        if(screen=="progress"){
            var days=a.Select(x=>x.Utc.ToLocalTime().Date).Distinct().ToHashSet();var streak=0;var cursor=DateTime.Today;if(!days.Contains(cursor))cursor=cursor.AddDays(-1);while(days.Contains(cursor)){streak++;cursor=cursor.AddDays(-1);}
            var groups=a.GroupBy(x=>(x.QuizId,x.Question,x.Answer)).ToList();var mastered=groups.Count(g=>g.Count()>=2&&g.OrderByDescending(x=>x.Utc).Take(2).All(x=>x.Correct));
            root.Add(StudyUi.Card(StudyUi.Text("Learning habits",20,true),StudyUi.Text($"Current study streak: {streak} days\nActive study days: {days.Count}\nConcepts with two consecutive correct attempts: {mastered}\nCorrect flashcard ratings are self-reported, not graded answers.")));
            root.Add(StudyUi.Text("Last 7 days",18,true));for(int i=6;i>=0;i--){var day=DateTime.Today.AddDays(-i);var attempts=a.Where(x=>x.Utc.ToLocalTime().Date==day).ToList();root.Add(StudyUi.Text($"{day:ddd, MMM d}: {attempts.Count} attempts • {attempts.Count(x=>x.Correct)} correct"));root.Add(new ProgressBar{Progress=attempts.Count==0?0:(double)attempts.Count(x=>x.Correct)/attempts.Count,ProgressColor=StudyUi.C("#9576D0")});}
            root.Add(StudyUi.Text("Most frequently missed concepts",18,true));foreach(var g in groups.Where(g=>g.Any(x=>!x.Correct)).OrderByDescending(g=>g.Count(x=>!x.Correct)).Take(10))root.Add(StudyUi.Card(StudyUi.Text(g.Key.Question,16,true),StudyUi.Text($"{g.Count(x=>!x.Correct)} missed / {g.Count()} attempts • {100.0*g.Count(x=>x.Correct)/g.Count():F0}% correct"),StudyUi.Text(g.Key.Answer)));

            var accuracy=a.Count==0?"—":$"{100.0*a.Count(x=>x.Correct)/a.Count:F1}%";
            root.Add(StudyUi.Heading("Overview","analytics"));
            var metrics=new (string Label,string Value)[]{("Attempts",a.Count.ToString()),("Accuracy",accuracy),("Correct",a.Count(x=>x.Correct).ToString()),("Incorrect",a.Count(x=>!x.Correct).ToString()),("Completed sessions",sessions.Count.ToString()),("Session time",TimeSpan.FromSeconds(sessions.Sum(s=>s.Seconds)).ToString(@"hh\:mm\:ss")),("Distinct concepts",a.Select(x=>(x.QuizId,x.Question,x.Answer)).Distinct().Count().ToString()),("Outstanding mistakes",missed.Count.ToString())};
            for(var i=0;i<metrics.Length;i+=2){var grid=new Grid{ColumnDefinitions={new ColumnDefinition{Width=GridLength.Star},new ColumnDefinition{Width=GridLength.Star}},ColumnSpacing=10};grid.Add(StudyUi.Metric(metrics[i].Label,metrics[i].Value),0,0);if(i+1<metrics.Length)grid.Add(StudyUi.Metric(metrics[i+1].Label,metrics[i+1].Value),1,0);root.Add(grid);}
            root.Add(StudyUi.Heading("Performance by game mode","blocks"));
            foreach(var g in a.GroupBy(x=>x.Mode))root.Add(StudyUi.Card(StudyUi.Text(g.Key,18,true),StudyUi.Text($"{g.Count()} attempts • {100.0*g.Count(x=>x.Correct)/g.Count():F1}% correct")));
            root.Add(StudyUi.Heading("Performance by subject","folder"));
            foreach(var g in a.GroupBy(x=>FolderFor(x.QuizId)))root.Add(StudyUi.Card(StudyUi.Text(g.Key,18,true),StudyUi.Text($"{g.Count()} attempts • {100.0*g.Count(x=>x.Correct)/g.Count():F1}% correct")));
            root.Add(StudyUi.Heading("Performance by quiz","library"));
            foreach(var g in a.GroupBy(x=>x.QuizTitle))root.Add(StudyUi.Card(StudyUi.Text(g.Key,18,true),StudyUi.Text($"{g.Count()} attempts • {100.0*g.Count(x=>x.Correct)/g.Count():F1}% correct")));
            foreach(var g in a.GroupBy(x=>x.Utc.ToLocalTime().Date).OrderByDescending(g=>g.Key).Take(14))root.Add(StudyUi.Text($"{g.Key:MMM d}: {g.Count()} attempts, {g.Count(x=>x.Correct)} correct"));
            var blast=sessions.Where(x=>x.Mode=="BlockBlast").ToList();if(blast.Count>0)root.Add(StudyUi.Card(StudyUi.Text("Block Blast records",18,true),StudyUi.Text($"Best score: {blast.Max(x=>x.Score)}\nBest streak: {blast.Max(x=>x.BestStreak)}\nLines cleared: {blast.Sum(x=>x.Lines)}")));
            var timed=a.Where(x=>x.Seconds>0).ToList();if(timed.Count>0)root.Add(StudyUi.Text($"Average measured response: {timed.Average(x=>x.Seconds):F1} seconds"));
            root.Add(StudyUi.Text("Recent completed sessions",18,true));foreach(var s in sessions.OrderByDescending(x=>x.Utc).Take(20))root.Add(StudyUi.Text($"{s.Utc.ToLocalTime():MMM d} • {s.QuizTitle} • {s.Mode} • {s.Score} points • {s.Reason}"));
        }
        root.Add(StudyUi.Heading("Mistakes to practice", "review"));
        root.Add(StudyUi.Metric("Outstanding questions",missed.Count.ToString()));
        if(missed.Count==0)root.Add(StudyUi.Text("No outstanding mistakes in active quizzes."));
        else {
            root.Add(StudyUi.Button("Practice all mistakes",()=>Shell.Current.GoToAsync($"studyplay?mode=Identification&practice=1&id={Uri.EscapeDataString(quizId)}"),true));
            root.Add(StudyUi.Button("Practice with flashcards",()=>Shell.Current.GoToAsync($"studyplay?mode=Flashcards&practice=1&id={Uri.EscapeDataString(quizId)}")));
            foreach(var folder in missed.GroupBy(x=>FolderFor(x.QuizId)).OrderBy(g=>g.Key)) {
                root.Add(StudyUi.Heading(folder.Key,"folder"));
                foreach(var group in folder.GroupBy(x=>x.QuizId)) {
                    var id=group.Key; var name=quizzes.TryGetValue(id,out var q)?q.Title:group.First().QuizTitle;
                    var card=new List<View>{StudyUi.Heading(name,"library"),StudyUi.Text($"{group.Count()} outstanding questions",13,true),StudyUi.Button("Practice this quiz",()=>Shell.Current.GoToAsync($"studyplay?mode=Identification&practice=1&id={Uri.EscapeDataString(id)}"),true),StudyUi.Button("Review flashcards",()=>Shell.Current.GoToAsync($"studyplay?mode=Flashcards&practice=1&id={Uri.EscapeDataString(id)}"))};
                    foreach(var x in group)card.Add(StudyUi.Card(StudyUi.Text(x.Question,16,true),StudyUi.Text("Correct answer",12,true),StudyUi.Text(x.Answer),StudyUi.Text($"Last missed in {x.Mode} | {x.Utc.ToLocalTime():MMM d}",12)));
                    root.Add(StudyUi.Card(card.ToArray()));
                }
            }
        }
        if(screen=="review") {
            root.Add(StudyUi.Heading("Recent mistake history","history"));
            foreach(var folder in a.Where(x=>!x.Correct).OrderByDescending(x=>x.Utc).Take(50).GroupBy(x=>FolderFor(x.QuizId))) {
                root.Add(StudyUi.Heading(folder.Key,"folder"));
                foreach(var g in folder.GroupBy(x=>x.QuizTitle)) {root.Add(StudyUi.Text(g.Key,16,true));foreach(var x in g)root.Add(StudyUi.Card(StudyUi.Text(x.Question,16,true),StudyUi.Text("Correct answer",12,true),StudyUi.Text(x.Answer),StudyUi.Text("Your response",12,true),StudyUi.Text(x.Given),StudyUi.Text($"{x.Mode} | {x.Utc.ToLocalTime():MMM d}",12)));}
            }
            var orphan=d.Attempts.Where(x=>!Active(x.QuizId)&&Selected(x.QuizId)&&!x.Correct).GroupBy(x=>x.QuizId).ToList();
            if(orphan.Count>0){root.Add(StudyUi.Heading("Deleted / unavailable quiz history","delete"));root.Add(StudyUi.Text("Legacy records are separate and cannot be practiced. Remove them to clear this history."));foreach(var g in orphan){var id=g.Key;root.Add(StudyUi.Card(StudyUi.Text(g.First().QuizTitle,17,true),StudyUi.Text($"{g.Count()} previous mistakes"),StudyUi.Button("Remove history",async()=>{if(await DisplayAlertAsync("Remove history?","This permanently clears the attempts and sessions for this unavailable quiz.","Remove","Cancel")){StudyProfile.Require(profile);StudyProgress.DeleteQuiz(profile,id);await Build();}})));}}
        }
    }
}
