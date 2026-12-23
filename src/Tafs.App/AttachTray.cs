using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Tafs.App;

/// <summary>
/// The files picked for the next message, in a taf's chat or Coach mode (P5, docs/attachments.md), as the
/// iPad's <c>AttachViews</c>: the paperclip picks up to five; each is made ready on this PC (an image redrawn as a JPEG on
/// white, its long edge at most 2,576, so only its pixels go), declared to tafs cloud, and its bytes go straight to storage
/// with no session. The tray shows each going up, ready, or why not, with Remove.
/// </summary>
sealed class AttachTray(StackPanel tray, Button paperclip, Func<FrameworkElement> owner, Action changed)
{
    PickedFiles files = new();

    /// <summary>The files of the conversation on screen: what a send or a pick holds from its start.</summary>
    public PickedFiles Files => files.Now;

    /// <summary>Another conversation's files, in place of the ones on screen, which it keeps.</summary>
    public void Show(PickedFiles of)
    {
        Leave();
        files = of;
        files.Changed += Show;
        Show();
    }

    /// <summary>The page went: its files are the conversation's, and what becomes of them is drawn where it's opened next.</summary>
    public void Leave() => files.Changed -= Show;

    /// <summary>
    /// The paperclip, as the iPad's <c>AttachButton</c>: with a camera on this PC, a menu of Take photo and Choose file; with none,
    /// the file picker at once, as before (Take photo only where a camera is, as the iPad's <c>isSourceTypeAvailable(.camera)</c>).
    /// </summary>
    public async Task PickAsync(string taf, Func<string, byte[], Task<CloudRead>> send)
    {
        // The conversation it was opened from, whichever is on screen once a file is picked.
        var held = Files;
        if (held.Room == 0) return;
        if (!await HasCameraAsync())
        {
            await ChooseAsync(held, taf, send);
            return;
        }
        var w = App.Words;
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.TopEdgeAlignedLeft };
        var take = new MenuFlyoutItem { Text = w.Get("chat.file.take_photo"), Icon = new FontIcon { Glyph = "" } };
        AutomationProperties.SetAutomationId(take, "attach.take-photo");
        take.Click += (_, _) => _ = TakeAsync(held, taf, send);
        var choose = new MenuFlyoutItem { Text = w.Get("chat.file.choose_file"), Icon = new FontIcon { Glyph = "" } };
        AutomationProperties.SetAutomationId(choose, "attach.choose-file");
        choose.Click += (_, _) => _ = ChooseAsync(held, taf, send);
        menu.Items.Add(take);
        menu.Items.Add(choose);
        menu.ShowAt(paperclip);
    }

    /// <summary>Whether this PC has a camera now (one can be plugged in or out between two clicks): Windows' video capture devices.</summary>
    static async Task<bool> HasCameraAsync()
    {
        try
        {
            var cameras = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Enumeration.DeviceClass.VideoCapture);
            return cameras.Count > 0;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Take photo, as the iPad's <c>CameraPicker</c>: Windows' own camera dialog (<c>CameraCaptureUI</c>, with Windows' own
    /// permission prompt), one photo, then the same way as a picked image: redrawn as a JPEG on white, its pixels only, named
    /// "Photo.jpg". Closed, or refused by Windows' camera setting, nothing is added.
    /// </summary>
    async Task TakeAsync(PickedFiles held, string taf, Func<string, byte[], Task<CloudRead>> send)
    {
        if (held.Room == 0) return;
        Windows.Storage.StorageFile? photo;
        try
        {
            var camera = new Microsoft.Windows.Media.Capture.CameraCaptureUI(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(App.WindowHandle));
            camera.PhotoSettings.Format = Microsoft.Windows.Media.Capture.CameraCaptureUIPhotoFormat.Jpeg;
            camera.PhotoSettings.AllowCropping = false;
            photo = await camera.CaptureFileAsync(Microsoft.Windows.Media.Capture.CameraCaptureUIMode.Photo);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { photo = null; }
        if (photo is null) return;
        try
        {
            // Signed out, or filled, while the camera was open: the photo isn't added.
            if (held.Room == 0) return;
            var w = App.Words;
            var added = held.Add(w.Get("attachment.photo"));
            Show();
            await AttachAsync(held, added, photo, taf, send, named: w.Get("attachment.photo"));
        }
        finally
        {
            // Windows' copy of the photo is a temporary file: gone on every path once it's taken, added or not.
            try { await photo.DeleteAsync(Windows.Storage.StorageDeleteOption.PermanentDelete); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        }
    }

    /// <summary>Choose file: up to five a message, each declared for <paramref name="taf"/> and sent up as it's picked.</summary>
    async Task ChooseAsync(PickedFiles held, string taf, Func<string, byte[], Task<CloudRead>> send)
    {
        if (held.Room == 0) return;
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, App.WindowHandle);
        foreach (var ext in FilePrep.ByExtension.Keys) picker.FileTypeFilter.Add(ext);
        var picked = await picker.PickMultipleFilesAsync();
        foreach (var file in picked.Take(held.Room))
        {
            var added = held.Add(file.Name);
            Show();
            _ = AttachAsync(held, added, file, taf, send);
        }
    }

    async Task AttachAsync(PickedFiles held, PickedFile added, Windows.Storage.StorageFile file, string taf, Func<string, byte[], Task<CloudRead>> send, string? named = null)
    {
        var w = App.Words;
        try
        {
            var (name, mediaType, bytes) = await PrepareAsync(file, named);
            added.Name = name;
            if (FilePrep.Problem(w, name, bytes.Length, mediaType) is { } problem) { added.Why = problem; return; }
            if (mediaType!.StartsWith("image/", StringComparison.Ordinal)) added.Picture = bytes;
            added.Up = async () =>
            {
                var declared = await send(Attachments.Path(taf), Attachments.DeclareBody(mediaType!, name, bytes.Length, FilePrep.Sha256(bytes)));
                if (declared.Answer is not { } a || Attachments.Declared(a) is not { } d)
                    return (null, w.Get("chat.file.not_uploaded", ("why", declared.Why ?? w.Get("error.ours"))));
                return await KiffHttp.UploadAsync(d.Upload, bytes) ? (d.File, null)
                    : (null, w.Get("chat.file.not_uploaded", ("why", w.Get("error.file_not_uploaded"))));
            };
            await held.SendUpAsync(added);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            added.Why = w.Get("chat.file.unreadable");
        }
        finally
        {
            Show();
            held.Tell();
        }
    }

    /// <summary>
    /// A picked file as it goes: an image redrawn as a JPEG (its long edge at most 2,576, on white, its pixels only, by a new
    /// encoder, named .jpg); anything else as it is, by its kind. A kind tafs doesn't take has no media type, and says why.
    /// <paramref name="named"/>, a photo just taken: its name ("Photo"), not the camera's file's.
    /// </summary>
    static async Task<(string Name, string? MediaType, byte[] Bytes)> PrepareAsync(Windows.Storage.StorageFile file, string? named = null)
    {
        if (!FilePrep.IsImage(file.Name))
        {
            var buffer = await Windows.Storage.FileIO.ReadBufferAsync(file);
            return (file.Name, FilePrep.MediaType(file.Name), buffer.ToArray());
        }
        using var stream = await file.OpenReadAsync();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var (width, height) = FilePrep.Scaled(decoder.OrientedPixelWidth, decoder.OrientedPixelHeight);
        var transform = new BitmapTransform { ScaledWidth = width, ScaledHeight = height, InterpolationMode = BitmapInterpolationMode.Fant };
        var pixels = (await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb)).DetachPixelData();
        // On white: premultiplied, so each channel plus white times what's transparent; then opaque.
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var clear = 255 - pixels[i + 3];
            pixels[i] = (byte)Math.Min(255, pixels[i] + clear);
            pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] + clear);
            pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] + clear);
            pixels[i + 3] = 255;
        }
        using var output = new InMemoryRandomAccessStream();
        var options = new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue(0.85, Windows.Foundation.PropertyType.Single) };
        // A new encoder, never one transcoding the original: no location, no camera, no other metadata goes.
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output, options);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, width, height, 96, 96, pixels);
        await encoder.FlushAsync();
        var bytes = new byte[output.Size];
        using (var reader = new DataReader(output.GetInputStreamAt(0)))
        {
            await reader.LoadAsync((uint)output.Size);
            reader.ReadBytes(bytes);
        }
        return (FilePrep.JpegName(App.Words, named ?? file.Name), "image/jpeg", bytes);
    }

    /// <summary>The tray: each file with its mark, its name, where it stands (Uploading, Ready, or why in red) and Remove.</summary>
    public void Show()
    {
        var w = App.Words;
        var theme = owner().ActualTheme;
        tray.Children.Clear();
        tray.Visibility = Files.All.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        paperclip.IsEnabled = Files.Room > 0;
        AutomationProperties.SetName(paperclip, w.Get("chat.file.attach"));
        foreach (var f in Files.All)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new FontIcon { Glyph = FilePrep.IsImage(f.Name) ? "" : "", FontSize = 16, VerticalAlignment = VerticalAlignment.Center,
                Foreground = ChatViews.ThemeBrush(theme, "TafsSoft") });
            var words = new StackPanel { Spacing = 1, MaxWidth = 220 };
            words.Children.Add(new TextBlock { Text = App.Drawn(f.Name), TextReadingOrder = App.ReadingOrder(f.Name), FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = ChatViews.ThemeBrush(theme, "TafsInk") });
            words.Children.Add(new TextBlock
            {
                Text = f.Why ?? w.Get(f.Uploading ? "chat.file.uploading" : "chat.file.ready"), FontSize = 12, TextWrapping = TextWrapping.Wrap,
                Foreground = ChatViews.ThemeBrush(theme, f.Why is not null ? "TafsNo" : "TafsDim"),
            });
            row.Children.Add(words);
            // A photo opens before it's sent: the one that goes, as it goes.
            if (f.Picture is { } picture)
            {
                row.Children.Clear();
                var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                var small = new Microsoft.UI.Xaml.Media.ImageBrush { Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill };
                face.Children.Add(new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(8), Background = small });
                face.Children.Add(words);
                var look = new Button { Content = face, Style = (Style)Application.Current.Resources["TafsBox"], CornerRadius = new CornerRadius(8) };
                AutomationProperties.SetName(look, w.Get("chat.file.open", ("name", f.Name)));
                AutomationProperties.SetAutomationId(look, "attach.photo");
                look.Click += (_, _) => PhotoViewer.Show(look.XamlRoot, theme, f.Name, picture, () => { Files.Remove(f); Show(); });
                row.Children.Add(look);
                _ = ThumbAsync(small, f, picture);
            }
            if (f.CanRetry)
            {
                var retry = new HyperlinkButton { Content = w.Get("chat.retry"), FontSize = 13, Padding = new Thickness(8, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(retry, $"{w.Get("chat.retry")}, {f.Name}");
                AutomationProperties.SetAutomationId(retry, "attach.retry");
                retry.Click += (_, _) => _ = Files.SendUpAsync(f);
                row.Children.Add(retry);
            }
            var remove = new Button { Content = new FontIcon { Glyph = "", FontSize = 11 }, Style = (Style)Application.Current.Resources["TafsArrow"], Width = 28, Height = 28 };
            AutomationProperties.SetName(remove, w.Get("chat.file.remove", ("name", f.Name)));
            remove.Click += (_, _) => { Files.Remove(f); Show(); };
            row.Children.Add(remove);
            tray.Children.Add(new Border { Child = row, Padding = new Thickness(10, 6, 6, 6), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
                Background = ChatViews.ThemeBrush(theme, "TafsPanel"), BorderBrush = ChatViews.ThemeBrush(theme, "TafsLine") });
        }
        changed();
    }

    // The tray is drawn again at each step of an upload: its small pictures are made once, and go with their files.
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<PickedFile, Microsoft.UI.Xaml.Media.Imaging.BitmapImage> thumbs = [];

    async Task ThumbAsync(Microsoft.UI.Xaml.Media.ImageBrush into, PickedFile file, byte[] picture)
    {
        if (!thumbs.TryGetValue(file, out var made) && await ChatPhotoViews.PictureAsync(picture, 80, 80) is { } now) thumbs.AddOrUpdate(file, made = now);
        into.ImageSource = made;
    }

    /// <summary>The folder a sent file is opened from: under the temporary folder, removed at every sign-out.</summary>
    public static string Folder => Path.Combine(Path.GetTempPath(), "tafs", "attachments");

    /// <summary>A sent file's bytes: tafs cloud's one-minute link, then the bytes with no session; else why not, in the app's words.</summary>
    public static async Task<(byte[]? Bytes, string? Why)> ReadAsync(string taf, ChatFile file, Func<string, Task<CloudRead>> read)
    {
        var w = App.Words;
        (byte[]?, string?) NotOpened(string why) => (null, w.Get("chat.file.not_opened", ("file", file.Name), ("why", why)));
        // Only a kind tafs takes, as its own media type: anything else is never fetched.
        if (Attachments.OpenableName(file) is null) return NotOpened(w.Get("attachment.not_taken"));
        var answer = await read(Attachments.FilePath(taf, file.Id));
        if (answer.Answer is not { } a || Attachments.Link(a) is not { } link) return NotOpened(answer.Why ?? w.Get("chat.file.could_not_open"));
        return await KiffHttp.DownloadAsync(link, Attachments.MostDownloaded) is { } bytes ? (bytes, null) : NotOpened(w.Get("chat.file.could_not_open"));
    }

    /// <summary>A sent file kept under its own name, which whoever it's shared with reads, in a folder of its id's in <see cref="Folder"/>; none for a name that wouldn't, or a file that can't be written.</summary>
    public static async Task<string?> KeepAsync(ChatFile file, byte[] bytes)
    {
        if (Attachments.OpenableName(file) is not { } name) return null;
        var folder = Path.GetFullPath(Folder);
        var path = Path.GetFullPath(Path.Combine(folder, file.Id, name));
        if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes);
        }
        // Open in another app from the last time: it's the same file, by its id, unless it was changed there.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return File.Exists(path) && new FileInfo(path).Length == bytes.Length ? path : null;
        }
        // From the internet, as Windows marks a download: Office opens it in Protected View, and SmartScreen can ask.
        try { await File.WriteAllTextAsync(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { }
        return path;
    }

    /// <summary>That a sent file couldn't be opened, in the app's words.</summary>
    public static string NotOpened(ChatFile file) =>
        App.Words.Get("chat.file.not_opened", ("file", file.Name), ("why", App.Words.Get("chat.file.could_not_open")));

    /// <summary>A sent file that isn't a photo opened again, as the iPad's Quick Look: in Windows' own app for its kind.</summary>
    /// <returns>Why it wasn't opened, in the app's words; none once Windows opened it.</returns>
    public static async Task<string?> OpenAsync(string taf, ChatFile file, Func<string, Task<CloudRead>> read)
    {
        var (bytes, why) = await ReadAsync(taf, file, read);
        if (bytes is null) return why;
        var stored = await KeepAsync(file, bytes) is { } path ? await Windows.Storage.StorageFile.GetFileFromPathAsync(path) : null;
        return stored is not null && await Windows.System.Launcher.LaunchFileAsync(stored) ? null : NotOpened(file);
    }
}
