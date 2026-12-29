using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatFamilyDesktop.Controls;
using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Pages;

/// <summary>Who belongs to the circle, who is invited, and the calendar for other programs.</summary>
internal sealed class FamilyPage : Page
{
    private readonly StackPanel _left = new() { Spacing = 16 };
    private readonly StackPanel _right = new() { Spacing = 16 };
    private List<Invitation> _invitations = [];
    private string? _feed;

    public FamilyPage(MainWindow window) : base(window, window.Core.Family.Circle?.Name ?? T("Familie", "Family"))
    {
        if (Circle.IsAdmin)
        {
            Frame.AddHeaderButton(Ui.Button("mail", T("Einladen", "Invite"), () => Window.Open(Place.Family, () => new InvitePage(Window))));
            Frame.AddHeaderButton(Ui.Button("plus", T("Person hinzufügen", "Add a person"), New, isPrimary: true));
        }
        Frame.Body = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new SideBySide(_left, _right, 700) { Margin = new Thickness(0, 0, 16, 8) } };
        Draw();
    }

    public override void New()
    {
        if (Circle.IsAdmin) Window.Open(Place.Family, () => new MemberPage(Window, null));
    }

    // The members come with the circle itself.
    public override async Task LoadAsync()
    {
        if (Circle.IsAdmin) await ShowAsync(Family.Invitations(), invitations => _invitations = invitations);
        Draw();
    }

    public override void Refresh()
    {
        base.Refresh();
        if (Family.Circle is null) return;
        Frame.Title = Circle.Name;
        Draw();
    }

    private void Draw()
    {
        var circle = Circle;
        _left.Children.Clear();
        _left.Children.Add(Rows.Card("users", T("Mitglieder", "Members"), circle.Members.Select(Line)));
        if (circle.IsAdmin) _left.Children.Add(Rows.Card("mail", T("Einladungen", "Invitations"), _invitations.Count == 0 ? [Rows.Nothing(T("Keine offenen Einladungen.", "No open invitations."))] : _invitations.Select(Line)));

        _right.Children.Clear();
        _right.Children.Add(Subscription());
        List<Control> ways = [];
        if (circle.IsAdmin) ways.Add(Way("edit", T("Kreis bearbeiten", "Edit circle"), () => Window.Open(Place.Family, () => new CirclePage(Window, isNew: false))));
        ways.Add(Way("plus", T("Neuer Kreis", "New circle"), () => Window.Open(Place.Family, () => new CirclePage(Window, isNew: true))));
        ways.Add(Way("mail", T("Einladung annehmen", "Accept an invitation"), () => Window.Open(Place.Family, () => new JoinPage(Window))));
        ways.Add(Way("logout", T("Kreis verlassen", "Leave circle"), () => _ = LeaveAsync()));
        _right.Children.Add(Rows.Card("home", T("Kreis", "Circle"), ways));
    }

    private static Control Way(string icon, string words, Action open)
    {
        var text = Ui.Text(words, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        text.Margin = new Thickness(12, 0);
        return Rows.Press(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), MinHeight = 24, Children = { Ui.Glyph(icon, size: 18), text.Cell(0, 1) } }, words, open);
    }

    private Control Line(Member member)
    {
        var name = Ui.Text(member.IsMe ? F("{0} (du)", "{0} (you)", member.Name) : member.Name, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        name.FontWeight = FontWeight.Medium;
        List<string> details = [Words.Of(member.Role)];
        if (member.Birthday is { } day) details.Add(day.ToString("M", Culture));
        if (!member.HasAccount) details.Add(T("ohne Konto", "without an account"));
        var text = new StackPanel { Margin = new Thickness(12, 0), Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { name, Ui.Text(string.Join(" · ", details), "MatText.Muted", wraps: false) } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { People.Round(member, 36), text.Cell(0, 1) } };
        var opens = Circle.IsAdmin || member.IsMe;
        if (opens) row.Children.Add(Ui.Glyph("chevron-right", "Mat.TextFaint", 16).Cell(0, 2));
        return Rows.Press(row, $"{member.Name}, {string.Join(", ", details)}", opens ? () => Window.Open(Place.Family, () => new MemberPage(Window, member)) : null);
    }

    private Control Line(Invitation invitation)
    {
        var name = Ui.Text(Circle.Find(invitation.MemberId)?.Name ?? Words.Of(invitation.Role), wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { name, Ui.Text(F("gilt bis {0}", "valid until {0}", Words.Brief(DateOnly.FromDateTime(invitation.Expires.LocalDateTime))), "MatText.Muted", wraps: false) } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { Ui.Icon("copy", T("Link kopieren", "Copy the link"), () => Copy(invitation.Url)), Ui.Icon("trash", T("Einladung zurückziehen", "Withdraw the invitation"), () => Run(async () =>
        {
            await Family.RevokeAsync(invitation.Id, Left);
            await LoadAsync();
        })) } };
        return new Border { Padding = new Thickness(10, 5), Child = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text, buttons.Cell(0, 1) } } };
    }

    private Control Subscription()
    {
        if (_feed is not { } feed)
            return Rows.Card("calendar", T("Kalender-Abo", "Calendar subscription"), [new Border { Padding = new Thickness(10, 4), Child = Ui.Button("link", T("In anderem Kalender zeigen", "Show in another calendar"), () => Run(async () =>
            {
                _feed = await Family.FeedAsync(Left);
                Draw();
            })).AtLeft() }]);
        var address = new SelectableTextBlock { Text = feed, TextWrapping = TextWrapping.Wrap, FontSize = MatTokens.Type.FsSm }.Use(TextBlock.ForegroundProperty, "Mat.Text");
        var note = Ui.Text(T("Wer diese Adresse hat, kann eure Termine lesen.", "Whoever has this address can read your events."), "MatText.Muted");
        var buttons = new MatActionBar { Children = { Ui.Button("copy", T("Kopieren", "Copy"), () => Copy(feed)), Ui.Button("x", T("Abo beenden", "End it"), () => _ = EndFeedAsync()) } };
        return Rows.Card("calendar", T("Kalender-Abo", "Calendar subscription"), [new StackPanel { Margin = new Thickness(10, 4), Spacing = 10, Children = { address, note, buttons } }]);
    }

    private void Copy(string words) => Run(async () =>
    {
        if (Window.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(words);
        Frame.Message.Show(T("Kopiert.", "Copied."), MatInfoSeverity.Success);
    });

    private async Task EndFeedAsync()
    {
        if (!await Dialogs.ConfirmDialog.AskAsync(Window, T("Abo beenden?", "End the subscription?"), T("Die Adresse funktioniert dann nicht mehr.", "The address stops working."), T("Beenden", "End it"), isDestructive: true)) return;
        await TryAsync(async () =>
        {
            await Family.EndFeedAsync(Left);
            _feed = null;
            Draw();
        });
    }

    private async Task LeaveAsync()
    {
        if (!await Dialogs.ConfirmDialog.AskAsync(Window, T("Kreis verlassen?", "Leave this circle?"), T("Du siehst Kalender, Listen und Fotos dann nicht mehr.", "You no longer see its calendar, lists and photos."), T("Verlassen", "Leave"), isDestructive: true)) return;
        await TryAsync(() => Family.LeaveCircleAsync(Left));
    }
}

/// <summary>A member: a child or a grandmother is one without an account.</summary>
internal sealed class MemberPage : Page
{
    public MemberPage(MainWindow window, Member? member) : base(window, member is null ? T("Person hinzufügen", "Add a person") : T("Person bearbeiten", "Edit person"))
    {
        void ToFamily() => window.Go(Place.Family);
        var used = Circle.Members.Select(one => one.Color).ToHashSet();
        var name = new TextBox { Text = member?.Name ?? "", MaxLength = 100 };
        var role = new RoleChoice(member?.Role ?? Role.Child, member?.HasAccount == true);
        var birthday = new MatDateField(T("Geburtstag", "Birthday"), T("Kein Geburtstag", "No birthday"));
        birthday.Show(member?.Birthday);
        var colour = new ColourChoice(Family.Colors, member?.Color ?? Family.Colors.FirstOrDefault(one => !used.Contains(one)) ?? Family.Colors.FirstOrDefault());
        var form = new StackPanel { Spacing = 16, Children = { Fields.Add("name", "Name", name) } };
        if (Circle.IsAdmin) form.Children.Add(Fields.Add("role", T("Rolle", "Role"), role));
        form.Children.Add(Fields.Add("birthday", T("Geburtstag", "Birthday"), birthday));
        form.Children.Add(Fields.Add("color", T("Farbe", "Colour"), colour));
        Frame.Body = MatPage.FormBody(form, 560);
        Frame.SetFooter(MatPage.FormActions(Save(() => Family.SaveMemberAsync(member?.Id, new MemberInput(name.Text ?? "", colour.Chosen, role.Chosen, birthday.Value), Left), ToFamily), Back(ToFamily),
            member is null or { IsMe: true } || !Circle.IsAdmin ? null : Delete(T("Aus dem Kreis entfernen", "Remove from the circle"), F("{0} gehört dann nicht mehr dazu.", "{0} no longer belongs to it.", member.Name), () => Family.RemoveMemberAsync(member.Id, Left), ToFamily, T("Entfernen", "Remove"))));
        if (member is null) AttachedToVisualTree += (_, _) => Ui.Post(() => name.Focus());
    }
}

/// <summary>What somebody may do, with a sentence about it.</summary>
internal sealed class RoleChoice : StackPanel
{
    private readonly Choice<Role> _role;

    public RoleChoice(Role role, bool hasAdmin)
    {
        var hint = Ui.Text("", "MatText.Muted");
        _role = new Choice<Role>(T("Rolle", "Role"), Enum.GetValues<Role>().Where(one => one != Role.Admin || hasAdmin || role == Role.Admin).Select(one => (one, Words.Of(one))), role);
        _role.SelectionChanged += (_, _) => hint.Text = Words.About(Chosen);
        hint.Text = Words.About(role);
        Spacing = 6;
        Children.AddRange([_role, hint]);
    }

    public Role Chosen => _role.Chosen;
}

/// <summary>An invitation is a link: it is passed on with whatever the family uses.</summary>
internal sealed class InvitePage : Page
{
    public InvitePage(MainWindow window) : base(window, T("Einladen", "Invite"), T("Die Einladung gilt einmal, sieben Tage lang.", "An invitation works once, for seven days."))
    {
        void ToFamily() => window.Go(Place.Family);
        var without = Circle.Members.Where(member => !member.HasAccount).ToList();
        var member = new Choice<long?>(T("Für wen?", "For whom?"), without.Select(one => ((long?)one.Id, one.Name)).Prepend((null, T("Jemand Neues", "Somebody new"))), null);
        var role = new RoleChoice(Role.Adult, hasAdmin: true);
        var roleField = Fields.Add("role", T("Rolle", "Role"), role);
        // Who is a member already keeps the role.
        member.SelectionChanged += (_, _) => roleField.IsVisible = member.Chosen is null;
        var form = new StackPanel { Spacing = 16 };
        if (without.Count > 0) form.Children.Add(Fields.Add("memberId", T("Für wen?", "For whom?"), member));
        form.Children.Add(roleField);
        Frame.Body = MatPage.FormBody(form, 560);
        Invitation? made = null;
        Frame.SetFooter(MatPage.FormActions(Save(async () => made = await Family.InviteAsync(Circle.Find(member.Chosen)?.Role ?? role.Chosen, member.Chosen, Left), () => ShowLink(made!, ToFamily), T("Einladung erstellen", "Create the invitation"), "mail"), Back(ToFamily)));
    }

    private void ShowLink(Invitation made, Action back)
    {
        var address = new TextBox { Text = made.Url, IsReadOnly = true, TextWrapping = TextWrapping.Wrap };
        var copy = Ui.Button("copy", T("Link kopieren", "Copy the link"), () => Run(async () =>
        {
            if (Window.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(made.Url);
            Frame.Message.Show(T("Kopiert.", "Copied."), MatInfoSeverity.Success);
        }), isPrimary: true);
        Frame.Title = T("Einladung", "Invitation");
        Frame.Body = MatPage.FormBody(Fields.Add("url", T("Schick diesen Link", "Send this link"), address), 560);
        Frame.SetFooter(new MatActionBar { Children = { copy, Back(back) } });
    }
}

/// <summary>A new circle, or the name and colour of this one.</summary>
internal sealed class CirclePage : Page
{
    public CirclePage(MainWindow window, bool isNew) : base(window, isNew ? T("Neuer Kreis", "New circle") : T("Kreis bearbeiten", "Edit circle"), isNew ? T("Zum Beispiel eure Familie oder die Großeltern.", "For example your family or the grandparents.") : null)
    {
        void ToFamily() => window.Go(Place.Family);
        var now = isNew ? null : Circle;
        var name = new TextBox { Text = now?.Name ?? "", MaxLength = 100, Watermark = T("Familie Berg", "The Miller family") };
        var colour = new ColourChoice(Family.Colors, now?.Color ?? Family.Colors.FirstOrDefault());
        Frame.Body = MatPage.FormBody(new StackPanel { Spacing = 16, Children = { Fields.Add("name", "Name", name), Fields.Add("color", T("Farbe", "Colour"), colour) } }, 560);
        Frame.SetFooter(MatPage.FormActions(Save(async () =>
        {
            if (isNew) await Family.AddCircleAsync(name.Text ?? "", colour.Chosen, Left);
            else await Family.SaveCircleAsync(name.Text ?? "", colour.Chosen, Left);
        }, ToFamily), Back(ToFamily), isNew ? null : Delete(T("Kreis löschen", "Delete circle"), T("Kalender, Listen, Rezepte und Fotos aller Mitglieder werden gelöscht.", "The calendar, lists, recipes and photos of all members are deleted."), () => Family.DeleteCircleAsync(Left), ToFamily)));
        AttachedToVisualTree += (_, _) => Ui.Post(() => name.Focus());
    }
}

/// <summary>Somebody has sent a link: first who invites to what, then the yes.</summary>
internal sealed class JoinPage : Page
{
    private readonly TextBox _link = new() { Watermark = "https://…/Join/…" };

    public JoinPage(MainWindow window) : base(window, T("Einladung annehmen", "Accept an invitation"))
    {
        Ask();
        AttachedToVisualTree += (_, _) => Ui.Post(() => _link.Focus());
    }

    private void Ask()
    {
        Guid key = default;
        InvitationLook? look = null;
        Frame.Body = MatPage.FormBody(Fields.Add("link", T("Der Link, den du bekommen hast", "The link you were sent"), _link), 560);
        Frame.SetFooter(MatPage.FormActions(Save(async () =>
        {
            key = Family.KeyOf(_link.Text ?? "") ?? throw new FormException("link", T("Das ist kein Einladungslink.", "This is not an invitation link."));
            look = await Family.LookAsync(key, Left);
        }, () => Show(key, look!), T("Weiter", "Continue"), "arrow-right"), Back(() => Window.Go(Place.Family))));
    }

    private void Show(Guid key, InvitationLook look)
    {
        var name = Ui.Text(look.CircleName, "MatText.SectionTitle");
        var card = new StackPanel { Spacing = 6, Children = { name } };
        if (look.InvitedBy is { Length: > 0 } by) card.Children.Add(Ui.Text(F("{0} lädt dich ein.", "{0} invites you.", by), "MatText.Muted"));
        if (look.AlreadyMember) card.Children.Add(Ui.Text(T("Du gehörst schon dazu.", "You already belong to it."), "MatText.Muted"));
        Frame.Body = MatPage.FormBody(Ui.Card(card), 560);
        void ToToday() => Window.Go(Place.Today);
        Frame.SetFooter(new MatActionBar { Children = { look.AlreadyMember ? Save(() => Family.ChooseAsync(look.CircleId, Left), ToToday, T("Kreis öffnen", "Open the circle")) : Save(() => Family.JoinAsync(key, Left), ToToday, T("Beitreten", "Join")), Back(Ask) } });
    }
}
