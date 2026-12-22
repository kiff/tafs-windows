namespace Tafs.Core.Taf;

/// <summary>
/// The one round button of a message box, a taf's chat and Coach alike, as the iPad's composer: Stop while the answer is being
/// written and the box is empty, for someone who may stop it; else Send, faded and off with nothing to send or while it's held.
/// </summary>
/// <param name="Stops">It's Stop, not Send.</param>
/// <param name="On">It can be pressed.</param>
public readonly record struct ComposerSend(bool Stops, bool On)
{
    /// <summary>How much of the button shows while it's off.</summary>
    public const double Faded = 0.4;

    /// <param name="words">What's written in the box.</param>
    /// <param name="files">Files are ready to go with it.</param>
    /// <param name="held">Nothing goes now: a file going up, or a message already on its way with no place for the next.</param>
    /// <param name="working">An answer is being written.</param>
    /// <param name="mayStop">This person may stop it.</param>
    /// <param name="stopping">Stop was pressed, and isn't answered yet.</param>
    public static ComposerSend Of(string words, bool files, bool held, bool working, bool mayStop, bool stopping = false)
    {
        var empty = words.Trim().Length == 0 && !files;
        return working && mayStop && empty ? new(true, !stopping) : new(false, !empty && !held);
    }
}
