using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Home;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// The jobs' gallery in the sidebar, as the iPad's <c>HomeSplitView</c>: under Your tafs, tafs cloud's "Explore jobs" row
/// (with or without tafs, and for anyone, since browsing creates nothing), then, with tafs, the strip of a few jobs the
/// account doesn't run yet under its title, and "See all jobs". Read with Home's list from <c>GET /v1/recipes/gallery</c>.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The gallery as last read; none, no rows.</summary>
    Gallery? gallery;

    bool galleryFollowsTheme;

    /// <summary>The gallery asked for on the command line, opened once it's read.</summary>
    string? galleryAsked;

    /// <summary>A gallery row: Explore jobs and See all jobs open it to browse; a strip job opens it on that job's sheet.</summary>
    sealed record GalleryRow(string? Job);

    /// <summary>The gallery, with each read of Home's list; one that lands after another session began is dropped.</summary>
    async Task ReadGalleryAsync(Func<string, Task<CloudRead>> read, int reading)
    {
        var answer = (await read(Gallery.Path)).Answer;
        if (reading != sessions) return;
        // A read that fails keeps what was shown.
        if (answer is { } json && Gallery.Read(json) is { } read2) gallery = read2;
        ShowGalleryRows();
        // Coach's empty conversation lists the same jobs, for someone who may use Coach.
        CoachMode.Recipes = gallery;
        // For a screenshot (--page gallery, gallery-job): opened once it's read, on its first strip job's sheet for the second.
        if (galleryAsked is { } asked && gallery is { } g)
        {
            galleryAsked = null;
            if (asked == "new-taf") OnNewTaf(this, new RoutedEventArgs());
            else OpenGallery(new GalleryRow(asked == "gallery-job" ? g.Recipes.FirstOrDefault()?.Id : null));
        }
    }

    /// <summary>The gallery's rows, drawn again after Your tafs: none without a gallery or tafs cloud's words.</summary>
    void ShowGalleryRows()
    {
        // The strip's colours are the window's theme's: drawn again when it changes.
        if (!galleryFollowsTheme)
        {
            galleryFollowsTheme = true;
            Root.ActualThemeChanged += (_, _) => ShowGalleryRows();
        }
        foreach (var old in Nav.MenuItems.OfType<FrameworkElement>().Where(i => i.Tag is GalleryRow).ToList()) Nav.MenuItems.Remove(old);
        if (gallery is not { } g) return;
        if (g.Explore is { } explore)
        {
            var row = Item(explore, new GalleryRow(null), "");
            AutomationProperties.SetAutomationId(row, "home.explore");
            Nav.MenuItems.Add(row);
        }
        // A few jobs the account doesn't run yet, where tafs cloud shows them, once there are tafs.
        if (home is not { Tafs.Count: > 0 } || g.StripRecipes.Count == 0) return;
        if (g.StripTitle.Trim().Length > 0)
            Nav.MenuItems.Add(new NavigationViewItemHeader
            {
                Content = g.StripTitle, Tag = new GalleryRow(null), IsHitTestVisible = false,
                Style = (Style)Application.Current.Resources["TafsSidebarHeader"],
            });
        foreach (var job in g.StripRecipes)
        {
            var line = new Grid { ColumnSpacing = 10 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.Children.Add(new Border
            {
                Height = 28, CornerRadius = new CornerRadius(2),
                Background = g.CategoryOf(job)?.Color is { } t
                    ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, (byte)((Root.ActualTheme == ElementTheme.Dark ? t.Dark : t.Light) >> 16),
                        (byte)((Root.ActualTheme == ElementTheme.Dark ? t.Dark : t.Light) >> 8), (byte)(Root.ActualTheme == ElementTheme.Dark ? t.Dark : t.Light)))
                    : ChatViews.ThemeBrush(Root.ActualTheme, "TafsLine"),
            });
            var words = new TextBlock { Text = job.Lead, FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxLines = 2, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(words, 1);
            line.Children.Add(words);
            var row = new NavigationViewItem
            {
                Content = line, Tag = new GalleryRow(job.Id), Style = (Style)Application.Current.Resources["TafsSidebarItem"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetName(row, job.Lead);
            Nav.MenuItems.Add(row);
        }
        if (g.SeeAll is { } all)
        {
            var row = Item(all, new GalleryRow(null), null);
            AutomationProperties.SetAutomationId(row, "home.recipe-strip.all");
            Nav.MenuItems.Add(row);
        }
    }

    NavigationViewItem Item(string words, GalleryRow tag, string? glyph)
    {
        var row = new NavigationViewItem { Content = words, Tag = tag, Style = (Style)Application.Current.Resources["TafsSidebarItem"] };
        if (glyph is not null) row.Icon = new FontIcon { Glyph = glyph, Style = (Style)Application.Current.Resources["TafsSidebarIcon"] };
        AutomationProperties.SetName(row, words);
        return row;
    }

    /// <summary>Home's recipes, as tafs cloud listed them for no taf; none when it doesn't (a taf, suggestions off, or no read).</summary>
    Gallery? homeRecipes;

    /// <summary>tafs cloud's line for a Home with no taf (<c>home.words</c>); none until read, or when it sent none.</summary>
    string? homeWords;

    /// <summary>A screenshot of the first Home (<c>--page first-home</c>): its lines whatever the account holds.</summary>
    bool firstHomeShot;

    /// <summary>
    /// The first Home (the iPad's HomeView, docs/onboarding.md): with no taf and no recipes listed, for someone who may use
    /// Coach, tafs cloud's line (else the app's), Ask Coach and How tafs works. Never over the sample.
    /// </summary>
    (string Title, string? Lead)? FirstHomeLines() =>
        firstHomeShot ? Tafs.Core.SignIn.Onboarding.FirstHomeLines(App.Words, null) :
        !sample && home is { Tafs.Count: 0 } && HomeRecipesOpening() is null
            && Tafs.Core.SignIn.Onboarding.ShowsFirstHome(mayUseCoach: CoachMode.Answer is not null)
            ? Tafs.Core.SignIn.Onboarding.FirstHomeLines(App.Words, homeWords)
            : null;

    /// <summary>Home's recipes, read with Home's list while there's no taf, as the iPad's <c>recipes()</c>.</summary>
    async Task ReadHomeRecipesAsync(Func<string, Task<CloudRead>> read, int reading)
    {
        if (home is not { Tafs.Count: 0 })
        {
            homeRecipes = null;
            return;
        }
        var answer = (await read(Gallery.HomePath)).Answer;
        if (reading != sessions) return;
        var got = answer is { } json ? Gallery.ReadForHome(json) : null;
        homeRecipes = got is { Lists: true } listed ? listed.Jobs : null;
        // tafs cloud's own empty line, kept whether or not it lists recipes: the first Home says it.
        homeWords = got?.Jobs.Words.Title is { Length: > 0 } said ? said : null;
        if (Pages.Content is OverviewPage overview)
        {
            overview.ShowRecipes(HomeRecipesOpening());
            overview.ShowFirstHome(FirstHomeLines());
        }
    }

    /// <summary>
    /// Home's recipes as the Overview draws them: a job's sheet hands it to Coach in a new conversation, and "Say it in your own
    /// words" opens Coach with an empty box, both for someone who may use Coach (the iPad's <c>mayUseCoach</c>).
    /// </summary>
    GalleryOpening? HomeRecipesOpening() =>
        homeRecipes is { } g && home is { Tafs.Count: 0 }
            ? new GalleryOpening(g, Browse: false, Hand: CoachMode.Answer is not null ? job => CoachMode.Write(job.Say, newConversation: true) : null,
                Logos: HomeList.Api, OwnWords: CoachMode.Answer is not null ? () => CoachMode.Write("", newConversation: true) : null, OnHome: true,
                FirstTaf: CoachMode.Answer is not null ? first => CoachMode.Write(first.Say, newConversation: true) : null)
            : null;

    /// <summary>Start a new taf, as the iPad's <c>canStartTafs</c>: for someone who may use Coach, never over the sample.</summary>
    void ShowNewTaf()
    {
        NewTafText.Text = App.Words.Get("home.start_new_taf");
        NewTaf.Visibility = !sample && CoachMode.Answer is not null ? Visibility.Visible : Visibility.Collapsed;
        // Home's recipes hand jobs to Coach only for someone who may use it: drawn again once that's known.
        if (Pages.Content is OverviewPage overview)
        {
            overview.ShowRecipes(HomeRecipesOpening());
            overview.ShowFirstHome(FirstHomeLines());
        }
    }

    /// <summary>
    /// Start a new taf, as the iPad's <c>startNewTaf</c>: every ready-made job where tafs cloud sends the gallery, with "Say it
    /// in your own words" first; without one, Coach in a new conversation, its box empty.
    /// </summary>
    void OnNewTaf(object sender, RoutedEventArgs e)
    {
        if (gallery is { } g)
            Pages.Navigate(typeof(GalleryPage), new GalleryOpening(g, Browse: false,
                Hand: CoachMode.Answer is not null ? job => CoachMode.Write(job.Say, newConversation: true) : null, Logos: HomeList.Api,
                // "Say it in your own words" only for someone who may use Coach, as the iPad's canHand.
                OwnWords: CoachMode.Answer is not null ? () => CoachMode.Write("", newConversation: true) : null));
        else CoachMode.Write("", newConversation: true);
    }

    /// <summary>
    /// The gallery, to browse, as the iPad's sheet from Explore jobs: a job's "Try it with Coach", for someone who may use
    /// Coach, starts a new conversation with the job's words in the box, as the iPad's <c>handRecipeToCoach</c>; nothing is
    /// sent. A strip job opens on its own sheet.
    /// </summary>
    /// <summary>
    /// Explore jobs, as the iPad's RecipeGallerySheet: a sheet over the window, Close and its title on top, the screen beneath
    /// kept as it was. Try it with Coach closes it and opens Coach with the job's words.
    /// </summary>
    void OpenGallery(GalleryRow row)
    {
        if (gallery is not { } g) return;
        SheetFrame.Navigate(typeof(GalleryPage), new GalleryOpening(g, Browse: true,
            Hand: CoachMode.Answer is not null ? job => { CloseSheet(); CoachMode.Write(job.Say, newConversation: true); } : null, Open: row.Job,
            Logos: HomeList.Api, InSheet: true));
        SheetTitle.Text = g.Title(true);
        SheetClose.Content = App.Words.Get("common.close");
        Sheet.Visibility = Visibility.Visible;
        // The screen behind takes no click while the sheet is over it; Tab cycles inside the sheet (TabFocusNavigation),
        // which takes focus on Close.
        Nav.IsHitTestVisible = false;
        if (SheetClose.KeyboardAccelerators.Count == 0)
            SheetClose.KeyboardAccelerators.Add(new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape });
        DispatcherQueue.TryEnqueue(() => SheetClose.Focus(FocusState.Programmatic));
    }

    void CloseSheet()
    {
        Sheet.Visibility = Visibility.Collapsed;
        Nav.IsHitTestVisible = true;
        SheetFrame.Content = null;
    }

    void OnSheetClose(object sender, RoutedEventArgs e) => CloseSheet();

    /// <summary>A click on the dimmed window around the sheet closes it, as a tap outside the iPad's.</summary>
    void OnSheetDim(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) => CloseSheet();
}
