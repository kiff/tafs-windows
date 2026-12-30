namespace Tafs.Core.Coach;

/// <summary>
/// Coach at work, followed as it goes, as the iPad's <c>setupLive</c> and Android's: while tafs cloud says a run of Coach's is
/// at work (<see cref="CoachThread.Working"/>, <see cref="CoachThread.WorkingRun"/>), its stream is opened again from its first
/// step (<see cref="Taf.TafChatStream.ResumePath"/>, the same route as a taf's), so the person sees what Coach is doing in place
/// of a chat that stands still until the answer lands.
/// </summary>
public static class CoachLive
{
    /// <summary>
    /// The run to follow now, with the chat it's in: the thread's run at work, when nothing follows one already and this one
    /// wasn't followed before (a run is followed once; once its stream ends, the thread says the rest). None with no run named,
    /// as an older tafs cloud's thread: the chat is read as before.
    /// </summary>
    public static (string Run, string Session)? ToFollow(CoachThread? thread, bool following, IReadOnlySet<string> followed) =>
        thread is { Working: { Length: > 0 } session, WorkingRun: { Length: > 0 } run } && !following && !followed.Contains(run)
            ? (run, session) : null;
}
