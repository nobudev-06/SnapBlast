using Android.App;
using Android.Content;
using SnapBlast.Services;
using Android.Content.PM;
using Android.OS;

namespace SnapBlast
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    [IntentFilter(new[] { Android.Content.Intent.ActionSend }, Categories = new[] { Android.Content.Intent.CategoryDefault }, DataMimeTypes = new[] { "application/json", "text/json" })]
    [IntentFilter(new[] { Android.Content.Intent.ActionView }, Categories = new[] { Android.Content.Intent.CategoryDefault }, DataMimeTypes = new[] { "application/json", "text/json" }, DataScheme = "content")]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            ReceiveQuiz(Intent);
        }
        protected override void OnNewIntent(Android.Content.Intent? intent)
        {
            base.OnNewIntent(intent);
            ReceiveQuiz(intent);
        }
        private async void ReceiveQuiz(Android.Content.Intent? intent)
        {
            if(intent?.Action is not (Android.Content.Intent.ActionSend or Android.Content.Intent.ActionView))return;
            try
            {
#pragma warning disable CA1422, CS0618
                var uri=intent.Action==Android.Content.Intent.ActionSend ? intent.GetParcelableExtra(Android.Content.Intent.ExtraStream) as Android.Net.Uri : intent.Data;
#pragma warning restore CA1422, CS0618
                uri ??= intent.ClipData?.GetItemAt(0)?.Uri;
                if(uri is null || uri.Scheme!="content")throw new InvalidOperationException("No shared quiz file was found.");
                using var stream=ContentResolver?.OpenInputStream(uri)??throw new InvalidOperationException("Cannot read the shared quiz file.");
                var bytes=await QuizTransfer.ReadBytesAsync(stream);
                QuizTransfer.Parse(bytes); // Reject unrelated JSON before opening the library.
                QuizTransfer.SetPending(bytes);
                await Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    if(StudyProfile.IsActive && Microsoft.Maui.Controls.Shell.Current is { } shell)
                        await shell.GoToAsync("quizlibrary?mode=General");
                    // Otherwise sign in/continue offline first. Menu opens the pending import.
                });
            }
            catch(Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                await Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    if(Microsoft.Maui.Controls.Shell.Current is { } shell)
                        await shell.DisplayAlertAsync("Import quiz",StudyErrors.Friendly(ex),"OK");
                });
            }
        }
    }
}
