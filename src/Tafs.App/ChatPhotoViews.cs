using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Tafs.Core.Coach;
using Tafs.Core.Files;
using Tafs.Core.Taf;
using Windows.Storage.Streams;

namespace Tafs.App;

/// <summary>Where a chat's photos are read from, and every photo of the conversation on screen, for the arrows.</summary>
sealed record PhotoChat(string Taf, Func<string, Task<CloudRead>> Read, Func<IReadOnlyList<SentPhoto>> All);

/// <summary>
/// A chat's photos as pictures: one alone at a modest width, several two across and all the same size, each with its name
/// under it. A click opens it large (<see cref="PhotoViewer"/>); Share and Download are on it under the pointer or the keyboard,
/// and in its menu.
/// </summary>
static class ChatPhotoViews
{
    const double Alone = 240, Side = 168;

    static readonly PhotoShelf shelf = new();
    // The latest pictures as drawn, kept so a chat that redraws doesn't blink.
    static readonly Recent<(string Taf, string File), BitmapImage> small = new(80, _ => 1);

    // Which session's chats are drawn: a picture still being decoded when it ends isn't kept for the next.
    static int session;

    /// <summary>Another session: nothing the last one read stays, and what it had open closes.</summary>
    public static void Forget()
    {
        session++;
        PhotoViewer.CloseOpen();
        shelf.Clear();
        small.Clear();
    }

    public static Task<(byte[]? Bytes, string? Why)> BytesAsync(PhotoChat chat, ChatFile file, bool asked = true) =>
        shelf.GetAsync(chat.Taf, file, () => AttachTray.ReadAsync(chat.Taf, file, chat.Read), asked);

    public static Grid Pictures(IReadOnlyList<ChatFile> photos, PhotoChat chat, Func<string, Brush> brush)
    {
        var across = ChatPhotos.Across(photos.Count);
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        for (var c = 0; c < across; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (var r = 0; r < (photos.Count + across - 1) / across; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < photos.Count; i++)
        {
            var cell = Cell(photos[i], chat, brush, across == 1 ? Alone : Side);
            Grid.SetColumn(cell, i % across);
            Grid.SetRow(cell, i / across);
            grid.Children.Add(cell);
        }
        return grid;
    }

    static StackPanel Cell(ChatFile file, PhotoChat chat, Func<string, Brush> brush, double width)
    {
        var w = App.Words;
        // Its place is kept while it's read, so the chat never jumps.
        // Painted on a rounded border: an Image's own corners stay square, whatever holds it.
        var paint = new ImageBrush { Stretch = Stretch.UniformToFill };
        var image = new Border { CornerRadius = new CornerRadius(12), Width = width, Height = width * 3 / 4, Background = paint };
        var picture = new Button { Content = image, Width = width, Height = width * 3 / 4, CornerRadius = new CornerRadius(12), Background = brush("TafsPanel"),
            Style = (Style)Application.Current.Resources["TafsBox"] };
        AutomationProperties.SetName(picture, w.Get("chat.file.open", ("name", file.Name)));
        AutomationProperties.SetAutomationId(picture, "chat.photo");
        void Open() => PhotoViewer.Show(picture.XamlRoot, picture.ActualTheme, chat, file);
        picture.Click += (_, _) => Open();

        var why = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = width, Foreground = brush("TafsNo"), Visibility = Visibility.Collapsed };
        void Say(string? words) => (why.Text, why.Visibility) = (words ?? "", words is null ? Visibility.Collapsed : Visibility.Visible);
        async Task ShareAsync() => Say(await PhotoActions.ShareAsync(chat, file));
        async Task SaveAsync() => Say(await PhotoActions.SaveAsync(chat, file));

        var share = PhotoActions.Tool("\uE72D", w.Get("files.share"), 28);
        share.Click += (_, _) => _ = ShareAsync();
        var save = PhotoActions.Tool("\uE896", w.Get("files.download"), 28);
        save.Click += (_, _) => _ = SaveAsync();
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(6), Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Children = { share, save } };
        var over = new Grid { Width = width, Height = width * 3 / 4, Children = { picture, tools } };
        // Under the pointer, or once the keyboard is on the picture or on them: never hidden from either.
        bool pointer = false, keyboard = false;
        // Not seen, not pressed: a finger on that corner opens the photo.
        void Shown() => (tools.Opacity, tools.IsHitTestVisible) = pointer || keyboard ? (1, true) : (0, false);
        Shown();
        over.PointerEntered += (_, _) => { pointer = true; Shown(); };
        over.PointerExited += (_, _) => { pointer = false; Shown(); };
        over.GotFocus += (_, _) => { keyboard = true; Shown(); };
        over.LostFocus += (_, _) => { keyboard = false; Shown(); };

        // A right click, the menu key or a long press: the same, without opening it.
        var menu = new MenuFlyout();
        MenuFlyoutItem Item(string words, Action act)
        {
            var item = new MenuFlyoutItem { Text = words };
            item.Click += (_, _) => act();
            return item;
        }
        menu.Items.Add(Item(w.Get("files.share"), () => _ = ShareAsync()));
        menu.Items.Add(Item(w.Get("files.download"), () => _ = SaveAsync()));
        menu.Items.Add(Item(w.Get("common.open"), Open));
        over.ContextFlyout = menu;

        var name = new TextBlock { Text = App.Drawn(file.Name), TextReadingOrder = App.ReadingOrder(file.Name), FontSize = 12, MaxLines = 1, MaxWidth = width,
            TextTrimming = TextTrimming.CharacterEllipsis, Foreground = brush("TafsSoft") };
        _ = DrawAsync();
        return new StackPanel { Spacing = 4, Children = { over, name, why } };

        async Task DrawAsync()
        {
            var (key, mine) = ((chat.Taf, file.Id), session);
            if (small.TryGet(key, out var drawn)) { paint.ImageSource = drawn; return; }
            var (bytes, _) = await BytesAsync(chat, file, asked: false);
            // Not read, and nobody asked for it: a photo's mark in its place, nothing said. A click opens it, which reads it again and says why.
            if (bytes is null || await PictureAsync(bytes, width * 2, width * 2) is not { } made)
            {
                picture.Content = new FontIcon { Glyph = "\uEB9F", FontSize = 28, Foreground = brush("TafsSoft") };
                return;
            }
            if (mine != session) return;
            small.Keep(key, made);
            paint.ImageSource = made;
        }
    }

    /// <summary>A picture decoded at the size it's drawn, read from its header first, so a large one never takes its full size in memory.</summary>
    public static async Task<BitmapImage?> PictureAsync(byte[] bytes, double boxWidth, double boxHeight)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            var header = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            if (!PictureSize.Fits(header.PixelWidth, header.PixelHeight)) return null;
            var decode = PictureSize.DecodeWidth(header.OrientedPixelWidth, header.OrientedPixelHeight, (int)boxWidth, (int)boxHeight);
            stream.Seek(0);
            var bitmap = new BitmapImage();
            if (decode > 0) bitmap.DecodePixelWidth = decode;
            await bitmap.SetSourceAsync(stream);
            return bitmap;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException) { return null; }
    }
}

/// <summary>Share and Download of a photo, from the chat or opened: each says why when it didn't go, in the app's words.</summary>
static class PhotoActions
{
    /// <summary>A dark round-cornered button over a picture, named for Narrator and in its tip.</summary>
    public static Button Tool(string glyph, string name, double size)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = size * 0.45, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
            Width = size, Height = size, CornerRadius = new CornerRadius(8), Style = (Style)Application.Current.Resources["TafsBox"],
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xD9, 0x28, 0x28, 0x2C)),
        };
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
        return button;
    }

    /// <summary>The photo itself in Windows' share window, never a link to it.</summary>
    public static async Task<string?> ShareAsync(PhotoChat chat, ChatFile file)
    {
        var (bytes, why) = await ChatPhotoViews.BytesAsync(chat, file);
        if (bytes is null) return why;
        if (await AttachTray.KeepAsync(file, bytes) is not { } path) return AttachTray.NotOpened(file);
        ShareFiles.Show([path], file.Name);
        return null;
    }

    /// <summary>The photo saved where the person picks, as a file of Files is.</summary>
    public static async Task<string?> SaveAsync(PhotoChat chat, ChatFile file)
    {
        var (bytes, why) = await ChatPhotoViews.BytesAsync(chat, file);
        if (bytes is null) return why;
        var name = Attachments.SafeName(file.Name);
        var ext = Path.GetExtension(name);
        var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(name) };
        picker.FileTypeChoices.Add(App.Words.Get("attachment.photo"), [ext.Length > 0 ? ext : ".jpg"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, App.WindowHandle);
        if (await picker.PickSaveFileAsync() is not { } target) return null;
        try { await SavedFile.WriteAsync(target.Path, bytes); return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }
}
