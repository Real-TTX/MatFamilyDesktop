using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using MatDesktop;
using MatFamilyDesktop.Controls;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Pages;

/// <summary>The recipes of the family as cards, the favourites first.</summary>
internal sealed class RecipesPage : Page
{
    private readonly MatListToolbar _tools = new(T("Rezepte suchen", "Search recipes"));
    private readonly CheckBox _favourites;
    private readonly ScrollViewer _cards = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private List<Recipe> _all = [];

    public RecipesPage(MainWindow window) : base(window, T("Rezepte", "Recipes"))
    {
        _favourites = _tools.AddSwitch(T("Nur Favoriten", "Favourites only"));
        _tools.SearchBox.Text = window.Memory.RecipeSearch;
        _tools.Changed += (_, _) =>
        {
            window.Memory.RecipeSearch = _tools.SearchText;
            Draw();
        };
        Frame.SetToolbar(_tools);
        if (Circle.CanEdit) Frame.AddHeaderButton(Ui.Button("plus", T("Neues Rezept", "New recipe"), New, isPrimary: true));
    }

    public override void New()
    {
        if (Circle.CanEdit) Window.Open(Place.Recipes, () => new RecipeForm(Window, null));
    }

    public override Task LoadAsync() => ShowAsync(Family.Recipes(), recipes =>
    {
        _all = recipes;
        Draw();
    });

    private void Draw()
    {
        Frame.ShowTools(_all.Count > 0);
        if (_all.Count == 0)
        {
            Frame.Body = new MatEmptyState("chef", T("Noch keine Rezepte", "No recipes yet"), T("Sammelt, was euch schmeckt.", "Collect what tastes good to all of you."), Circle.CanEdit ? Ui.Button("plus", T("Neues Rezept", "New recipe"), New, isPrimary: true) : null);
            return;
        }
        var shown = _all.Where(recipe => recipe.Name.Contains(_tools.SearchText, StringComparison.CurrentCultureIgnoreCase) && (_favourites.IsChecked != true || recipe.Favorite))
            .OrderByDescending(recipe => recipe.Favorite).ThenBy(recipe => recipe.Name, StringComparer.Create(Culture, true)).ToList();
        if (shown.Count == 0) _cards.Content = Rows.Nothing(T("Nichts gefunden.", "Nothing found."));
        else
        {
            var grid = new CardGrid(196, 16) { Margin = new Thickness(0, 0, 14, 8) };
            grid.Children.AddRange(shown.Select(Card));
            _cards.Content = grid;
        }
        if (Frame.Body != _cards) Frame.Body = _cards;
    }

    private Control Card(Recipe recipe)
    {
        Control picture = recipe.Photo is { } photo ? new PhotoView(Family, photo, 480, recipe.Name) { Height = 132, CornerRadius = new CornerRadius(8) }
            : new Border { Height = 132, CornerRadius = new CornerRadius(8), Child = Glyph("chef") }.Use(Border.BackgroundProperty, "Mat.AccentSoft");
        var name = Ui.Text(recipe.Name, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        name.FontWeight = FontWeight.SemiBold;
        var details = Ui.Text(Details(recipe.Minutes, recipe.Servings), "MatText.Muted", wraps: false);
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(4, 10, 4, 2), Children = { new StackPanel { Spacing = 2, Children = { name, details } } } };
        if (recipe.Favorite) line.Children.Add(new MatIcon { Icon = "heart", Size = 18, IsFilled = true, VerticalAlignment = VerticalAlignment.Center }.Use(MatIcon.ForegroundProperty, "Mat.Accent").Named(T("Favorit", "Favourite")).Cell(0, 1));
        var button = new Button { Content = new StackPanel { Children = { picture, line } }, Padding = new Thickness(8), CornerRadius = new CornerRadius(14), FontWeight = FontWeight.Normal, VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch }.Named(recipe.Name);
        button.Click += (_, _) => Window.Open(Place.Recipes, () => new RecipePage(Window, recipe.Id, () => Window.Go(Place.Recipes)));
        return button;
    }

    internal static MatIcon Glyph(string icon) => new MatIcon { Icon = icon, Size = 40, StrokeWidth = 1.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.Use(MatIcon.ForegroundProperty, "Mat.AccentText");
    internal static string Details(int? minutes, int servings) => (minutes is { } many ? F("{0} Min. · ", "{0} min · ", many) : "") + (servings == 1 ? T("1 Portion", "1 serving") : F("{0} Portionen", "{0} servings", servings));
}

/// <summary>One recipe to cook from: the ingredients for as many as eat, the steps beside them.</summary>
internal sealed class RecipePage : Page
{
    private readonly long _id;
    private readonly Action _back;
    private int? _servings;
    private RecipeDetail? _shown;

    public RecipePage(MainWindow window, long id, Action back) : base(window, "") => (_id, _back) = (id, back);

    public override Task LoadAsync() => ShowAsync(Family.Recipe(_id, _servings), Show);

    private void Show(RecipeDetail recipe)
    {
        var isFirst = _shown is null;
        _shown = recipe;
        _servings ??= recipe.For;
        Frame.Title = recipe.Name;
        Frame.Subtitle = RecipesPage.Details(recipe.Minutes, recipe.Servings);

        var fewer = Ui.Icon("minus", T("Eine Portion weniger", "One serving less"), () => Serve(-1));
        fewer.IsEnabled = recipe.For > 1;
        var many = Ui.Text(recipe.For == 1 ? T("1 Portion", "1 serving") : F("{0} Portionen", "{0} servings", recipe.For), wraps: false);
        many.VerticalAlignment = VerticalAlignment.Center;
        var stepper = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { fewer, many, Ui.Icon("plus", T("Eine Portion mehr", "One serving more"), () => Serve(1)) } };
        var ingredients = Rows.Card("list", T("Zutaten", "Ingredients"), recipe.Lines.Count == 0 ? [Rows.Nothing("–")] : recipe.Lines.Select(line => new SelectableTextBlock { Text = line, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 4) }), stepper);
        var steps = new List<Control>();
        foreach (var (step, at) in recipe.StepLines.Select((step, at) => (step, at + 1)))
        {
            var number = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), VerticalAlignment = VerticalAlignment.Top, Child = new TextBlock { Text = at.ToString(Culture), FontWeight = FontWeight.SemiBold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.Use(TextBlock.ForegroundProperty, "Mat.AccentText") }.Use(Border.BackgroundProperty, "Mat.AccentSoft");
            var words = new SelectableTextBlock { Text = step, TextWrapping = TextWrapping.Wrap, LineHeight = 22, Margin = new Thickness(12, 2, 0, 0) };
            steps.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(10, 7), Children = { number, words.Cell(0, 1) } });
        }
        var preparation = Rows.Card("chef", T("Zubereitung", "Preparation"), steps.Count == 0 ? [Rows.Nothing("–")] : steps);
        var left = new StackPanel { Spacing = 16 };
        if (recipe.Photo is { } photo) left.Children.Add(new PhotoView(Family, photo, 900, recipe.Name) { Height = 230, CornerRadius = new CornerRadius(12) });
        left.Children.Add(ingredients);
        var right = new StackPanel { Spacing = 16, Children = { preparation } };
        if (Ui.IsPage(recipe.Source)) right.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Button("external", new Uri(recipe.Source!).Host, () => Ui.OpenPage(recipe.Source!)) } });
        else if (recipe.Source is { Length: > 0 } source) right.Children.Add(Ui.Text(source, "MatText.Muted"));
        Frame.Body = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new SideBySide(left, right, 720, 0.42) { Margin = new Thickness(0, 0, 16, 8) } };
        if (!isFirst) return;

        var buttons = new MatActionBar { Children = { Back(_back) } };
        if (Circle.CanEdit)
        {
            buttons.Children.Add(Ui.Button("utensils", T("Einplanen", "Plan"), () => Window.Open(Place.Meals, () => new MealPage(Window, null, Words.Today, _id, () => Window.Go(Place.Meals)))));
            buttons.Children.Add(Ui.Button("cart", T("Auf die Einkaufsliste", "To the shopping list"), () => { if (_shown is { Lines.Count: > 0 } now) Window.Open(Place.Recipes, () => new ShopPage(Window, now.Lines, () => Window.Open(Place.Recipes, () => new RecipePage(Window, _id, _back)))); }));
            var favourite = new Chip(T("Favorit", "Favourite"), new MatIconLabel { Icon = "heart", Text = T("Favorit", "Favourite") }, recipe.Favorite);
            favourite.IsCheckedChanged += (_, _) => Run(() => Family.FavoriteAsync(_id, favourite.IsChecked == true, Left));
            Frame.AddHeaderButton(favourite);
            Frame.AddHeaderButton(Ui.Button("edit", T("Bearbeiten", "Edit"), () => { if (_shown is { } now) Window.Open(Place.Recipes, () => new RecipeForm(Window, now, _back)); }, isPrimary: true));
        }
        Frame.SetFooter(buttons);
    }

    private void Serve(int more)
    {
        _servings = Math.Clamp((_servings ?? 4) + more, 1, 100);
        _ = LoadAsync();
    }
}

/// <summary>A new recipe, or one that is changed.</summary>
internal sealed class RecipeForm : Page
{
    private Picture? _photo;
    private bool _removes;

    /// <param name="back">Where the recipe itself goes back to.</param>
    public RecipeForm(MainWindow window, RecipeDetail? recipe, Action? back = null) : base(window, recipe is null ? T("Neues Rezept", "New recipe") : T("Rezept bearbeiten", "Edit recipe"))
    {
        void ToList() => window.Go(Place.Recipes);
        void Open(long id) => window.Open(Place.Recipes, () => new RecipePage(window, id, back ?? ToList));
        var made = recipe?.Id ?? 0;
        var name = new TextBox { Text = recipe?.Name ?? "", MaxLength = 200 };
        var servings = new NumericUpDown { Minimum = 1, Maximum = 100, Increment = 1, FormatString = "0", Value = recipe?.Servings ?? 4 }.Named(T("Portionen", "Servings"));
        var minutes = new NumericUpDown { Minimum = 1, Maximum = 10000, Increment = 5, FormatString = "0", Value = recipe?.Minutes }.Named(T("Minuten", "Minutes"));
        var ingredients = new TextBox { Text = recipe?.Ingredients ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 190, Watermark = T("500 g Mehl", "500 g flour") };
        var steps = new TextBox { Text = recipe?.Steps ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 190, Watermark = T("Alles verrühren", "Mix everything") };
        var source = new TextBox { Text = recipe?.Source ?? "", Watermark = "https://", MaxLength = 500 };
        var favourite = new ToggleSwitch { IsChecked = recipe?.Favorite == true }.Named(T("Favorit", "Favourite"));

        var picture = new Border { Width = 168, Height = 118, CornerRadius = new CornerRadius(10), ClipToBounds = true }.Use(Border.BackgroundProperty, "Mat.Surface3");
        var remove = Ui.Button("trash", T("Foto entfernen", "Remove the photo"), () => { });
        void ShowPhoto()
        {
            picture.Child = _photo is { } chosen ? new Image { Source = PhotoView.Decode(chosen.Data, 400), Stretch = Stretch.UniformToFill } : !_removes && recipe?.Photo is { } id ? new PhotoView(Family, id, 400, recipe.Name) : RecipesPage.Glyph("image");
            remove.IsVisible = _photo is not null || !_removes && recipe?.Photo is not null;
        }
        remove.Click += (_, _) =>
        {
            (_photo, _removes) = (null, true);
            ShowPhoto();
        };
        var choose = Ui.Button("image", T("Foto wählen", "Choose a photo"), () => Run(async () =>
        {
            if ((await Pictures.PickAsync(window, isMany: false)).FirstOrDefault() is not { } picked) return;
            (_photo, _removes) = (picked, false);
            ShowPhoto();
        }));
        ShowPhoto();

        var form = new StackPanel
        {
            Spacing = 16,
            Children =
            {
                Fields.Add("name", "Name", name),
                MatFormFields.Pair(Fields.Add("servings", T("Portionen", "Servings"), servings), Fields.Add("minutes", T("Minuten", "Minutes"), minutes)),
                MatFormFields.Pair(Fields.Add("ingredients", T("Zutaten", "Ingredients"), ingredients, T("Eine pro Zeile.", "One per line.")), Fields.Add("steps", T("Zubereitung", "Preparation"), steps, T("Ein Schritt pro Zeile.", "One step per line."))),
                Fields.Add("photo", T("Foto", "Photo"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { picture, new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { choose, remove } } } }),
                Fields.Add("source", T("Adresse des Rezepts", "Address of the recipe"), source),
                MatFormFields.SwitchRow(T("Favorit", "Favourite"), null, favourite, isLast: true)
            }
        };
        Frame.Body = MatPage.FormBody(form, 860);
        Frame.SetFooter(MatPage.FormActions(Save(async () => made = (await Family.SaveRecipeAsync(recipe?.Id, new RecipeInput(name.Text ?? "", ingredients.Text ?? "", steps.Text ?? "", (int)(servings.Value ?? 4), (int?)minutes.Value, source.Text ?? "", favourite.IsChecked == true), _photo, _removes, Left)).Id, () => Open(made)),
            Back(() => { if (recipe is null) ToList(); else Open(recipe.Id); }),
            recipe is null || Circle.Role == Role.Child ? null : Delete(T("Rezept löschen", "Delete recipe"), T("Es verschwindet auch aus dem Plan.", "It also disappears from the plan."), () => Family.DeleteRecipeAsync(recipe.Id, Left), ToList)));
        if (recipe is null) AttachedToVisualTree += (_, _) => Ui.Post(() => name.Focus());
    }
}

/// <summary>Photos of this computer, as small as the server needs them.</summary>
internal static class Pictures
{
    /// <summary>The longer side of a photo that is sent, as in the browser.</summary>
    private const int Side = 2048;

    public static async Task<IReadOnlyList<Picture>> PickAsync(Window window, bool isMany)
    {
        var picked = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = isMany ? T("Fotos wählen", "Choose photos") : T("Foto wählen", "Choose a photo"), AllowMultiple = isMany,
            FileTypeFilter = [new FilePickerFileType(T("Fotos", "Photos")) { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.gif"], MimeTypes = ["image/jpeg", "image/png", "image/webp", "image/gif"], AppleUniformTypeIdentifiers = ["public.jpeg", "public.png", "org.webmproject.webp", "com.compuserve.gif"] }]
        });
        List<Picture> pictures = [];
        foreach (var file in picked)
        {
            await using var stream = await file.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            var data = memory.ToArray();
            pictures.Add(new Picture(file.Name, await Task.Run(() => Smaller(data)) ?? throw new IOException(F("„{0}“ ist kein Foto, das MatFamily lesen kann.", "“{0}” is not a photo MatFamily can read.", file.Name))));
        }
        return pictures;
    }

    /// <summary>Smaller, upright and without what the camera has written into it. null when it is no photo.</summary>
    internal static byte[]? Smaller(byte[] data)
    {
        using var codec = SkiaSharp.SKCodec.Create(new MemoryStream(data));
        using var read = codec is null ? null : SkiaSharp.SKBitmap.Decode(codec);
        if (read is null) return null;
        var isTurned = codec!.EncodedOrigin is SkiaSharp.SKEncodedOrigin.LeftTop or SkiaSharp.SKEncodedOrigin.RightTop or SkiaSharp.SKEncodedOrigin.RightBottom or SkiaSharp.SKEncodedOrigin.LeftBottom;
        var (width, height) = isTurned ? (read.Height, read.Width) : (read.Width, read.Height);
        var scale = Math.Min(1f, (float)Side / Math.Max(width, height));
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale))));
        var canvas = surface.Canvas;
        // What is transparent becomes paper.
        canvas.Clear(SkiaSharp.SKColors.White);
        canvas.Scale(scale);
        switch (codec.EncodedOrigin)
        {
            case SkiaSharp.SKEncodedOrigin.TopRight: canvas.Translate(width, 0); canvas.Scale(-1, 1); break;
            case SkiaSharp.SKEncodedOrigin.BottomRight: canvas.Translate(width, height); canvas.RotateDegrees(180); break;
            case SkiaSharp.SKEncodedOrigin.BottomLeft: canvas.Translate(0, height); canvas.Scale(1, -1); break;
            case SkiaSharp.SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SkiaSharp.SKEncodedOrigin.RightTop: canvas.Translate(width, 0); canvas.RotateDegrees(90); break;
            case SkiaSharp.SKEncodedOrigin.RightBottom: canvas.Translate(width, height); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SkiaSharp.SKEncodedOrigin.LeftBottom: canvas.Translate(0, height); canvas.RotateDegrees(-90); break;
        }
        using var paint = new SkiaSharp.SKPaint { IsAntialias = true, FilterQuality = SkiaSharp.SKFilterQuality.High };
        using var image = SkiaSharp.SKImage.FromBitmap(read);
        canvas.DrawImage(image, 0, 0, paint);
        using var shot = surface.Snapshot();
        using var jpeg = shot.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
        return jpeg.ToArray();
    }
}
