using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatFamilyDesktop.Controls;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Pages;

/// <summary>What there is to eat this week, and its ingredients for the shopping list.</summary>
internal sealed class MealsPage : Page
{
    private readonly ScrollViewer _week = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    public MealsPage(MainWindow window) : base(window, "")
    {
        Frame.SetToolbar(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children =
            {
                Ui.Icon("chevron-left", T("Vorherige Woche", "Previous week"), () => Turn(First.AddDays(-7))), Ui.Button("calendar-today", T("Diese Woche", "This week"), () => Turn(Words.Today)),
                Ui.Icon("chevron-right", T("Nächste Woche", "Next week"), () => Turn(First.AddDays(7)))
            }
        });
        if (Circle.CanEdit)
        {
            Frame.AddHeaderButton(Ui.Button("cart", T("Woche einkaufen", "Shop for the week"), () => _ = ShopAsync()));
            Frame.AddHeaderButton(Ui.Button("plus", T("Essen planen", "Plan a meal"), New, isPrimary: true));
        }
        Frame.Body = _week;
        Head();
    }

    private DateOnly First => Words.WeekStart(Window.Memory.MealsDay);
    private DateOnly Last => First.AddDays(6);

    public override void New()
    {
        if (Circle.CanEdit) Plan(Words.Today >= First && Words.Today <= Last ? Words.Today : First);
    }

    private void Head() => Frame.Title = $"{Words.Brief(First)} – {Words.Brief(Last)}";
    private void Plan(DateOnly day) => Window.Open(Place.Meals, () => new MealPage(Window, null, day, null, () => Window.Go(Place.Meals)));

    public override Task LoadAsync()
    {
        var first = First;
        return ShowAsync(Family.Meals(first, Last), meals => { if (First == first) Show(meals); });
    }

    private void Turn(DateOnly day)
    {
        Window.Memory.MealsDay = day;
        Head();
        _week.Content = null;
        _ = LoadAsync();
    }

    private void Show(List<Meal> meals)
    {
        var days = new CardGrid(116, 10, most: 7, allowed: [7, 4, 2]) { Margin = new Thickness(0, 0, 14, 8) };
        for (var at = 0; at < 7; at++)
        {
            var day = First.AddDays(at);
            var isToday = day == Words.Today;
            var name = Ui.Text(Culture.DateTimeFormat.GetDayName(day.DayOfWeek), wraps: false).Use(TextBlock.ForegroundProperty, isToday ? "Mat.AccentText" : "Mat.Text");
            name.FontWeight = FontWeight.SemiBold;
            var column = new StackPanel { Spacing = 6, Children = { new StackPanel { Margin = new Thickness(2, 0, 0, 4), Children = { name, Ui.Text(Words.Brief(day), "MatText.Muted", wraps: false) } } } };
            foreach (var meal in meals.Where(meal => meal.Date == day).OrderBy(meal => meal.Kind)) column.Children.Add(Card(meal));
            if (Circle.CanEdit)
            {
                var add = Ui.Icon("plus", F("Essen planen: {0}", "Plan a meal: {0}", Words.LongDay(day)), () => Plan(day));
                add.HorizontalAlignment = HorizontalAlignment.Left;
                column.Children.Add(add);
            }
            else if (meals.All(meal => meal.Date != day)) column.Children.Add(Ui.Text("–", "MatText.Muted"));
            var card = new Border { MinHeight = 190, Padding = new Thickness(10), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = column }
                .Use(Border.BackgroundProperty, isToday ? "Mat.AccentSoft" : "Mat.Surface").Use(Border.BorderBrushProperty, isToday ? "Mat.Accent" : "Mat.Border");
            days.Children.Add(card);
        }
        _week.Content = days;
    }

    private Control Card(Meal meal)
    {
        var kind = Ui.Text(Words.Of(meal.Kind), "MatText.Faint", wraps: false);
        var title = Ui.Text(meal.Title).Use(TextBlock.ForegroundProperty, "Mat.Text");
        title.FontWeight = FontWeight.Medium;
        var text = new StackPanel { Spacing = 1, Children = { kind, title } };
        if (meal.RecipeId is not null && meal.Text.Length > 0) text.Children.Add(Ui.Text(meal.Text, "MatText.Muted"));
        var button = new Button { Content = text, Padding = new Thickness(9, 7), MinHeight = 0, FontWeight = FontWeight.Normal, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch }.Named($"{Words.Of(meal.Kind)}: {meal.Title}");
        button.Click += (_, _) =>
        {
            if (Circle.CanEdit) Window.Open(Place.Meals, () => new MealPage(Window, meal, meal.Date, null, () => Window.Go(Place.Meals)));
            else if (meal.RecipeId is { } recipe) Window.Open(Place.Meals, () => new RecipePage(Window, recipe, () => Window.Go(Place.Meals)));
        };
        return button;
    }

    /// <summary>What is past needs nothing any more.</summary>
    private Task ShopAsync() => TryAsync(async () =>
    {
        var from = First < Words.Today && Last >= Words.Today ? Words.Today : First;
        var lines = await Family.AskAsync(Family.Needs(from, Last), Left);
        if (lines.Count == 0) Frame.Message.Show(T("Zu den Essen dieser Woche gibt es keine Rezepte mit Zutaten.", "The meals of this week have no recipe with ingredients."));
        else Window.Open(Place.Meals, () => new ShopPage(Window, lines, () => Window.Go(Place.Meals)));
    });
}

/// <summary>A meal of the plan: a recipe, or only a few words.</summary>
internal sealed class MealPage : Page
{
    private readonly Meal? _meal;
    private readonly DateOnly _day;
    private readonly long? _recipe;
    private readonly Action _back;
    private bool _isShown;

    public MealPage(MainWindow window, Meal? meal, DateOnly day, long? recipe, Action back) : base(window, meal is null ? T("Essen planen", "Plan a meal") : T("Essen bearbeiten", "Edit meal")) =>
        (_meal, _day, _recipe, _back) = (meal, day, meal?.RecipeId ?? recipe, back);

    public override async Task LoadAsync()
    {
        if (_isShown) return;
        List<Recipe>? recipes = null;
        await TryAsync(async () => recipes = await Family.AskAsync(Family.Recipes(), Left), isAsking: true);
        if (Left.IsCancellationRequested) return;
        _isShown = true;
        Edit(recipes ?? Family.Kept(Family.Recipes()) ?? []);
    }

    private void Edit(List<Recipe> recipes)
    {
        var recipe = new Choice<long?>(T("Rezept", "Recipe"), recipes.OrderBy(one => one.Name, StringComparer.Create(Culture, true)).Select(one => ((long?)one.Id, one.Name)).Prepend((null, T("Kein Rezept", "No recipe"))), _recipe);
        var text = new TextBox { Text = _meal?.Text ?? "", MaxLength = 200 };
        var day = new MatDateField(T("Tag", "Day"));
        day.Show(_day);
        var kind = new Choice<MealKind>(T("Mahlzeit", "Meal"), Enum.GetValues<MealKind>().Select(one => (one, Words.Of(one))), _meal?.Kind ?? MealKind.Dinner);
        var words = Fields.Add("text", "", text);
        void Show() => words.Label = recipe.Chosen is null ? T("Was gibt es?", "What is there to eat?") : T("Notiz", "Note");
        recipe.SelectionChanged += (_, _) => Show();
        Show();
        var form = new StackPanel { Spacing = 16, Children = { Fields.Add("recipeId", T("Rezept", "Recipe"), recipe), words, MatFormFields.Pair(Fields.Add("date", T("Tag", "Day"), day), Fields.Add("kind", T("Mahlzeit", "Meal"), kind)) } };
        Frame.Body = MatPage.FormBody(form, 640);
        Frame.SetFooter(MatPage.FormActions(Save(async () =>
        {
            var on = day.Value ?? _day;
            await Family.SaveMealAsync(_meal?.Id, new MealInput(on, kind.Chosen, text.Text ?? "", recipe.Chosen), Left);
            Window.Memory.MealsDay = on;
        }, _back), Back(_back), _meal is null ? null : Delete(T("Aus dem Plan nehmen", "Remove from the plan"), T("Das Rezept bleibt.", "The recipe stays."), () => Family.DeleteMealAsync(_meal.Id, Left), _back, T("Entfernen", "Remove"))));
        if (_recipe is null && _meal is null) Ui.Post(() => text.Focus());
    }
}

/// <summary>Which ingredients go onto which shopping list; what is in the house is left out.</summary>
internal sealed class ShopPage : Page
{
    private readonly IReadOnlyList<string> _lines;
    private readonly Action _back;
    private bool _isShown;

    public ShopPage(MainWindow window, IReadOnlyList<string> lines, Action back) : base(window, T("Auf die Einkaufsliste", "To the shopping list"), T("Nimm das Häkchen weg bei dem, was ihr noch habt.", "Take away the tick at what you still have.")) => (_lines, _back) = (lines, back);

    public override Task LoadAsync() => _isShown ? Task.CompletedTask : ShowAsync(Family.Lists(), lists => { if (!_isShown) Show([.. lists.Where(list => list.Kind == ListKind.Shopping)]); });

    private void Show(List<FamilyList> lists)
    {
        _isShown = true;
        if (lists.Count == 0)
        {
            Frame.Body = new MatEmptyState("cart", T("Noch keine Einkaufsliste", "No shopping list yet"), T("Lege zuerst eine Liste für den Einkauf an.", "Make a list for the shopping first."), Ui.Button("plus", T("Neue Liste", "New list"), () => Window.Open(Place.Lists, () => new ListPage(Window, null)), isPrimary: true));
            Frame.SetFooter(new MatActionBar { Children = { Back(_back) } });
            return;
        }
        var target = new Choice<long>(T("Welche Liste?", "Which list?"), lists.Select(list => (list.Id, list.Name)), lists.Any(list => list.Id == Window.Memory.List) ? Window.Memory.List!.Value : lists[0].Id);
        var boxes = _lines.Select(line => new CheckBox { Content = line, IsChecked = true }).ToList();
        var column = new StackPanel { Spacing = 2 };
        column.Children.AddRange(boxes);
        var form = new StackPanel { Spacing = 16 };
        if (lists.Count > 1) form.Children.Add(Fields.Add("listId", T("Welche Liste?", "Which list?"), target));
        form.Children.Add(Ui.Card(column, 14));
        Frame.Body = MatPage.FormBody(form, 640);
        Button save = null!;
        save = Save(async () =>
        {
            await Family.ShopAsync(target.Chosen, [.. boxes.Where(box => box.IsChecked == true).Select(box => (string)box.Content!)], Left);
            Window.Memory.List = target.Chosen;
        }, () => Window.Go(Place.Lists), T("Hinzufügen", "Add"), "plus");
        foreach (var box in boxes) box.IsCheckedChanged += (_, _) => save.IsEnabled = boxes.Any(one => one.IsChecked == true);
        Frame.SetFooter(new MatActionBar { Children = { save, Back(_back) } });
    }
}
