using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Coach;
using Windows.System;

namespace Tafs.App;

/// <summary>
/// A photo opened over the window, the app blurred behind it: Zoom, Download, Share and Close always at the top right, its name
/// and when it was sent under it, and arrows through the conversation's photos. A click outside or Escape closes it, as Close does.
/// </summary>
sealed class PhotoViewer
{
    static PhotoViewer? open;

    readonly Popup popup;
    readonly XamlRoot root;
    readonly PhotoChat? chat;
    // One picked and not sent yet: its own bytes, and no conversation around it.
    readonly byte[]? unsent;
    readonly UIElement? before;
    readonly Grid layer = new() { TabFocusNavigation = KeyboardNavigationMode.Cycle };
    readonly Image image = new() { Stretch = Stretch.Uniform };
    readonly ScrollViewer scroll;
    readonly TextBlock line = new() { FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) };
    readonly Button zoomButton, previous, next, close;
    PhotoZoom zoom = PhotoZoom.Fit;
    ChatFile file;

    /// <summary>A photo in the tray, before it's sent: the same, with Remove in place of Download and Share.</summary>
    public static void Show(XamlRoot? root, ElementTheme theme, string name, byte[] picture, Action remove)
    {
        if (root is null) return;
        CloseOpen();
        _ = new PhotoViewer(root, theme, null, new ChatFile("", "image", "image/jpeg", name, picture.Length), picture, remove);
    }

    public static void Show(XamlRoot? root, ElementTheme theme, PhotoChat chat, ChatFile file)
    {
        if (root is null) return;
        CloseOpen();
        _ = new PhotoViewer(root, theme, chat, file);
    }

    public static void CloseOpen() => open?.Close();

    PhotoViewer(XamlRoot root, ElementTheme theme, PhotoChat? chat, ChatFile file, byte[]? unsent = null, Action? remove = null)
    {
        (this.root, this.chat, this.file, this.unsent) = (root, chat, file, unsent);
        before = FocusManager.GetFocusedElement(root) as UIElement;
        var w = App.Words;
        layer.RequestedTheme = theme;
        layer.FlowDirection = App.Direction;
        layer.Background = new AcrylicBrush { TintColor = Windows.UI.Color.FromArgb(0xFF, 0x16, 0x16, 0x18), TintOpacity = 0.6, FallbackColor = Windows.UI.Color.FromArgb(0xE6, 0x16, 0x16, 0x18) };
        // Outside the picture alone: a tap on a button or an arrow comes up to here too.
        layer.Tapped += (_, e) => { if (ReferenceEquals(e.OriginalSource, layer)) Close(); };

        scroll = new ScrollViewer { Content = image, ZoomMode = ZoomMode.Enabled, MinZoomFactor = 0.1f, MaxZoomFactor = 8, HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(64, 64, 64, 72) };

        zoomButton = PhotoActions.Tool("", w.Get("attachment.zoom"), 34);
        zoomButton.Width = double.NaN;
        zoomButton.Padding = new Thickness(12, 0, 12, 0);
        var choices = new MenuFlyout();
        foreach (var (of, words) in new[] { (PhotoZoom.Fit, w.Get("attachment.zoom_fit")), (PhotoZoom.Actual, w.Get("attachment.zoom_actual")), (PhotoZoom.Double, "200%") })
        {
            var choice = new MenuFlyoutItem { Text = words };
            choice.Click += (_, _) => { zoom = of; Zoomed(); };
            choices.Items.Add(choice);
        }
        zoomButton.Flyout = choices;
        close = PhotoActions.Tool("\uE711", w.Get("common.close"), 34);
        close.Click += (_, _) => Close();
        AutomationProperties.SetAutomationId(zoomButton, "photo.zoom");
        AutomationProperties.SetAutomationId(close, "photo.close");
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top, Children = { zoomButton } };
        void Tool(string glyph, string named, string id, Func<Task> act)
        {
            var button = PhotoActions.Tool(glyph, named, 34);
            AutomationProperties.SetAutomationId(button, id);
            button.Click += (_, _) => _ = act();
            tools.Children.Add(button);
        }
        if (chat is not null)
        {
            Tool("\uE896", w.Get("files.download"), "photo.download", async () => { if (await PhotoActions.SaveAsync(chat, this.file) is { } why) line.Text = why; });
            Tool("\uE72D", w.Get("files.share"), "photo.share", async () => { if (await PhotoActions.ShareAsync(chat, this.file) is { } why) line.Text = why; });
        }
        if (remove is not null)
            Tool("\uE74D", w.Get("chat.file.remove", ("name", file.Name)), "photo.remove", () => { Close(); remove(); return Task.CompletedTask; });
        tools.Children.Add(close);

        previous = Arrow(new FontIcon { Glyph = "\uE76B", MirroredWhenRightToLeft = true }, "attachment.previous_photo", HorizontalAlignment.Left, -1);
        next = Arrow(new FontIcon { Glyph = "\uE76C", MirroredWhenRightToLeft = true }, "attachment.next_photo", HorizontalAlignment.Right, 1);
        line.VerticalAlignment = VerticalAlignment.Bottom;
        line.Margin = new Thickness(24);
        AutomationProperties.SetLiveSetting(line, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        foreach (var view in new UIElement[] { scroll, line, previous, next, tools }) layer.Children.Add(view);
        layer.KeyDown += OnKey;

        popup = new Popup { XamlRoot = root, Child = layer };
        root.Changed += OnRoot;
        Sized();
        popup.IsOpen = true;
        close.Loaded += (_, _) => close.Focus(FocusState.Programmatic);
        // Said before it draws: a photo already read is drawn at once, and asks whether it's still the one open.
        open = this;
        _ = DrawAsync();
    }

    Button Arrow(FontIcon icon, string name, HorizontalAlignment side, int step)
    {
        var arrow = PhotoActions.Tool("", App.Words.Get(name), 40);
        (icon.FontSize, icon.Foreground, arrow.Content) = (18, new SolidColorBrush(Microsoft.UI.Colors.White), icon);
        arrow.CornerRadius = new CornerRadius(20);
        arrow.HorizontalAlignment = side;
        arrow.VerticalAlignment = VerticalAlignment.Center;
        arrow.Margin = new Thickness(14, 0, 14, 0);
        arrow.Click += (_, _) => Go(step);
        return arrow;
    }

    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        // The arrow keys follow the page's direction, as the buttons do; scrolled in, they move the picture.
        var forward = App.Direction == FlowDirection.RightToLeft ? VirtualKey.Left : VirtualKey.Right;
        if (e.Key == VirtualKey.Escape) Close();
        else if (e.Key is VirtualKey.Left or VirtualKey.Right && zoom == PhotoZoom.Fit) Go(e.Key == forward ? 1 : -1);
        else return;
        e.Handled = true;
    }

    void OnRoot(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        Sized();
        Zoomed();
    }

    void Sized() => (layer.Width, layer.Height) = (root.Size.Width, root.Size.Height);

    void Go(int step)
    {
        if (chat is null || ChatPhotos.Beside(chat.All(), file.Id, step) is not { } other) return;
        (file, zoom) = (other.File, PhotoZoom.Fit);
        _ = DrawAsync();
    }

    async Task DrawAsync()
    {
        var (w, of, all) = (App.Words, file, chat?.All() ?? []);
        var sent = all.FirstOrDefault(p => p.File.Id == of.Id);
        var name = App.Drawn(of.Name);
        line.Text = sent is null ? name : name + " · " + ChatPhotos.SentLine(w, sent.At, DateTimeOffset.Now, ChatViews.Zone, ChatViews.TwentyFour);
        AutomationProperties.SetName(image, of.Name);
        previous.Visibility = ChatPhotos.Beside(all, of.Id, -1) is null ? Visibility.Collapsed : Visibility.Visible;
        next.Visibility = ChatPhotos.Beside(all, of.Id, 1) is null ? Visibility.Collapsed : Visibility.Visible;
        image.Source = null;
        var (bytes, why) = chat is null ? (unsent, null) : await ChatPhotoViews.BytesAsync(chat, of);
        if (open != this || file != of) return;
        if (bytes is null) { line.Text = why ?? w.Get("chat.file.could_not_open"); return; }
        // At its own size: tafs keeps a photo's long edge at 2,576 at most.
        var made = await ChatPhotoViews.PictureAsync(bytes, FilePrep.LongEdge, FilePrep.LongEdge);
        if (open != this || file != of) return;
        if (made is null) { line.Text = w.Get("attachment.photo_could_not_read"); return; }
        image.Source = made;
        Zoomed();
    }

    /// <summary>The picture at the zoom chosen: whole in the window and never past its own size, at its own size, or twice that.</summary>
    void Zoomed()
    {
        zoomButton.Content = new TextBlock { Text = (zoom switch { PhotoZoom.Fit => App.Words.Get("attachment.zoom_fit"), PhotoZoom.Actual => App.Words.Get("attachment.zoom_actual"),
            _ => "200%" }) + " ▾", FontSize = 13, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) };
        if (image.Source is not Microsoft.UI.Xaml.Media.Imaging.BitmapImage { PixelWidth: > 0 } picture) return;
        // Its own size is a pixel of it for a pixel of the screen.
        var (width, height) = (picture.PixelWidth / root.RasterizationScale, picture.PixelHeight / root.RasterizationScale);
        var fit = Math.Min(1, Math.Min(Math.Max(1, layer.Width - 128) / width, Math.Max(1, layer.Height - 136) / height));
        var by = zoom switch { PhotoZoom.Fit => fit, PhotoZoom.Actual => 1, _ => 2 };
        (image.Width, image.Height) = (width * by, height * by);
        scroll.ChangeView(0, 0, 1, disableAnimation: true);
    }

    void Close()
    {
        if (open != this) return;
        open = null;
        root.Changed -= OnRoot;
        popup.IsOpen = false;
        // Back to the picture it was opened from.
        (before as Control)?.Focus(FocusState.Programmatic);
    }
}
