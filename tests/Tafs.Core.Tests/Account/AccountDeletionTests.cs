using System.Text.Json;
using Tafs.Core.Account;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Account;

/// <summary>Deleting the account, as the iPad's deleteAccount: Windows Hello, planque's window, then tafs cloud, then planque, then KIFF, last.</summary>
[Part("account")]
public class AccountDeletionTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    sealed class Calls
    {
        public readonly List<string> Made = [];
        public StepConfirmed Confirmed = StepConfirmed.Yes;
        public CloudRead Cloud = CloudRead.Of(JsonDocument.Parse("""{"done":true}""").RootElement.Clone());
        public int Planque = 204, Kiff = 204;
        public byte[]? Signed;
        public bool Current = true;
        public bool PlanqueHelloClosed;
        public bool NoWindow;
        public bool WindowHelloClosed;
        public string? WindowRefused;
        /// <summary>KIFF refusing the window opened again for planque's erase, once the first one ended: its words.</summary>
        public string? PlanqueWindowRefused;
        public int CloudDeletes => Made.Count(m => m == "cloud");

        public Task<(Deleted, string?)> Delete() => AccountDeletion.DeleteAsync(En, "t_01",
            p => { Made.Add("confirm " + p); return Task.FromResult(Confirmed); },
            () => { Made.Add("cloud"); return Task.FromResult(Cloud); },
            NoWindow ? null : () =>
            {
                Made.Add("window");
                if (WindowHelloClosed) throw new OperationCanceledException();
                Func<Task<(int, string?)>>? erase = WindowRefused is null
                    ? () =>
                    {
                        Made.Add("planque");
                        if (PlanqueHelloClosed) throw new OperationCanceledException();
                        return Task.FromResult(PlanqueWindowRefused is { } words ? (403, (string?)words) : (Planque, (string?)null));
                    }
                    : null;
                return Task.FromResult((erase, WindowRefused));
            },
            h => { Made.Add("kiff " + h); return Task.FromResult(Kiff); },
            m => { Signed = m; return Task.FromResult(new byte[] { 1, 2 }); },
            () => "2026-11-16T12:40:00.000Z", () => Current);
    }

    /// <summary>In the iPad's order, KIFF last over its exact signed request; deleted, the session ends.</summary>
    [Fact]
    public async Task It_deletes_in_order_with_KIFF_last()
    {
        var c = new Calls();
        Assert.Equal((Deleted.Yes, (string?)null), await c.Delete());
        Assert.Equal(["confirm Delete your account", "window", "cloud", "planque", "kiff t=2026-11-16T12:40:00.000Z,v1=AQI="], c.Made);
        Assert.Equal(KiffSigning.RequestV1("t_01", "POST", "/v1/me/delete", AccountDeletion.Body(), "2026-11-16T12:40:00.000Z"), c.Signed);
        Assert.Equal("/v1/accounts/t_01", AccountDeletion.PlanquePath("t_01"));
    }

    /// <summary>Each step that fails says which part is left, and nothing after it is asked.</summary>
    [Fact]
    public async Task Each_step_that_fails_says_what_is_left()
    {
        var closed = new Calls { Confirmed = StepConfirmed.Cancelled };
        Assert.Equal((Deleted.No, En.Get("common.not_sent_unconfirmed")), await closed.Delete());
        Assert.Single(closed.Made);

        var owner = new Calls { Cloud = new CloudRead(null, "no", 403) };
        Assert.Equal((Deleted.No, "Only the account's owner can delete it."), await owner.Delete());
        Assert.DoesNotContain("planque", owner.Made);

        var notYet = new Calls { Cloud = CloudRead.Of(JsonDocument.Parse("""{"done":false,"failed":"runs"}""").RootElement.Clone()) };
        Assert.Equal(En.Get("settings.delete_account.not_erased_yet"), (await notYet.Delete()).Item2);

        var planque = new Calls { Planque = 503 };
        Assert.Equal($"Your tafs are erased, but your connections aren't yet. {En.Get("error.down")}", (await planque.Delete()).Item2);
        Assert.DoesNotContain(planque.Made, m => m.StartsWith("kiff", StringComparison.Ordinal));

        var kiff = new Calls { Kiff = 403 };
        Assert.Equal($"Your tafs and connections are erased, but KIFF didn't delete the account. {En.Get("error.not_allowed")}", (await kiff.Delete()).Item2);
    }

    [Fact]
    public async Task A_sign_out_meanwhile_stops_it()
    {
        var c = new Calls { Current = false };
        Assert.Equal((Deleted.Stopped, (string?)null), await c.Delete());
        Assert.Single(c.Made);
    }

    [Fact]
    public void Delete_is_offered_by_KIFF_s_account_delete_or_when_none_are_listed()
    {
        Assert.True(new KiffAccount("t", "s", null, null, null, ["account.delete"]).MayDelete);
        Assert.False(new KiffAccount("t", "s", null, null, null, ["cards.manage"]).MayDelete);
        Assert.True(new KiffAccount("t", "s", null, null, null).MayDelete);
    }

    /// <summary>A view-only session is never offered Delete account, whatever KIFF lists.</summary>
    [Fact]
    public void A_view_only_session_is_not_offered_delete()
    {
        Assert.True(new KiffAccount("t", "s", null, null, null, ["account.delete"]).Offered(viewOnly: false).Delete);
        Assert.False(new KiffAccount("t", "s", null, null, null, ["account.delete"]).Offered(viewOnly: true).Delete);
        Assert.False(new KiffAccount("t", "s", null, null, null).Offered(viewOnly: true).Delete);
    }

    /// <summary>
    /// Windows Hello closed on the approval window planque's erase is signed in, before anything is erased: tafs cloud is never
    /// asked, nor planque nor KIFF, and it says nothing was sent. A window KIFF refuses erases nothing either, and says its words.
    /// </summary>
    [Fact]
    public async Task Hello_closed_on_the_window_before_the_erase_calls_cloudDelete_zero_times()
    {
        var closed = new Calls { WindowHelloClosed = true };
        Assert.Equal((Deleted.No, En.Get("common.not_sent_unconfirmed")), await closed.Delete());
        Assert.Equal(0, closed.CloudDeletes);
        Assert.Equal(["confirm Delete your account", "window"], closed.Made);
        Assert.Null(closed.Signed);

        var refused = new Calls { WindowRefused = "A security key approves each request on this PC" };
        Assert.Equal((Deleted.No, En.Get("settings.delete_account.not_erased", ("why", "A security key approves each request on this PC"))),
            await refused.Delete());
        Assert.Equal(0, refused.CloudDeletes);
        Assert.DoesNotContain(refused.Made, m => m is "planque" || m.StartsWith("kiff", StringComparison.Ordinal));

        var gone = new Calls { WindowHelloClosed = true, Current = false };
        Assert.Equal((Deleted.Stopped, (string?)null), await gone.Delete());
        Assert.Equal(0, gone.CloudDeletes);
    }

    /// <summary>
    /// The window ended between tafs cloud's erase and planque's, and Windows Hello closed on opening it again: nothing went to planque, KIFF isn't asked, and it
    /// says the connections are left, not sent.
    /// </summary>
    [Fact]
    public async Task Hello_closed_on_planque_s_window_leaves_the_connections_and_asks_KIFF_nothing()
    {
        var closed = new Calls { PlanqueHelloClosed = true };
        Assert.Equal((Deleted.No, En.Get("settings.delete_account.connections_left", ("why", En.Get("common.not_sent_unconfirmed")))), await closed.Delete());
        Assert.DoesNotContain(closed.Made, m => m.StartsWith("kiff"));
    }

    /// <summary>
    /// The window ended between tafs cloud's erase and planque's, and KIFF refused to open it again: the connections are left,
    /// in KIFF's own words for why, not a bare 403's, and KIFF isn't asked.
    /// </summary>
    [Fact]
    public async Task KIFF_refusing_the_window_again_says_its_own_words_for_the_connections_left()
    {
        const string words = "A security key approves each request on this PC";
        var refused = new Calls { PlanqueWindowRefused = words };
        Assert.Equal((Deleted.No, En.Get("settings.delete_account.connections_left", ("why", words))), await refused.Delete());
        Assert.NotEqual(En.Get("settings.delete_account.connections_left", ("why", KiffErrors.Words(En, 403))),
            (await new Calls { PlanqueWindowRefused = words }.Delete()).Item2);
        Assert.DoesNotContain(refused.Made, m => m.StartsWith("kiff"));
        // planque's own refusal, with no words of KIFF's, still reads as its status.
        var planque = new Calls { Planque = 403 };
        Assert.Equal((Deleted.No, En.Get("settings.delete_account.connections_left", ("why", KiffErrors.Words(En, 403)))), await planque.Delete());
    }

    /// <summary>
    /// A PC that can't open KIFF's approval window (no passkey) erases nothing: planque refuses a computer's erase outside one,
    /// so it's refused here first, before Windows Hello, and tafs cloud keeps every taf rather than being erased ahead of it.
    /// </summary>
    [Fact]
    public async Task A_PC_with_no_window_to_sign_planque_s_erase_in_erases_nothing_and_asks_nothing()
    {
        var keyMode = new Calls { NoWindow = true };
        Assert.Equal((Deleted.No, En.Get("approval.device_can_not_approve_approve")), await keyMode.Delete());
        Assert.Empty(keyMode.Made);
        Assert.Null(keyMode.Signed);
    }
}
