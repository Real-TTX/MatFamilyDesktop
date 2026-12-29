using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using MatFamilyDesktop.Controls;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Pages;

/// <summary>The start: what is today, what comes, what is to do, what there is to eat and what is new on the board.</summary>
internal sealed class TodayPage : Page
{
    private Home? _home;

    public TodayPage(MainWindow window) : base(window, Words.LongDay(Words.Today))
    {
        if (!Circle.CanEdit) return;
        Frame.AddHeaderButton(Ui.Button("message", T("Neuer Beitrag", "New post"), () => Window.Open(Place.Board, () => new PostPage(Window))));
        Frame.AddHeaderButton(Ui.Button("plus", T("Neuer Termin", "New event"), New, isPrimary: true));
    }

    public override void New()
    {
        if (Circle.CanEdit) Window.Open(Place.Calendar, () => new EventPage(Window, Words.Today));
    }

    public override Task LoadAsync() => ShowAsync(Family.Home(), Show);

    private void Show(Home home)
    {
        _home = home;
        Frame.Title = Words.LongDay(home.Today);
        var circle = Circle;
        var left = new StackPanel { Spacing = 16 };
        left.Children.Add(Rows.Card("calendar", T("Heute", "Today"),
            home.Now.Count == 0 ? [Rows.Nothing(T("Heute steht nichts an.", "Nothing planned for today."))] : home.Now.Select(item => Rows.Event(item, home.Today, circle, Open)), All(Place.Calendar)));
        if (home.Soon.Count > 0) left.Children.Add(Rows.Card("clock", T("Demnächst", "Coming up"), home.Soon.Select(item => Rows.Event(item, home.Today, circle, Open, showsDay: true))));

        var right = new StackPanel { Spacing = 16 };
        if (home.Tasks.Count > 0)
            right.Children.Add(Rows.Card("list-checks", T("Aufgaben", "Tasks"), home.Tasks.Select(item => Rows.Item(item, circle, circle.CanEdit ? done => Check(item, done) : null, circle.CanEdit ? () => Window.Open(Place.Lists, () => new ItemPage(Window, item, () => Window.Go(Place.Today))) : null))));
        right.Children.Add(Rows.Card("utensils", T("Essen heute", "Food today"),
            home.Meals.Count == 0 ? [Rows.Nothing(T("Noch nichts geplant.", "Nothing planned yet."))] : home.Meals.Select(MealLine), All(Place.Meals)));
        if (home.Lists.Count > 0) right.Children.Add(Rows.Card("cart", T("Listen", "Lists"), home.Lists.Select(ListLine), All(Place.Lists)));
        if (home.Posts.Count > 0) right.Children.Add(Rows.Card("message", T("Pinnwand", "Board"), home.Posts.Select(PostLine), All(Place.Board)));
        Frame.Body = new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = new SideBySide(left, right, 700) { Margin = new Thickness(0, 0, 16, 8) } };
    }

    private Button All(Place place) => Ui.Link(T("Alles", "All"), () => Window.Go(place));

    private void Open(Occurrence item) => Window.Open(Place.Calendar, () => new EventPage(Window, item, () => Window.Go(Place.Today)));

    private void Check(ListItem item, bool done) => Run(async () =>
    {
        await Family.CheckAsync(item.Id, done, Left);
        await LoadAsync();
    });

    private Control MealLine(Meal meal)
    {
        var kind = Ui.Text(Words.Of(meal.Kind), "MatText.Muted", wraps: false);
        var title = Ui.Text(meal.Title, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("120,*"), Children = { kind, title.Cell(0, 1) } };
        return Rows.Press(row, $"{Words.Of(meal.Kind)}: {meal.Title}", meal.RecipeId is { } recipe ? () => Window.Open(Place.Recipes, () => new RecipePage(Window, recipe, () => Window.Go(Place.Today))) : null);
    }

    private Control ListLine(FamilyList list)
    {
        var count = new Border { Child = new TextBlock { Text = list.Open.ToString(Culture) }, IsVisible = list.Open > 0, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }.Themed("MatBadge.Soft");
        var icon = new MatIcon { Icon = Words.IconOf(list.Kind), Size = 18, Foreground = Ui.Colour(list.Color), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var name = Ui.Text(list.Name, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        (name.Margin, name.VerticalAlignment) = (new Thickness(12, 0), Avalonia.Layout.VerticalAlignment.Center);
        return Rows.Press(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { icon, name.Cell(0, 1), count.Cell(0, 2) } }, F("{0}: {1} offen", "{0}: {1} open", list.Name, list.Open), () =>
        {
            Window.Memory.List = list.Id;
            Window.Go(Place.Lists);
        });
    }

    private Control PostLine(Post post)
    {
        var words = post.Text.Length > 0 ? post.Text.ReplaceLineEndings(" ") : F("Fotos: {0}", "Photos: {0}", post.Photos.Count);
        var text = Ui.Text(words, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        var column = new StackPanel { Margin = new Thickness(12, 0), Spacing = 1, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Children = { text, Ui.Text($"{post.AuthorName} · {Words.When(post.Created)}", "MatText.Muted", wraps: false) } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { People.Round(Circle.Find(post.Author)?.Initials ?? post.AuthorName[..Math.Min(1, post.AuthorName.Length)], post.AuthorColor), column.Cell(0, 1) } };
        if (post.Photos.Count > 0) row.Children.Add(new PhotoView(Family, post.Photos[0].Id, 96, F("Foto von {0}", "Photo of {0}", post.AuthorName)) { Width = 44, Height = 44 }.Cell(0, 2));
        return Rows.Press(row, $"{post.AuthorName}: {words}", () => Window.Go(Place.Board));
    }
}
