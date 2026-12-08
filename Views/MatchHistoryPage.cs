using Microsoft.Maui.Controls;
namespace SnapBlast.Views;

public sealed class MatchHistoryPage : ContentPage
{
    public MatchHistoryPage(IReadOnlyList<(string Question, string Answer, string Given, bool Correct, int Wave)> attempts)
    {
        StudyUi.Page(this);
        var header = StudyUi.Stack();
        header.Add(StudyUi.Button("Back to game", async () => { await Navigation.PopModalAsync(); }));
        header.Add(StudyUi.Text("Match history", 26, true));
        header.Add(StudyUi.Text($"This game • {attempts.Count(x => x.Correct)} correct • {attempts.Count(x => !x.Correct)} wrong"));
        var filter = new Picker { ItemsSource = new[] { "All matches", "Correct only", "Mistakes only" }, SelectedIndex = 0 };
        StudyUi.Picker(filter); header.Add(filter);
        var list = new CollectionView { SelectionMode = SelectionMode.None, ItemTemplate = new DataTemplate(() =>
        {
            var result = StudyUi.Text("", 16, true); result.SetBinding(Label.TextProperty, "Result");
            var question = StudyUi.Text("", 16, true); question.SetBinding(Label.TextProperty, "Question");
            var answer = StudyUi.Text(""); answer.SetBinding(Label.TextProperty, "Answer");
            var given = StudyUi.Text(""); given.SetBinding(Label.TextProperty, "Given");
            given.SetBinding(IsVisibleProperty, "Wrong");
            return StudyUi.Card(result, question, answer, given);
        })};
        list.EmptyView = StudyUi.Text("No matches to display yet.");
        void Refresh() => list.ItemsSource = attempts.Reverse().Where(a => filter.SelectedIndex switch { 1 => a.Correct, 2 => !a.Correct, _ => true })
            .Select(a => new HistoryRow($"{(a.Correct ? "Correct" : "Wrong")} • Wave {a.Wave}", a.Question, "Correct answer: " + a.Answer, "Your answer: " + a.Given, !a.Correct)).ToList();
        filter.SelectedIndexChanged += (_, _) => Refresh(); Refresh();
        var grid = new Grid { Padding = new Thickness(12), RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Star } }, RowSpacing = 8 };
        grid.Add(header, 0, 0); grid.Add(list, 0, 1); Content = grid;
    }
    public sealed record HistoryRow(string Result, string Question, string Answer, string Given, bool Wrong);
}
