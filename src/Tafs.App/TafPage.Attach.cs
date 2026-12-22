using Microsoft.UI.Xaml;
using Tafs.Core.Coach;

namespace Tafs.App;

/// <summary>Photos and files on a message in a taf's chat (P5): the shared <see cref="AttachTray"/>, for this taf.</summary>
public sealed partial class TafPage
{
    AttachTray? attachTray;

    AttachTray Tray => attachTray ??= new AttachTray(FileTray, AttachButton, () => this, ShowSend);

    ChatBox? openedBox;

    /// <summary>The box is on this page's screen: only then is what's typed here the conversation's.</summary>
    bool boxShown;

    /// <summary>This chat's box: its words, files, messages not sent and the one being edited. The page keeps none of them.</summary>
    ChatBox Box => openedBox!.Now;

    /// <summary>The chat of the taf opened, or of its trial, as it was left.</summary>
    void OpenBox(TafOpening mine)
    {
        LeaveBox();
        openedBox = App.Boxes.Open(ChatPlace.WithTaf(mine.CloudId ?? "", mine.InTrial is not null));
        openedBox.Changed += OnBoxChanged;
        boxShown = true;
        ShowBox();
    }

    /// <summary>Another page is opened: what's typed is kept, and what's on its way for this chat ends in its box.</summary>
    void LeaveBox()
    {
        if (!boxShown) return;
        Box.Words = Draft.Text;
        boxShown = false;
        openedBox!.Changed -= OnBoxChanged;
        Tray.Leave();
    }

    void OnBoxChanged()
    {
        ShowBox();
        ShowChat();
    }

    void ShowBox()
    {
        if (Draft.Text != Box.Words) Draft.Text = Box.Words;
        Tray.Show(Box.Files);
    }

    /// <summary>The words in the box from now on.</summary>
    void Write(string words)
    {
        Box.Words = words;
        ShowBox();
    }

    /// <summary>Words that weren't taken, back in the box they left, before what's been written there since.</summary>
    void GiveBack(ChatBox from, string words)
    {
        if (boxShown) Box.Words = Draft.Text;
        from.GiveBack(words);
    }

    IReadOnlyList<string> ReadyFiles() => Tray.Files.Ready;

    bool FilesUploading => Tray.Files.Uploading;

    void ShowTray() => Tray.Show();

    async void OnAttach(object sender, RoutedEventArgs e)
    {
        if (opening is not { CloudId: { } id, Send: { } send }) return;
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
