using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Home;

/// <summary>
/// The parts of Home that tafs cloud couldn't read (<c>unread</c>, contracts/home-unread.json): named, where each would otherwise look as if it
/// held nothing. A part that's named keeps what it showed before, and nothing says that nothing waits.
/// </summary>
/// <param name="Parts">Each part by the name of its field; none where all was read, and from a tafs cloud that doesn't say.</param>
public sealed record HomeUnread(IReadOnlySet<string> Parts)
{
    public static readonly HomeUnread None = new(new HashSet<string>());

    /// <summary>Of Home's answer, or of one taf's row of it (<c>state</c>, <c>doors</c>).</summary>
    public static HomeUnread Read(JsonElement of) => Lenient.Array(of, "unread").Where(p => p.ValueKind == JsonValueKind.String).Select(p => p.GetString()!).ToHashSet() is { Count: > 0 } parts
        ? new(parts) : None;

    public bool Names(string part) => Parts.Contains(part);

    /// <summary>What Needs you lists by Home's word. The questions that ran out say it for themselves.</summary>
    static readonly string[] OnNeedsYou = ["your_steps", "your_turns", "held_sends", "coach_waiting", "sign_ins", "refusals", "replies_waiting", "reconnects"];

    /// <summary>Something that Needs you lists wasn't read, so it can't say that nothing waits.</summary>
    public bool OfNeedsYou => OnNeedsYou.Any(Parts.Contains);

    /// <summary>
    /// Home as it's drawn: <paramref name="now"/>, with what wasn't read of it as it stood in <paramref name="before"/>. A taf whose state wasn't
    /// read keeps the one it had, and never turns from halted to working by a read that failed; one that wasn't there before stands as it came.
    /// </summary>
    public HomeAnswer Over(HomeAnswer now, HomeAnswer? before) => before is null ? now : now with
    {
        SettingUpList = Names("setting_up") ? before.SettingUpList : now.SettingUpList,
        Tafs = now.Tafs.Select(t =>
        {
            if (t.Unread.Parts.Count == 0 || before.Tafs.FirstOrDefault(b => b.Id == t.Id) is not { } was) return t;
            if (t.Unread.Names("state")) t = t with { State = was.State, Now = was.Now, Attention = was.Attention, WorkAttention = was.WorkAttention, Starts = was.Starts };
            return t.Unread.Names("doors") ? t with { Reply = was.Reply } : t;
        }).ToList(),
    };
}
