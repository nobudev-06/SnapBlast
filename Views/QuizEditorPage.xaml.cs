using SnapBlast.ViewModels;

namespace SnapBlast.Views;

public partial class QuizEditorPage : ContentPage
{
    public QuizEditorPage(QuizEditorViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
