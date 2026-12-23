using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>A chat's photos: what's drawn as a picture, the arrows between them, and their bytes read once.</summary>
[Part("coach")]
public class ChatPhotosTests
{
    static ChatFile File(string id, string name = "kitchen.jpg", string type = "image/jpeg") => new(id, "image", type, name, 10);

    static ChatMessage Message(params ChatFile[] files) =>
        new(DateTimeOffset.Parse("2026-12-22T20:58:00Z"), ChatFrom.Owner, false, "", "s1", Files: files);

    [Fact]
    public void Only_an_image_this_pc_may_open_is_a_picture()
    {
        Assert.True(ChatPhotos.IsPhoto(File("f1")));
        Assert.False(ChatPhotos.IsPhoto(File("f1", "refund-policy.pdf", "application/pdf")));
        Assert.False(ChatPhotos.IsPhoto(File("f1", "kitchen.jpg.js")));
        Assert.False(ChatPhotos.IsPhoto(File("../f1")));
        Assert.False(ChatPhotos.IsPhoto(File("f1", "drawing.svg", "image/svg+xml")));
    }

    [Fact]
    public void The_arrows_go_through_the_whole_conversations_photos_and_stop_at_its_ends()
    {
        var photos = ChatPhotos.Of([Message(File("a"), File("doc", "a.pdf", "application/pdf")), Message(), Message(File("b"), File("c"))]);
        Assert.Equal(["a", "b", "c"], photos.Select(p => p.File.Id));
        Assert.Equal("b", ChatPhotos.Beside(photos, "a", 1)!.File.Id);
        Assert.Equal("a", ChatPhotos.Beside(photos, "b", -1)!.File.Id);
        Assert.Null(ChatPhotos.Beside(photos, "a", -1));
        Assert.Null(ChatPhotos.Beside(photos, "c", 1));
        Assert.Null(ChatPhotos.Beside(photos, "gone", 1));
    }

    /// <summary>A chat is drawn again at every step of an answer: a photo that failed isn't read at each, only when a person asks or a minute on.</summary>
    [Fact]
    public async Task A_photo_is_read_once_and_one_that_failed_waits_for_a_person_or_a_minute()
    {
        var reads = new List<string>();
        var fails = true;
        var now = DateTimeOffset.UnixEpoch;
        var shelf = new PhotoShelf(() => now);
        Task<(byte[]? Bytes, string? Why)> Get(string id, bool asked = false) => shelf.GetAsync("taf", File(id), () =>
        {
            reads.Add(id);
            return Task.FromResult<(byte[]?, string?)>(id == "b" && fails ? (null, "offline") : ([1], null));
        }, asked);
        await Get("a");
        await Get("a", asked: true);
        Assert.Equal("offline", (await Get("b")).Why);
        Assert.Equal("offline", (await Get("b")).Why);
        Assert.Equal(["a", "b"], reads);
        Assert.Equal("offline", (await Get("b", asked: true)).Why);
        Assert.Equal(["a", "b", "b"], reads);
        now += TimeSpan.FromMinutes(2);
        fails = false;
        Assert.NotNull((await Get("b")).Bytes);
        await Get("b");
        Assert.Equal(["a", "b", "b", "b"], reads);
    }

    [Fact]
    public async Task What_was_used_longest_ago_goes_once_there_is_too_much()
    {
        var reads = new List<string>();
        var shelf = new PhotoShelf(most: 25);
        async Task Get(string id) => await shelf.GetAsync("taf", File(id), () => { reads.Add(id); return Task.FromResult<(byte[]?, string?)>((new byte[10], null)); }, asked: false);
        foreach (var id in new[] { "a", "b", "a", "c", "a", "b" }) await Get(id);
        Assert.Equal(["a", "b", "c", "b"], reads);
    }

    [Fact]
    public async Task Two_are_read_at_a_time()
    {
        var gates = new List<TaskCompletionSource<(byte[]?, string?)>>();
        var shelf = new PhotoShelf();
        Task<(byte[]? Bytes, string? Why)> Get(string id) => shelf.GetAsync("taf", File(id), () => { var g = new TaskCompletionSource<(byte[]?, string?)>(); gates.Add(g); return g.Task; }, asked: false);
        var all = new[] { Get("a"), Get("b"), Get("c") };
        Assert.Equal(2, gates.Count);
        gates[0].SetResult(([1], null));
        await all[0];
        for (var i = 0; i < 200 && gates.Count < 3; i++) await Task.Delay(10);
        Assert.Equal(3, gates.Count);
        gates[1].SetResult(([1], null));
        gates[2].SetResult(([1], null));
        await Task.WhenAll(all);
    }

    /// <summary>A photo asked for by one session is never handed to the next, even when its bytes come after the change.</summary>
    [Fact]
    public async Task What_a_session_read_is_gone_with_it()
    {
        var late = new TaskCompletionSource<(byte[]?, string?)>();
        var reads = 0;
        var shelf = new PhotoShelf();
        Task<(byte[]? Bytes, string? Why)> Get() => shelf.GetAsync("taf", File("a"), () => ++reads == 1 ? late.Task : Task.FromResult<(byte[]?, string?)>(([2], null)), asked: false);
        var before = Get();
        shelf.Clear();
        late.SetResult(([1], null));
        Assert.Null((await before).Bytes);
        Assert.Equal<byte>([2], (await Get()).Bytes!);
    }
}
