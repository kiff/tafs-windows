using Tafs.Core.Approvals;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>The yes on a change's card in Coach's chat: for the version it names, and live only where that was read.</summary>
[Part("record")]
public class ChangeOnCardTests
{
    static readonly AgentDraft Card = new("d_3", "rae-k3f9", "draft", "v7");

    static Task<SwitchBegun> NeverBegun(int n, bool redraft, bool stop) => throw new InvalidOperationException("signed here, on a PC that asks a phone");
    static Task<SwitchResult> NeverInstalled(int n, AgentDraft? card) => throw new InvalidOperationException("installed with a Card nobody read");
    static Task<bool> NeverRead(int n) => throw new InvalidOperationException("read as live with no yes");

    /// <summary>A phone's yes is live only once the version reads so; a refusal says why; and a new Card is read before its own yes.</summary>
    [Theory]
    [InlineData(null, null, true, true, false)]
    [InlineData(null, null, false, false, false)]
    [InlineData(null, "Declined on your phone.", true, false, false)]
    [InlineData("d_3", null, true, false, true)]
    public async Task Asked_of_the_phone(string? draft, string? why, bool reads, bool live, bool card)
    {
        var asked = new List<int>();
        var came = await ChangeOnCard.InstallAsync(3, n =>
        {
            asked.Add(n);
            return Task.FromResult<(VersionSwitch?, string?)>((draft is null ? null : new(n, draft), why));
        }, NeverBegun, NeverInstalled, n => why is null && draft is null ? Task.FromResult(n == 3 && reads) : NeverRead(n));
        Assert.Equal(new ChangeInstalled(live, card, why), came);
        Assert.Equal([3], asked);
    }

    [Fact]
    public async Task Signed_here_it_installs_the_version_the_card_names_and_stops_nothing_in_its_way()
    {
        var said = new List<string>();
        var came = await ChangeOnCard.InstallAsync(3, null, (n, redraft, stop) =>
        {
            said.Add($"begin {n} {redraft} {stop}");
            return Task.FromResult(new SwitchBegun(new(n, null), null));
        }, (n, card) =>
        {
            said.Add($"install {n} {card is null}");
            return Task.FromResult(new SwitchResult(true));
        }, NeverRead);
        Assert.Equal(new ChangeInstalled(true), came);
        Assert.Equal(["begin 3 False False", "install 3 True"], said);
    }

    /// <summary>Attack: a version with a new Card goes live from the chat, which never drew that Card.</summary>
    [Fact]
    public async Task A_new_card_is_never_signed_from_the_chat()
    {
        var came = await ChangeOnCard.InstallAsync(3, null, (n, _, _) => Task.FromResult(new SwitchBegun(new(n, "d_3"), null)), NeverInstalled, NeverRead);
        Assert.Equal(new ChangeInstalled(false, ReadItsCard: true), came);
        came = await ChangeOnCard.InstallAsync(3, null, (n, _, _) => Task.FromResult(new SwitchBegun(new(n, null), null)),
            (_, _) => Task.FromResult(new SwitchResult(false, Changed: Card)), NeverRead);
        Assert.Equal(new ChangeInstalled(false, ReadItsCard: true), came);
    }

    [Fact]
    public async Task What_stopped_it_is_said_and_a_closed_Windows_Hello_says_nothing()
    {
        Assert.Equal(new ChangeInstalled(false, Why: "It's working now."),
            await ChangeOnCard.InstallAsync(3, null, (_, _, _) => Task.FromResult(new SwitchBegun(null, "It's working now.", Blocked: true)), NeverInstalled, NeverRead));
        Assert.Equal(new ChangeInstalled(false),
            await ChangeOnCard.InstallAsync(3, null, (n, _, _) => Task.FromResult(new SwitchBegun(new(n, null), null)), (_, _) => Task.FromResult(new SwitchResult(false)), NeverRead));
    }
}
