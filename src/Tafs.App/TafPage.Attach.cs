using Microsoft.UI.Xaml;
using Tafs.Core.Coach;

namespace Tafs.App;

/// <summary>Photos and files on a message in a taf's chat (P5): the shared <see cref="AttachTray"/>, for this taf.</summary>
public sealed partial class TafPage
{
    AttachTray? attachTray;

    AttachTray Tray => attachTray ??= new AttachTray(FileTray, AttachButton, () => this,
        // Send waits while a file is still going up.
        () => SendButton.IsEnabled = !attachTray!.Files.Uploading && (!sending || SteerRun() is not null));

    IReadOnlyList<string> ReadyFiles() => Tray.Files.Ready;

    void ClearSentFiles(IReadOnlyList<string> sent)
    {
        Tray.Files.Sent(sent);
        Tray.Show();
    }

    bool FilesUploading => Tray.Files.Uploading;

    void ShowTray() => Tray.Show();

    /// <summary>Which taf the files are declared for: a new one starts with none, as the files are that taf's.</summary>
    string? filesFor;

    async void OnAttach(object sender, RoutedEventArgs e)
    {
        if (opening is not { CloudId: { } id, Send: { } send }) return;
        if (filesFor != id)
        {
            filesFor = id;
            Tray.Files.Forget();
            Tray.Show(new PickedFiles());
        }
        await Tray.PickAsync(id, send);
    }

    async Task OpenFileAsync(ChatFile file)
    {
        if (opening is not { CloudId: { } id, Read: { } read }) return;
        // Not opened: why, under the thread.
        if (await AttachTray.OpenAsync(id, file, read) is { } why)
        {
            (chatNote, chatNoteIsError) = (why, true);
            ShowChat();
        }
    }
}
