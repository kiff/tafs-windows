using System.Text.Json;
using Tafs.Core.Home;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// The newest reply a taf wrote to someone at one of its doors that waits for its person to send it, from that door's light on Home
/// (tafs docs/doors.md), as the iPad's <c>heldReplyLine</c> and <c>heldReplyAside</c>: tafs cloud's line, the case it's on, and its run
/// with tafs cloud's words for setting it aside. Tafs cloud counts it in Needs you, so it's a row there. A knock waits on nothing of its
/// person's: it stays in the taf's doors, and is no row.
/// </summary>
public sealed record HeldReply(string Line, string? Case = null, string? Run = null, string? SetAside = null)
{
    public bool CanSetAside => Run is not null && SetAside is not null;

    /// <summary>The newest one of a taf's, by its last door with a line for it; none where no reply waits or tafs cloud gave no line.</summary>
    public static HeldReply? Read(JsonElement taf)
    {
        HeldReply? newest = null;
        foreach (var door in Lenient.Array(taf, "doors"))
            if (Lenient.Int(door, "replies") > 0 && Said(door, "reply_line") is { } line)
                newest = new(line, Said(door, "reply_case"), Said(door, "reply_run"), Said(door, "reply_set_aside"));
        return newest;
    }

    /// <summary>
    /// The tafs with a reply that waits, in Home's order; not one that's being set aside, by its run: a taf's next reply can read word for
    /// word the same, so a row that stood on after the press would take a second one for it.
    /// </summary>
    public static IReadOnlyList<(HomeTaf Taf, HeldReply Reply)> Waiting(IEnumerable<HomeTaf> tafs, IReadOnlySet<string> settingAside) =>
        tafs.Where(t => t.Reply is { } r && !(r.Run is { } run && settingAside.Contains(run))).Select(t => (t, t.Reply!)).ToList();

    /// <summary>Where it's set aside: it sends nothing, isn't signed, and the reply stays in the taf's doors.</summary>
    public static string SetAsidePath(string taf, string run) => $"/v1/tafs/{CloudRead.PathPart(taf)}/doors/replies/{CloudRead.PathPart(run)}";
    public const string SetAsideBody = """{"action":"set_aside"}""";

    static string? Said(JsonElement door, string field) => Lenient.Text(door, field)?.Trim() is { Length: > 0 } said ? said : null;
}
