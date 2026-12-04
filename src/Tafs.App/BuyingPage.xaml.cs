using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Account;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// Settings → Buying (docs/buying.md), as tafs cloud's <c>GET</c> and <c>PUT /v1/me/buying</c> keep it: who orders are in the
/// name of and the email shops write to, 1 to 5 delivery addresses, what invoices say (a company's with its VAT number), and
/// where the shop's documents go. Only for whoever manages billing: anyone else reads why, and no form. Checked here as tafs
/// cloud checks it before anything is sent (<see cref="BuyingProfile.Check(bool, IReadOnlySet{string}?)"/>), each refusal in the
/// app's words. A change drafted on an older version is refused (409 <c>stale</c>): the form is read again as it stands, and
/// says so.
/// </summary>
public sealed partial class BuyingPage : Page
{
    /// <summary>tafs cloud's read, as the session.</summary>
    public static Func<string, Task<CloudRead>>? Read { get; set; }

    /// <summary>tafs cloud's <c>PUT</c>, as the session.</summary>
    public static Func<string, byte[], Task<CloudRead>>? Put { get; set; }

    /// <summary>Whether this person manages billing, and whether the account is a company's, as KIFF says.</summary>
    public static Func<Task<(bool ManagesBilling, bool Company)>>? Who { get; set; }

    /// <summary>The account's tafs, for documents handed to another taf: id and name.</summary>
    public static Func<IReadOnlyList<(string Id, string Name)>>? Tafs { get; set; }

    KeptBuying? kept;
    bool company;
    bool busy;
    int reading;

    readonly TextBox buyerName = Field("buying.buyer_name");
    readonly TextBox buyerEmail = Field("buying.buyer_email");
    readonly TextBox buyerPhone = Field("buying.buyer_phone");
    readonly List<AddressFields> deliverTo = [];
    readonly StackPanel addresses = new() { Spacing = 16 };
    readonly Button addAddress = new();
    readonly TextBox invoiceName = Field("buying.invoice_name");
    readonly CheckBox invoiceSame = new();
    readonly AddressFields invoiceAddress = new();
    readonly TextBox invoiceVat = Field("buying.invoice_vat");
    readonly RadioButtons documents = new() { MaxColumns = 1 };
    readonly TextBox documentsConnection = Field("buying.documents_connection");
    readonly TextBox documentsFolder = Field("buying.documents_folder");
    readonly ComboBox documentsTaf = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Button save = new();

    static readonly string[] Kinds = ["files", "drive", "accounting", "taf"];

    public BuyingPage() => InitializeComponent();

    static Style Look(string key) => (Style)Application.Current.Resources[key];
    static Visibility Seen(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    static TextBox Field(string key)
    {
        var w = App.Words;
        var box = new TextBox { Header = w.Get(key), HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(box, w.Get(key));
        return box;
    }

    void OnBack(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack) Frame.GoBack();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var w = App.Words;
        BackButton.Content = "‹ " + w.Get("common.back");
        BackButton.Visibility = Seen(Frame.CanGoBack);
        Heading.Text = w.Get("buying.title");
        Intro.Text = w.Get("buying.intro");
        Who.Text = w.Get("buying.who");
        _ = LoadAsync(null);
    }

    /// <summary>
    /// Who this is, then the profile as kept. Someone who doesn't manage billing reads why and gets no form; a read that fails
    /// says so and draws no form, so nothing is sent over a profile not seen.
    /// </summary>
    async Task LoadAsync(string? say)
    {
        var w = App.Words;
        var mine = ++reading;
        if (Read is not { } read || Who is not { } who) return;
        (bool ManagesBilling, bool Company) me;
        try { me = await who(); }
        catch (Exception) { me = (false, false); }
        if (mine != reading) return;
        Form.Children.Clear();
        if (!me.ManagesBilling)
        {
            Show(null);
            return;
        }
        company = me.Company;
        var answer = await read(BuyingProfile.Path);
        if (mine != reading) return;
        kept = answer.Answer is { } json ? KeptBuying.Of(json) : null;
        if (kept is null)
        {
            Show(w.Get("common.could_not_read_why", ("what", w.Get("buying.title")), ("why", answer.Why ?? w.Get("error.ours"))), no: true);
            return;
        }
        DrawForm(w, kept.Profile);
        Show(say, no: say is not null && say != w.Get("buying.saved"));
    }

    void Show(string? line, bool no = false)
    {
        Said.Text = line ?? "";
        Said.Style = Look(no ? "TafsNoText" : "TafsOkText");
        Said.Visibility = Seen(line is not null);
    }

    void DrawForm(WordBook w, BuyingProfile? p)
    {
        buyerName.Text = p?.BuyerName ?? "";
        buyerEmail.Text = p?.BuyerEmail ?? "";
        buyerEmail.Description = w.Get("buying.buyer_email_help");
        buyerPhone.Text = p?.BuyerPhone ?? "";
        buyerPhone.Description = w.Get("buying.buyer_phone_help");
        buyerPhone.InputScope = new Microsoft.UI.Xaml.Input.InputScope { Names = { new Microsoft.UI.Xaml.Input.InputScopeName(Microsoft.UI.Xaml.Input.InputScopeNameValue.TelephoneNumber) } };
        buyerEmail.InputScope = new Microsoft.UI.Xaml.Input.InputScope { Names = { new Microsoft.UI.Xaml.Input.InputScopeName(Microsoft.UI.Xaml.Input.InputScopeNameValue.EmailSmtpAddress) } };
        Form.Children.Add(Section(w.Get("buying.buyer_title"), null, buyerName, buyerEmail, buyerPhone));

        deliverTo.Clear();
        foreach (var a in p?.DeliverTo is { Count: > 0 } to ? to : [null]) deliverTo.Add(new AddressFields(a));
        addAddress.Content = w.Get("buying.add_address");
        addAddress.Style = Look("TafsOutlineButton");
        addAddress.Click -= OnAddAddress;
        addAddress.Click += OnAddAddress;
        DrawAddresses(w);
        Form.Children.Add(Section(w.Get("buying.deliver_title"), w.Get("buying.deliver_help"), addresses, addAddress));

        var inv = p?.Invoice;
        invoiceName.Text = inv?.Name ?? "";
        invoiceVat.Text = inv?.VatNumber ?? "";
        invoiceVat.Description = w.Get(company ? "buying.invoice_help_company" : "buying.invoice_help_person");
        invoiceSame.Content = w.Get("buying.invoice_same_address");
        invoiceSame.IsChecked = inv is null || (p!.DeliverTo.Count > 0 && inv.Address == p.DeliverTo[0]);
        invoiceAddress.Fill(inv is not null && invoiceSame.IsChecked != true ? inv.Address : null);
        invoiceAddress.Panel.Visibility = Seen(invoiceSame.IsChecked != true);
        invoiceSame.Checked -= OnSameChanged;
        invoiceSame.Unchecked -= OnSameChanged;
        invoiceSame.Checked += OnSameChanged;
        invoiceSame.Unchecked += OnSameChanged;
        Form.Children.Add(Section(w.Get("buying.invoice_title"), w.Get(company ? "buying.invoice_help_company" : "buying.invoice_help_person"),
            invoiceName, invoiceSame, invoiceAddress.Panel, invoiceVat));

        documents.Items.Clear();
        foreach (var kind in Kinds) documents.Items.Add(w.Get("buying.documents_" + kind));
        var place = p?.DocumentsTo ?? new DocumentsPlace(company ? "drive" : "files");
        documents.SelectedIndex = Math.Max(0, Array.IndexOf(Kinds, place.Kind));
        documentsConnection.Text = place.Connection ?? "";
        documentsFolder.Text = place.Folder ?? "";
        documentsTaf.Header = w.Get("buying.documents_which_taf");
        documentsTaf.Items.Clear();
        var tafs = Tafs?.Invoke() ?? [];
        foreach (var t in tafs) documentsTaf.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t.Id });
        documentsTaf.SelectedIndex = tafs.ToList().FindIndex(t => t.Id == place.Taf);
        documents.SelectionChanged -= OnDocumentsChanged;
        documents.SelectionChanged += OnDocumentsChanged;
        ShowDocumentFields();
        Form.Children.Add(Section(w.Get("buying.documents_title"), w.Get("buying.documents_help"), documents, documentsConnection, documentsFolder, documentsTaf));

        var never = new TextBlock { Text = w.Get("buying.never_asked"), TextWrapping = TextWrapping.Wrap, FontSize = 13, Style = Look("TafsSoftText") };
        Form.Children.Add(never);
        save.Content = w.Get("buying.save");
        save.Style = Look("TafsPrimary");
        save.IsEnabled = !busy;
        AutomationProperties.SetAutomationId(save, "buying.save");
        save.Click -= OnSave;
        save.Click += OnSave;
        Form.Children.Add(save);
    }

    static StackPanel Section(string title, string? help, params UIElement[] children)
    {
        var s = new StackPanel { Spacing = 10 };
        var head = new TextBlock { Text = title, Style = Look("TafsListHead") };
        AutomationProperties.SetHeadingLevel(head, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        s.Children.Add(head);
        if (help is not null) s.Children.Add(new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, FontSize = 13, Style = Look("TafsSoftText") });
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    void DrawAddresses(WordBook w)
    {
        addresses.Children.Clear();
        foreach (var a in deliverTo)
        {
            var box = new StackPanel { Spacing = 8 };
            box.Children.Add(a.Panel);
            if (deliverTo.Count > 1)
            {
                var remove = new Button { Content = w.Get("buying.remove_address"), Style = Look("TafsQuietButton"), Padding = new Thickness(0) };
                remove.Click += (_, _) => { deliverTo.Remove(a); DrawAddresses(App.Words); };
                box.Children.Add(remove);
            }
            addresses.Children.Add(box);
        }
        addAddress.Visibility = Seen(deliverTo.Count < BuyingProfile.DeliverToMax);
    }

    void OnAddAddress(object sender, RoutedEventArgs e)
    {
        if (deliverTo.Count >= BuyingProfile.DeliverToMax) return;
        deliverTo.Add(new AddressFields(null));
        DrawAddresses(App.Words);
    }

    void OnSameChanged(object sender, RoutedEventArgs e) => invoiceAddress.Panel.Visibility = Seen(invoiceSame.IsChecked != true);

    void OnDocumentsChanged(object sender, SelectionChangedEventArgs e) => ShowDocumentFields();

    void ShowDocumentFields()
    {
        var kind = Kinds[Math.Max(0, documents.SelectedIndex)];
        documentsConnection.Visibility = Seen(kind is "drive" or "accounting");
        documentsFolder.Visibility = Seen(kind == "drive");
        documentsTaf.Visibility = Seen(kind == "taf");
    }

    static string? Optional(string text) => text.Trim().Length == 0 ? null : text;

    /// <summary>The profile as the form has it: optional fields left blank aren't sent; a personal account's blank invoice is none.</summary>
    BuyingProfile Drafted()
    {
        var to = deliverTo.Select(a => a.Address()).ToList();
        BuyingInvoice? invoice = null;
        var invoiceBlank = invoiceName.Text.Trim().Length == 0 && invoiceVat.Text.Trim().Length == 0
            && (invoiceSame.IsChecked == true || invoiceAddress.Blank);
        if (company || !invoiceBlank)
        {
            var address = invoiceSame.IsChecked == true && to.Count > 0 ? to[0] : invoiceAddress.Address();
            invoice = new BuyingInvoice(invoiceName.Text, address, Optional(invoiceVat.Text.Trim().ToUpperInvariant()));
        }
        var kind = Kinds[Math.Max(0, documents.SelectedIndex)];
        var place = kind switch
        {
            "drive" => new DocumentsPlace(kind, documentsConnection.Text, documentsFolder.Text),
            "accounting" => new DocumentsPlace(kind, documentsConnection.Text),
            "taf" => new DocumentsPlace(kind, Taf: (documentsTaf.SelectedItem as ComboBoxItem)?.Tag as string ?? ""),
            _ => new DocumentsPlace(kind),
        };
        return new BuyingProfile(buyerName.Text, buyerEmail.Text.Trim(), Optional(buyerPhone.Text.Replace(" ", "")), to, invoice, place);
    }

    IEnumerable<string> Typed() =>
        new[] { buyerName.Text, buyerEmail.Text, buyerPhone.Text, invoiceName.Text, invoiceVat.Text, documentsConnection.Text, documentsFolder.Text }
            .Concat(deliverTo.SelectMany(a => a.Texts)).Concat(invoiceAddress.Texts);

    /// <summary>
    /// Save: checked here first, each refusal in the app's words; then sent on the version read. Kept, the form is read again
    /// as kept. Stale, it's read again as it stands now, and says so. Any other refusal keeps what was typed.
    /// </summary>
    async void OnSave(object sender, RoutedEventArgs e)
    {
        var w = App.Words;
        if (busy || kept is not { } on || Put is not { } put) return;
        if (Typed().Any(BuyingProfile.HasHidden))
        {
            Show(w.Get("buying.error.hidden"), no: true);
            return;
        }
        var profile = Drafted();
        var tafs = Tafs?.Invoke() is { } list ? list.Select(t => t.Id).ToHashSet() : null;
        if (profile.Check(company, tafs) is { } code)
        {
            Show(w.Get("buying.error." + code), no: true);
            return;
        }
        busy = true;
        save.IsEnabled = false;
        CloudRead answer;
        try { answer = await put(BuyingProfile.Path, profile.Body(on.Version)); }
        finally
        {
            busy = false;
            save.IsEnabled = true;
        }
        if (answer.Answer is { } json && KeptBuying.Of(json) is { } now)
        {
            kept = now;
            await LoadAsync(w.Get("buying.saved"));
            return;
        }
        switch (answer.Status, answer.Code)
        {
            case (409, "stale"):
                await LoadAsync(w.Get("buying.error.stale"));
                break;
            case (403, _):
                Show(w.Get("buying.error.forbidden"), no: true);
                break;
            case (400, { } refused) when w.Has("buying.error." + refused):
                Show(w.Get("buying.error." + refused), no: true);
                break;
            default:
                Show(answer.Why ?? w.Get("error.ours"), no: true);
                break;
        }
    }

    /// <summary>One address's fields: name, the street lines, postal code, city, region and the two-letter country.</summary>
    sealed class AddressFields
    {
        readonly TextBox name = Field("buying.address_name");
        readonly TextBox line1 = Field("buying.address_line1");
        readonly TextBox line2 = Field("buying.address_line2");
        readonly TextBox postal = Field("buying.address_postal_code");
        readonly TextBox city = Field("buying.address_city");
        readonly TextBox region = Field("buying.address_region");
        readonly TextBox country = Field("buying.address_country");
        public StackPanel Panel { get; } = new() { Spacing = 8 };

        public AddressFields(BuyingAddress? a = null)
        {
            country.MaxLength = 2;
            country.CharacterCasing = CharacterCasing.Upper;
            foreach (var box in new[] { name, line1, line2, postal, city, region, country }) Panel.Children.Add(box);
            Fill(a);
        }

        public void Fill(BuyingAddress? a)
        {
            name.Text = a?.Name ?? "";
            line1.Text = a?.Line1 ?? "";
            line2.Text = a?.Line2 ?? "";
            postal.Text = a?.PostalCode ?? "";
            city.Text = a?.City ?? "";
            region.Text = a?.Region ?? "";
            country.Text = a?.Country ?? "";
        }

        public IEnumerable<string> Texts => [name.Text, line1.Text, line2.Text, postal.Text, city.Text, region.Text, country.Text];

        public bool Blank => Texts.All(t => t.Trim().Length == 0);

        public BuyingAddress Address() =>
            new(line1.Text, postal.Text, city.Text, country.Text.Trim().ToUpperInvariant(), Optional(name.Text), Optional(line2.Text), Optional(region.Text));
    }
}
