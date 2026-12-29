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

/// <summary>The lists at the left, the entries of the chosen one beside them; what is typed above them is added.</summary>
internal sealed class ListsPage : Page
{
    private readonly ListBox _lists = new ListBox { Width = 240 }.Themed("MatList").Named(T("Listen", "Lists"));
    private readonly ScrollViewer _items = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly TextBox _new = new() { MaxLength = 2000 };
    private readonly Button _add;
    private readonly Button _edit;
    private readonly TextBlock _name = Ui.Text("", "MatText.SectionTitle", wraps: false);
    private readonly DockPanel _detail;
    private readonly Grid _entry;
    private List<FamilyList> _all = [];
    private ListDetail? _shown;
    private bool _isFilling;
    private bool _showsDone;

    public ListsPage(MainWindow window) : base(window, T("Listen", "Lists"))
    {
        _add = Ui.Button("plus", T("Hinzufügen", "Add"), Add, isPrimary: true);
        _add.Margin = new Thickness(8, 0, 0, 0);
        _new.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Add();
        };
        _edit = Ui.Button("edit", T("Liste bearbeiten", "Edit list"), () => { if (_shown is { } shown) Window.Open(Place.Lists, () => new ListPage(Window, shown.List)); });
        _entry = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 10), Children = { _new, _add.Cell(0, 1) }, IsVisible = Circle.CanEdit };
        _name.VerticalAlignment = VerticalAlignment.Center;
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 36, Children = { _name, _edit.Cell(0, 1) } };
        _edit.IsVisible = Circle.CanEdit;
        _detail = new DockPanel { Margin = new Thickness(24, 0, 0, 0), Children = { head.Docked(Dock.Top), _entry.Docked(Dock.Top), _items } };
        _lists.SelectionChanged += (_, _) =>
        {
            if (_isFilling || _lists.SelectedItem is not ListBoxItem { Tag: long id } || id == Window.Memory.List) return;
            Window.Memory.List = id;
            (_shown, _showsDone, _new.Text) = (null, false, "");
            _items.Content = null;
            _ = LoadListAsync();
        };
        if (Circle.CanEdit) Frame.AddHeaderButton(Ui.Button("plus", T("Neue Liste", "New list"), () => Window.Open(Place.Lists, () => new ListPage(Window, null))));
    }

    /// <summary>For tests.</summary>
    internal void Type(string text) => _new.Text = text;

    public override void New() => _new.Focus();

    public override async Task LoadAsync()
    {
        await ShowAsync(Family.Lists(), Fill);
        await LoadListAsync();
    }

    private void Fill(List<FamilyList> lists)
    {
        _all = lists;
        if (lists.Count == 0)
        {
            Frame.Body = new MatEmptyState("list-checks", T("Noch keine Listen", "No lists yet"), T("Für den Einkauf, Aufgaben oder das Kofferpacken.", "For shopping, tasks or the holiday packing."),
                Circle.CanEdit ? Ui.Button("plus", T("Neue Liste", "New list"), () => Window.Open(Place.Lists, () => new ListPage(Window, null)), isPrimary: true) : null);
            return;
        }
        if (lists.All(list => list.Id != Window.Memory.List)) (Window.Memory.List, _shown) = (lists[0].Id, null);
        _isFilling = true;
        _lists.Items.Clear();
        foreach (var list in lists)
        {
            var icon = new MatIcon { Icon = Words.IconOf(list.Kind), Size = 18, Foreground = Ui.Colour(list.Color), VerticalAlignment = VerticalAlignment.Center };
            var name = Ui.Text(list.Name, wraps: false);
            (name.Margin, name.VerticalAlignment) = (new Thickness(12, 0), VerticalAlignment.Center);
            var count = Ui.Text(list.Open > 0 ? list.Open.ToString(Culture) : "", "MatText.Muted", wraps: false);
            count.VerticalAlignment = VerticalAlignment.Center;
            _lists.Items.Add(new ListBoxItem { Tag = list.Id, Theme = Ui.Theme("MatChoiceRow"), Content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { icon, name.Cell(0, 1), count.Cell(0, 2) } }, IsSelected = list.Id == Window.Memory.List }
                .Named(F("{0}: {1} offen", "{0}: {1} open", list.Name, list.Open)));
        }
        _isFilling = false;
        if (Frame.Body is not Grid) Frame.Body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { _lists, _detail.Cell(0, 1) } };
    }

    private Task LoadListAsync() => Window.Memory.List is { } id && _all.Count > 0 ? ShowAsync(Family.List(id), detail => { if (Window.Memory.List == id) Show(detail); }) : Task.CompletedTask;

    private void Show(ListDetail detail)
    {
        _shown = detail;
        _name.Text = detail.List.Name;
        _new.Watermark = detail.List.Kind == ListKind.Shopping ? T("Was fehlt? z. B. 2 l Milch", "What do you need? e.g. 2 l milk") : T("Was ist zu tun?", "What needs doing?");
        _new.Named(T("Neuer Eintrag", "New entry"));
        var open = detail.Items.Where(item => !item.Done).ToList();
        var done = detail.Items.Where(item => item.Done).ToList();
        var column = new StackPanel { Margin = new Thickness(0, 0, 14, 8) };
        if (open.Count == 0) column.Children.Add(Rows.Nothing(done.Count > 0 ? T("Alles erledigt", "All done") : T("Nichts auf der Liste", "Nothing on the list")));
        if (detail.List.Kind == ListKind.Shopping)
        {
            // The order of a walk through the shop, as the server sorts them.
            foreach (var aisle in open.GroupBy(item => (item.Aisle, item.AisleName)))
            {
                column.Children.Add(Heading(aisle.Key.AisleName ?? ""));
                column.Children.AddRange(aisle.Select(Line));
            }
        }
        else column.Children.AddRange(open.Select(Line));
        if (done.Count > 0)
        {
            var toggle = new Button { Padding = new Thickness(10, 4), Margin = new Thickness(0, 14, 0, 2), Content = new MatIconLabel { Icon = _showsDone ? "chevron-down" : "chevron-right", Text = F("Erledigt ({0})", "Done ({0})", done.Count) } }.Themed("MatButton.Ghost");
            toggle.Click += (_, _) =>
            {
                _showsDone = !_showsDone;
                Show(detail);
            };
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { toggle } };
            if (Circle.CanEdit)
            {
                var clear = Ui.Button("broom", T("Erledigtes entfernen", "Remove what is done"), Clear).Themed("MatButton.Ghost");
                clear.Margin = new Thickness(0, 14, 0, 2);
                head.Children.Add(clear.Cell(0, 2));
            }
            column.Children.Add(head);
            if (_showsDone) column.Children.AddRange(done.Select(Line));
        }
        var place = _items.Offset;
        _items.Content = column;
        _items.Offset = place;
    }

    private static TextBlock Heading(string words)
    {
        var heading = Ui.Text(words, "MatText.Muted", wraps: false);
        (heading.FontWeight, heading.Margin) = (FontWeight.SemiBold, new Thickness(10, 12, 0, 2));
        return heading;
    }

    private Control Line(ListItem item) => Rows.Item(item, Circle, Circle.CanEdit ? done => Check(item, done) : null, Circle.CanEdit ? () => Window.Open(Place.Lists, () => new ItemPage(Window, item, () => Window.Go(Place.Lists))) : null);

    private void Check(ListItem item, bool done) => Run(async () =>
    {
        try { await Family.CheckAsync(item.Id, done, Left); }
        // As it was before.
        catch (Exception) when (!Left.IsCancellationRequested) { if (_shown is { } shown) Show(shown); throw; }
        await LoadAsync();
    });

    internal void Add()
    {
        if (_shown is not { } shown || string.IsNullOrWhiteSpace(_new.Text)) return;
        var text = _new.Text;
        Run(async () =>
        {
            _add.IsEnabled = false;
            try { Show(await Family.AddItemsAsync(shown.List.Id, text, Left)); }
            finally { _add.IsEnabled = true; }
            _new.Text = "";
            _new.Focus();
            await LoadAsync();
        });
    }

    private async void Clear()
    {
        if (_shown is not { } shown || !await Dialogs.ConfirmDialog.AskAsync(Window, T("Erledigtes entfernen?", "Remove what is done?"), T("Alle erledigten Einträge verschwinden von der Liste.", "All entries that are done disappear from the list."), T("Entfernen", "Remove"), isDestructive: true)) return;
        Run(async () =>
        {
            Show(await Family.ClearListAsync(shown.List.Id, Left));
            await LoadAsync();
        });
    }
}

/// <summary>A new list, or one that is changed.</summary>
internal sealed class ListPage : Page
{
    public ListPage(MainWindow window, FamilyList? list) : base(window, list is null ? T("Neue Liste", "New list") : T("Liste bearbeiten", "Edit list"))
    {
        void Back() => window.Go(Place.Lists);
        var name = new TextBox { Text = list?.Name ?? "", MaxLength = 100 };
        var kind = new Choice<ListKind>(T("Art", "Kind"), Enum.GetValues<ListKind>().Select(one => (one, Words.Of(one))), list?.Kind ?? ListKind.Shopping);
        var colour = new ColourChoice(Family.Colors, list?.Color ?? Family.Colors.FirstOrDefault());
        var form = new StackPanel { Spacing = 16, Children = { Fields.Add("name", "Name", name), Fields.Add("kind", T("Art", "Kind"), kind), Fields.Add("color", T("Farbe", "Colour"), colour) } };
        Frame.Body = MatPage.FormBody(form, 560);
        Frame.SetFooter(MatPage.FormActions(Save(async () => Window.Memory.List = (await Family.SaveListAsync(list?.Id, name.Text ?? "", kind.Chosen, colour.Chosen, Left)).List.Id, Back), Page.Back(Back),
            list is null || Circle.Role == Role.Child ? null : Delete(T("Liste löschen", "Delete list"), T("Die Liste verschwindet mit allem darauf.", "The list disappears with everything on it."), () => Family.DeleteListAsync(list.Id, Left), Back)));
        if (list is null) AttachedToVisualTree += (_, _) => Ui.Post(() => name.Focus());
    }
}

/// <summary>An entry of a list with everything that can be said about it.</summary>
internal sealed class ItemPage : Page
{
    public ItemPage(MainWindow window, ListItem item, Action back) : base(window, T("Eintrag bearbeiten", "Edit entry"))
    {
        // The start page does not know the kind of the list; what it shows are tasks.
        var isShopping = Family.Kept(Family.Lists())?.FirstOrDefault(list => list.Id == item.ListId)?.Kind == ListKind.Shopping;
        var text = new TextBox { Text = item.Text, MaxLength = 200 };
        var quantity = new TextBox { Text = item.Quantity ?? "", MaxLength = 50 };
        var aisle = new Choice<int?>(T("Abteilung", "Section of the shop"), (Family.Me?.Aisles ?? []).Select(one => ((int?)one.Id, one.Name)), item.Aisle);
        var who = new Choice<long?>(T("Wer macht es?", "Who does it?"), [(null, T("Niemand", "Nobody")), .. Circle.Members.Where(member => member.Role != Role.Guest).Select(member => ((long?)member.Id, member.Name))], item.Assignee);
        var due = new MatDateField(T("Fällig", "Due"), T("Kein Tag", "No day"));
        due.Show(item.Due);
        var time = new TimeField(T("Uhrzeit", "Time"), item.DueTime);
        var rule = new RuleField(item.Rule, item.Due ?? Words.Today);
        var notes = new TextBox { Text = item.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 80, MaxLength = 2000 };
        var form = new StackPanel { Spacing = 16, Children = { Fields.Add("text", T("Text", "Text"), text) } };
        if (isShopping) form.Children.Add(MatFormFields.Pair(Fields.Add("quantity", T("Menge", "Quantity"), quantity), Fields.Add("aisle", T("Abteilung", "Section of the shop"), aisle)));
        else
        {
            form.Children.Add(Fields.Add("assignee", T("Wer macht es?", "Who does it?"), who));
            form.Children.Add(Fields.Add("due", T("Fällig", "Due"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { due, time } }));
            form.Children.Add(rule);
            void Show() => (time.IsVisible, rule.IsVisible) = (due.Value is not null, due.Value is not null);
            due.Chosen += day =>
            {
                if (day is { } to) rule.Starts(to);
                Show();
            };
            Show();
        }
        form.Children.Add(Fields.Add("notes", T("Notizen", "Notes"), notes));
        Frame.Body = MatPage.FormBody(form, 640);
        Frame.SetFooter(MatPage.FormActions(Save(async () =>
        {
            if (!time.IsValid) throw new FormException("due", T("Gib eine Uhrzeit ein, zum Beispiel 17:00.", "Enter a time, for example 17:00."));
            var isDue = !isShopping && due.Value is not null;
            await Family.SaveItemAsync(item.Id, new ItemInput(text.Text ?? "", isShopping ? quantity.Text : item.Quantity, isShopping ? aisle.Chosen : item.Aisle, notes.Text, isShopping ? item.Assignee : who.Chosen,
                isShopping ? item.Due : due.Value, isShopping ? item.DueTime : isDue ? time.Time : null, isShopping ? item.Rule : isDue ? rule.Text : null), Left);
        }, back), Back(back), Delete(T("Eintrag löschen", "Delete entry"), T("Der Eintrag verschwindet von der Liste.", "The entry disappears from the list."), () => Family.DeleteItemAsync(item.Id, Left), back)));
    }
}
