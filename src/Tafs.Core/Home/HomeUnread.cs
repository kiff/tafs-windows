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

    /// <summary>What Needs you lists by Home's word. The questions that ran out say it for themselves (<see cref="Tafs.Core.NeedsYou.RanOuts"/>).</summary>
    static readonly string[] OnNeedsYou = ["your_steps", "your_turns", "held_sends", "coach_waiting", "sign_ins", "refusals", "replies_waiting", "reconnects"];

    /// <summary>
    /// Something that Needs you lists wasn't read, so it can't say that nothing waits: a part of its own, a reply at one of
    /// <paramref name="tafs"/>' doors, or what Home counts beside them.
    /// </summary>
    public bool OfNeedsYou(IEnumerable<HomeTaf> tafs) =>
        OnNeedsYou.Any(Parts.Contains) || tafs.Any(t => t.Unread.Names("doors")) || Names("needs_you") && !Names("ran_out");

    /// <summary>Anything of Home, or of one of its tafs, wasn't read: Home is asked for again within the minute, whether or not anything changed.</summary>
    public bool Partly(IEnumerable<HomeTaf> tafs) => Parts.Count > 0 || tafs.Any(t => t.Unread.Parts.Count > 0);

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
