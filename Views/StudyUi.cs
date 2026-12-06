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
        var b=new Button { Text=text,CornerRadius=14,MinimumHeightRequest=48,FontAttributes=FontAttributes.Bold,Padding=new Thickness(14,10) };
        var icon=IconFor(text); b.SetAppTheme(Microsoft.Maui.Controls.Button.ImageSourceProperty,ImageSource.FromFile($"mi_{icon}{(primary?"_white":"")}.png"),ImageSource.FromFile($"mi_{icon}_white.png"));
        b.SetAppThemeColor(VisualElement.BackgroundColorProperty,C(primary?"#7654B8":"#E9DFF7"),C(primary?"#7654B8":"#403353"));
        b.SetAppThemeColor(Microsoft.Maui.Controls.Button.TextColorProperty,primary?Colors.White:C("#35264C"),Colors.White);
        b.Clicked+=async (_,_)=> { if(!b.IsEnabled)return; b.IsEnabled=false; try { await action(); } catch(Exception ex) { await Shell.Current.DisplayAlertAsync("SnapBlast",Services.StudyErrors.Friendly(ex),"OK"); } finally { b.IsEnabled=true; } }; return b;
    }
    private static string IconFor(string text)
    {
        var t=text.ToLowerInvariant();
        if(t.Contains("back"))return "back";if(t=="home")return "home";if(t.Contains("remove")||t.Contains("delete"))return "delete";if(t.Contains("camera"))return "camera";if(t.Contains("import")||t.Contains("generate"))return "upload";if(t.Contains("create"))return "add";if(t.Contains("flashcard")||t.Contains("reveal"))return "cards";if(t.Contains("practice")||t.Contains("study")||t.Contains("play"))return "play";if(t.Contains("review")||t.Contains("mistake"))return "review";if(t.Contains("next")||t.Contains("results"))return "next";if(t.Contains("check")||t.Contains("remembered"))return "check";if(t.Contains("learning"))return "flag";if(t.Contains("manage"))return "settings";return "library";
    }
    public static View Heading(string text,string icon)
    {
        var row=new HorizontalStackLayout{Spacing=10};var image=new Image{WidthRequest=24,HeightRequest=24,VerticalOptions=LayoutOptions.Center};image.SetAppTheme(Image.SourceProperty,ImageSource.FromFile($"mi_{icon}.png"),ImageSource.FromFile($"mi_{icon}_white.png"));row.Add(image);var title=Text(text,18,true);title.VerticalOptions=LayoutOptions.Center;row.Add(title);return row;
    }
    public static View Metric(string label,string value)=>Card(Text(label,13,true),Text(value,28,true));
    public static Border Field(InputView input) { Input(input);input.BackgroundColor=Colors.Transparent;var b=new Border{Padding=new Thickness(12,4),StrokeShape=new RoundRectangle{CornerRadius=new CornerRadius(14)},StrokeThickness=1,Content=input};b.SetAppThemeColor(VisualElement.BackgroundColorProperty,C("#F5EFFB"),C("#403353"));b.SetAppTheme(Border.StrokeProperty,new SolidColorBrush(C("#D9CBEA")),new SolidColorBrush(C("#70618A")));return b; }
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
