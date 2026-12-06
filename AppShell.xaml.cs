namespace SnapBlast;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Pushed pages (opened with a relative route, so Back returns to the game page).
        Routing.RegisterRoute("quizlibrary", typeof(Views.StudyLibraryPage));
        Routing.RegisterRoute("studyplay", typeof(Views.StudyPlayPage));
        Routing.RegisterRoute("quizeditor", typeof(Views.QuizEditorPage));
    }
}

