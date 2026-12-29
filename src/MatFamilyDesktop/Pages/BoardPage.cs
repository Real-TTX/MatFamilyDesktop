using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatFamilyDesktop.Controls;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Pages;

/// <summary>What the family tells each other: words, photos, hearts and comments, the newest first.</summary>
internal sealed class BoardPage : Page
{
    private const int Wide = 680;
    private readonly StackPanel _column = new() { Spacing = 16, MaxWidth = Wide };
    private readonly ScrollViewer _scroll;
    /// <summary>Comments that are being typed: they survive that the page is drawn anew.</summary>
    private readonly Dictionary<long, string> _typed = [];
    private List<Post> _posts = [];
    private bool _hasMore;
    /// <summary>Older posts have been fetched: a new answer replaces only the first page.</summary>
    private int _firstPage;

    public BoardPage(MainWindow window) : base(window, T("Pinnwand", "Board"))
    {
        _scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new Border { Padding = new Thickness(0, 0, 14, 8), Child = _column } };
        if (Circle.CanEdit) Frame.AddHeaderButton(Ui.Button("plus", T("Neuer Beitrag", "New post"), New, isPrimary: true));
    }

    public override void New()
    {
        if (Circle.CanEdit) Window.Open(Place.Board, () => new PostPage(Window));
    }

    public override Task LoadAsync() => ShowAsync(Family.Posts(), page =>
    {
        var older = _posts.Skip(_firstPage).Where(post => page.Posts.All(now => now.Id != post.Id) && (page.Posts.Count == 0 || post.Id < page.Posts[^1].Id)).ToList();
        if (older.Count == 0) _hasMore = page.More;
        (_posts, _firstPage) = ([.. page.Posts, .. older], page.Posts.Count);
        Draw();
    });

    private void Draw()
    {
        if (_posts.Count == 0)
        {
            Frame.Body = new MatEmptyState("message", T("Noch nichts an der Pinnwand", "Nothing on the board yet"), T("Schreibt euch etwas oder zeigt ein Foto.", "Write something or show a photo."), Circle.CanEdit ? Ui.Button("plus", T("Neuer Beitrag", "New post"), New, isPrimary: true) : null);
            return;
        }
        var place = _scroll.Offset;
        _column.Children.Clear();
        _column.Children.AddRange(_posts.Select(Card));
        if (_hasMore)
        {
            var more = Ui.Button("chevron-down", T("Ältere Beiträge", "Older posts"), More);
            more.HorizontalAlignment = HorizontalAlignment.Center;
            _column.Children.Add(more);
        }
        if (Frame.Body != _scroll) Frame.Body = _scroll;
        _scroll.Offset = place;
    }

    private void More() => Run(async () =>
    {
        var page = await Family.AskAsync(Family.Posts(_posts[^1].Id), Left);
        _posts.AddRange(page.Posts.Where(post => _posts.All(now => now.Id != post.Id)));
        _hasMore = page.More;
        Draw();
    });

    private void Put(Post post)
    {
        if (_posts.FindIndex(one => one.Id == post.Id) is >= 0 and var at) _posts[at] = post;
        Draw();
    }

    private Control Card(Post post)
    {
        var name = Ui.Text(post.AuthorName, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        name.FontWeight = FontWeight.SemiBold;
        var who = new StackPanel { Margin = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center, Children = { name, Ui.Text(Words.When(post.Created), "MatText.Muted", wraps: false) } };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { People.Round(Circle.Find(post.Author)?.Initials ?? post.AuthorName[..Math.Min(1, post.AuthorName.Length)], post.AuthorColor, 36), who.Cell(0, 1) } };
        if (post.CanDelete) head.Children.Add(Ui.Icon("trash", T("Beitrag löschen", "Delete post"), () => _ = DeleteAsync(post)).Cell(0, 2));
        var column = new StackPanel { Spacing = 12, Children = { head } };
        if (post.Text.Length > 0) column.Children.Add(new SelectableTextBlock { Text = post.Text, TextWrapping = TextWrapping.Wrap, LineHeight = 22 }.Use(TextBlock.ForegroundProperty, "Mat.Text"));
        if (post.Photos.Count > 0) column.Children.Add(Photos(post));

        var heart = new Chip(F("Gefällt mir, {0}", "Like, {0}", post.Likes), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { new MatIcon { Icon = "heart", Size = 17, IsFilled = post.Liked }.Use(MatIcon.ForegroundProperty, post.Liked ? "Mat.Accent" : "Mat.TextMuted"), new TextBlock { Text = post.Likes.ToString(Culture), IsVisible = post.Likes > 0, VerticalAlignment = VerticalAlignment.Center } } }, post.Liked);
        heart.HorizontalAlignment = HorizontalAlignment.Left;
        heart.Click += (_, _) => Run(async () => Put(await Family.LikeAsync(post.Id, !post.Liked, Left)));
        column.Children.Add(heart);
        foreach (var comment in post.Comments) column.Children.Add(Line(comment));
        column.Children.Add(Answer(post));
        return Ui.Card(column, 18);
    }

    private Control Photos(Post post)
    {
        PhotoView View(Photo photo, int at, double height)
        {
            var view = new PhotoView(Family, photo.Id, Wide * 2, F("Foto {0} von {1}", "Photo {0} of {1}", at + 1, post.AuthorName)) { Height = height, Cursor = new Cursor(StandardCursorType.Hand), Focusable = true };
            void Open() => Window.Open(Place.Board, () => new PhotoPage(Window, post, at));
            view.PointerPressed += (_, e) => { if (e.GetCurrentPoint(view).Properties.IsLeftButtonPressed) Open(); };
            view.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) Open(); };
            return view;
        }
        // One photo keeps its shape, as long as it is not taller than wide.
        if (post.Photos.Count == 1) return View(post.Photos[0], 0, Math.Clamp((Wide - 36) * (double)post.Photos[0].Height / Math.Max(1, post.Photos[0].Width), 160, 480));
        var grid = new CardGrid(180, 8, most: post.Photos.Count == 2 ? 2 : 3);
        grid.Children.AddRange(post.Photos.Select((photo, at) => View(photo, at, 170)));
        return grid;
    }

    private Control Line(Comment comment)
    {
        var words = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, Inlines = [new Avalonia.Controls.Documents.Run(comment.AuthorName + "  ") { FontWeight = FontWeight.SemiBold }, new Avalonia.Controls.Documents.Run(comment.Text)] }.Use(TextBlock.ForegroundProperty, "Mat.Text");
        var text = new StackPanel { Margin = new Thickness(10, 0), VerticalAlignment = VerticalAlignment.Center, Children = { words, Ui.Text(Words.When(comment.Created), "MatText.Faint", wraps: false) } };
        var author = Circle.Find(comment.Author);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { People.Round(author?.Initials ?? comment.AuthorName[..Math.Min(1, comment.AuthorName.Length)], author?.Color ?? Circle.Color, 26), text.Cell(0, 1) } };
        if (comment.CanDelete) row.Children.Add(Ui.Icon("x", T("Kommentar löschen", "Delete comment"), () => Run(async () =>
        {
            await Family.DeleteCommentAsync(comment.Id, Left);
            await LoadAsync();
        })).Cell(0, 2));
        return row;
    }

    private Control Answer(Post post)
    {
        var text = new TextBox { Text = _typed.GetValueOrDefault(post.Id) ?? "", Watermark = T("Kommentieren …", "Comment …"), MaxLength = 1000 }.Named(F("Kommentar zu {0}", "Comment on {0}", post.AuthorName));
        void Send()
        {
            if (string.IsNullOrWhiteSpace(text.Text)) return;
            Run(async () =>
            {
                var answer = await Family.CommentAsync(post.Id, text.Text, Left);
                _typed.Remove(post.Id);
                Put(answer);
            });
        }
        var send = Ui.Icon("send", T("Senden", "Send"), Send);
        send.IsEnabled = !string.IsNullOrWhiteSpace(text.Text);
        text.TextChanged += (_, _) =>
        {
            _typed[post.Id] = text.Text ?? "";
            send.IsEnabled = !string.IsNullOrWhiteSpace(text.Text);
        };
        text.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Send();
        };
        send.Margin = new Thickness(6, 0, 0, 0);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text, send.Cell(0, 1) } };
    }

    private async Task DeleteAsync(Post post)
    {
        if (!await Dialogs.ConfirmDialog.AskAsync(Window, T("Beitrag löschen?", "Delete this post?"), T("Er verschwindet mit Fotos und Kommentaren.", "It disappears with its photos and comments."), T("Löschen", "Delete"), isDestructive: true)) return;
        await TryAsync(async () =>
        {
            await Family.DeletePostAsync(post.Id, Left);
            _posts.RemoveAll(one => one.Id == post.Id);
            await LoadAsync();
        });
    }
}

/// <summary>Something new for the board.</summary>
internal sealed class PostPage : Page
{
    /// <summary>As many as the server takes with one post.</summary>
    private const int Most = 10;

    public PostPage(MainWindow window) : base(window, T("Neuer Beitrag", "New post"))
    {
        void ToBoard() => window.Go(Place.Board);
        List<Picture> photos = [];
        var text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, MaxLength = 4000, Watermark = T("Was gibt es Neues?", "What is new?") };
        var shown = new WrapPanel();
        Button save = null!;
        void Show()
        {
            shown.Children.Clear();
            foreach (var photo in photos)
            {
                var remove = Ui.Icon("x", F("„{0}“ entfernen", "Remove “{0}”", photo.Name), () =>
                {
                    photos.Remove(photo);
                    Show();
                });
                var image = new Border { Width = 120, Height = 120, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = new Image { Source = PhotoView.Decode(photo.Data, 260), Stretch = Stretch.UniformToFill } };
                shown.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 12, 8), Children = { image, remove } });
            }
            save.IsEnabled = photos.Count > 0 || !string.IsNullOrWhiteSpace(text.Text);
        }
        save = Save(() => Family.AddPostAsync(text.Text ?? "", photos, Left), ToBoard, T("Veröffentlichen", "Post"), "send");
        // Enter begins a new line here.
        save.IsDefault = false;
        text.TextChanged += (_, _) => save.IsEnabled = photos.Count > 0 || !string.IsNullOrWhiteSpace(text.Text);
        var choose = Ui.Button("image", T("Fotos wählen", "Choose photos"), () => Run(async () =>
        {
            photos.AddRange(await Pictures.PickAsync(window, isMany: true));
            if (photos.Count > Most)
            {
                photos.RemoveRange(Most, photos.Count - Most);
                Frame.Message.Show(F("Ein Beitrag hat höchstens {0} Fotos.", "A post has at most {0} photos.", Most), MatInfoSeverity.Warning);
            }
            Show();
        }));
        choose.HorizontalAlignment = HorizontalAlignment.Left;
        Show();
        Frame.Body = MatPage.FormBody(new StackPanel { Spacing = 16, Children = { Fields.Add("text", "Text", text), Fields.Add("photos", T("Fotos", "Photos"), new StackPanel { Spacing = 12, Children = { shown, choose } }) } }, 640);
        Frame.SetFooter(MatPage.FormActions(save, Back(ToBoard)));
        AttachedToVisualTree += (_, _) => Ui.Post(() => text.Focus());
    }
}

/// <summary>One photo as large as the window; the arrow keys go through the others of the post.</summary>
internal sealed class PhotoPage : Page
{
    private readonly Post _post;
    private readonly ContentControl _view = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Focusable = true };
    private int _at;

    public PhotoPage(MainWindow window, Post post, int at) : base(window, post.AuthorName)
    {
        (_post, _at) = (post, at);
        if (post.Photos.Count > 1)
        {
            Frame.AddHeaderButton(Ui.Icon("chevron-left", T("Vorheriges Foto", "Previous photo"), () => Turn(-1)));
            Frame.AddHeaderButton(Ui.Icon("chevron-right", T("Nächstes Foto", "Next photo"), () => Turn(1)));
        }
        Frame.Body = _view;
        Frame.SetFooter(new MatActionBar { Children = { Back(() => window.Go(Place.Board)), Ui.Button("save", T("Speichern unter …", "Save as …"), () => Run(KeepAsync)) } });
        AttachedToVisualTree += (_, _) => Ui.Post(() => _view.Focus());
        Turn(0);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.Left) Turn(-1);
        else if (e.Key == Key.Right) Turn(1);
        else if (e.Key == Key.Escape) Window.Go(Place.Board);
        else return;
        e.Handled = true;
    }

    private void Turn(int by)
    {
        _at = (_at + by + _post.Photos.Count) % _post.Photos.Count;
        Frame.Subtitle = _post.Photos.Count > 1 ? F("Foto {0} von {1}", "Photo {0} of {1}", _at + 1, _post.Photos.Count) : Words.When(_post.Created);
        _view.Content = new PhotoView(Family, _post.Photos[_at].Id, 2048, Frame.Subtitle, Stretch.Uniform);
    }

    private async Task KeepAsync()
    {
        var photo = _post.Photos[_at];
        var file = await Window.StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions { SuggestedFileName = $"MatFamily {_post.Created.LocalDateTime:yyyy-MM-dd} {_at + 1}.jpg", DefaultExtension = "jpg" });
        if (file is null) return;
        var data = await Family.PhotoAsync(photo.Id, Left);
        await using var stream = await file.OpenWriteAsync();
        await stream.WriteAsync(data, Left);
    }
}
