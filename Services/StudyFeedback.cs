namespace SnapBlast.Services;
public static class StudyFeedback
{
    public static bool Sound { get => Preferences.Default.Get("study_sound",true); set => Preferences.Default.Set("study_sound",value); }
    public static bool Haptics { get => Preferences.Default.Get("study_haptics",true); set => Preferences.Default.Set("study_haptics",value); }
    public static async void Play(string kind)
    {
        try { if(Haptics) HapticFeedback.Default.Perform(kind=="wrong" || kind=="over" ? HapticFeedbackType.LongPress : HapticFeedbackType.Click); } catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
#if ANDROID
        if (!Sound) return;
        try
        {
            var name = "study_" + kind + ".wav";
            var file = Path.Combine(FileSystem.CacheDirectory,name);
            if(!File.Exists(file)) { await using var src=await FileSystem.OpenAppPackageFileAsync(name); await using var dest=File.Create(file); await src.CopyToAsync(dest); }
            var player = Android.Media.MediaPlayer.Create(Android.App.Application.Context, Android.Net.Uri.FromFile(new Java.IO.File(file)));
            if(player is null) return;
            player.Completion += (_,_) => { player.Release(); player.Dispose(); };
            player.Start();
        } catch(Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
#endif
    }
}
