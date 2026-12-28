namespace Tafs.Core.Home;

/// <summary>
/// The Overview's four columns, by the rule the web has: a taf's name stands whole on its line where there's room, its column as wide as the
/// longest name, and what's left goes to the others in equal parts. Where the others would be too narrow to read, Last result goes first,
/// and a name is cut only after that. The taf's own page has its last result all the same.
/// </summary>
public sealed record OverviewColumns(double Taf, bool ShowsLast)
{
    /// <summary>Between two columns.</summary>
    public const double Gap = 16;
    /// <summary>The widest a name's column grows: past it one long name would take the room of every other line.</summary>
    public const double MostTaf = 400;
    /// <summary>The narrowest a column of words can be read in.</summary>
    public const double Least = 150;

    /// <param name="width">The table's own width.</param>
    /// <param name="longest">What the longest name asks for, with the taf's face beside it.</param>
    public static OverviewColumns Of(double width, double longest)
    {
        var name = Math.Min(double.IsNaN(longest) ? 0 : Math.Max(longest, Least), MostTaf);
        double Room(int others) => Math.Max(0, width - 3 * Gap - others * Least);
        if (name <= Room(3)) return new(name, true);
        return new(Math.Min(name, Math.Max(Room(2), Math.Max(0, width - 3 * Gap) / 3)), false);
    }
}
