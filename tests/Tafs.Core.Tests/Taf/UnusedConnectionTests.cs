using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// Removing a connection a taf no longer uses, as the iPad's disconnectUnused: tafs cloud checks again first, and only a
/// connection still unused is ended.
/// </summary>
[Part("record")]
public class UnusedConnectionTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    [Fact]
    public void The_check_path_escapes_both_parts() =>
        Assert.Equal("/v1/tafs/taf%2F1/connections/grt_old/disconnect-check", UnusedConnection.CheckPath("taf/1", "grt_old"));

    [Fact]
    public void Any_answer_is_unused_and_any_409_is_in_use()
    {
        Assert.Equal((DisconnectCheckOutcome.Unused, (string?)null),
            UnusedConnection.Check(CloudRead.Of(JsonDocument.Parse("""{"unused":true,"grant":"grt_old"}""").RootElement.Clone())));
        Assert.Equal((DisconnectCheckOutcome.InUse, "Version 2 of Month end uses this connection now."),
            UnusedConnection.Check(CloudRead.Refused(En, 409, """{"code":"in_use","words":"Version 2 of Month end uses this connection now."}""")));
        Assert.Equal((DisconnectCheckOutcome.InUse, (string?)null), UnusedConnection.Check(CloudRead.Refused(En, 409, "{}")));
        var failed = UnusedConnection.Check(CloudRead.Refused(En, 403, """{"error":"not yours"}"""));
        Assert.Equal((DisconnectCheckOutcome.Failed, "not yours"), failed);
        Assert.Equal((DisconnectCheckOutcome.Failed, En.Get("error.offline")), UnusedConnection.Check(CloudRead.Unreached(En)));
    }

    sealed class Calls
    {
        public int Ends, Reloads;
        public Task<bool> End(bool done) { Ends++; return Task.FromResult(done); }
        public Task Reload() { Reloads++; return Task.CompletedTask; }
    }

    [Fact]
    public async Task In_use_now_ends_nothing_says_why_and_reads_setup_again()
    {
        var calls = new Calls();
        var (done, refused) = await UnusedConnection.DisconnectAsync(En, () => Task.FromResult(CloudRead.Refused(En, 409, "{}")),
            () => calls.End(true), calls.Reload);
        Assert.Equal((false, En.Get("error.down"), 0, 1), (done, refused, calls.Ends, calls.Reloads));
    }

    [Fact]
    public async Task A_failed_check_ends_nothing_and_reads_nothing_again()
    {
        var calls = new Calls();
        var (done, refused) = await UnusedConnection.DisconnectAsync(En, () => Task.FromResult(CloudRead.Unreached(En)),
            () => calls.End(true), calls.Reload);
        Assert.Equal((false, En.Get("error.offline"), 0, 0), (done, refused, calls.Ends, calls.Reloads));
    }

    [Fact]
    public async Task Still_unused_is_ended_and_setup_read_again_only_when_it_ended()
    {
        var unused = () => Task.FromResult(CloudRead.Of(JsonDocument.Parse("{}").RootElement.Clone()));
        var calls = new Calls();
        Assert.Equal((true, (string?)null), await UnusedConnection.DisconnectAsync(En, unused, () => calls.End(true), calls.Reload));
        Assert.Equal((1, 1), (calls.Ends, calls.Reloads));
        calls = new Calls();
        Assert.Equal((false, (string?)null), await UnusedConnection.DisconnectAsync(En, unused, () => calls.End(false), calls.Reload));
        Assert.Equal((1, 0), (calls.Ends, calls.Reloads));
    }
}
