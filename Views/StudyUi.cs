using Microsoft.Maui.Controls.Shapes;
namespace SnapBlast.Views;
internal static class StudyUi
{
    public static Color C(string hex) => Color.FromArgb(hex);
    public static void Page(ContentPage p) => p.SetAppThemeColor(VisualElement.BackgroundColorProperty,C("#F7F3FB"),C("#171421"));
    public static Label Text(string text, int size=14, bool bold=false)
    {
        var l=new Label { Text=text,FontSize=size,FontAttributes=bold?FontAttributes.Bold:FontAttributes.None,LineBreakMode=LineBreakMode.WordWrap };
        l.SetAppThemeColor(Label.TextColorProperty,C("#30283E"),C("#F3ECFF")); return l;
    }
    public static Button Button(string text, Func<Task> action, bool primary=false)
    {
        var b=new Button { Text=text,CornerRadius=14,MinimumHeightRequest=45,FontAttributes=FontAttributes.Bold };
        b.SetAppThemeColor(VisualElement.BackgroundColorProperty,C(primary?"#7654B8":"#E9DFF7"),C(primary?"#7654B8":"#403353"));
        b.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty,primary?Colors.White:C("#35264C"),Colors.White);
        b.Clicked+=async (_,_)=> { if(!b.IsEnabled)return; b.IsEnabled=false; try { await action(); } catch(Exception ex) { await Shell.Current.DisplayAlertAsync("SnapBlast",Services.StudyErrors.Friendly(ex),"OK"); } finally { b.IsEnabled=true; } }; return b;
    }
    public static Border Card(params View[] views)
    {
        var stack=new VerticalStackLayout { Spacing=10 }; foreach(var v in views) stack.Add(v);
        var b=new Border { Padding=16,StrokeShape=new RoundRectangle{CornerRadius=new CornerRadius(16)},Content=stack,StrokeThickness=0 };
        b.SetAppThemeColor(VisualElement.BackgroundColorProperty,Colors.White,C("#282234")); return b;
    }
    public static VerticalStackLayout Stack() => new(){Padding=18,Spacing=12};
    public static void Input(InputView v) { v.SetAppThemeColor(InputView.TextColorProperty,C("#30283E"),C("#F3ECFF")); v.SetAppThemeColor(VisualElement.BackgroundColorProperty,C("#F5EFFB"),C("#403353")); }
    public static void Picker(Picker p) { p.SetAppThemeColor(Microsoft.Maui.Controls.Picker.TextColorProperty,C("#30283E"),C("#F3ECFF")); p.SetAppThemeColor(VisualElement.BackgroundColorProperty,C("#F5EFFB"),C("#403353")); }
}
