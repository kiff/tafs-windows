namespace Tafs.Core.Home;

/// <summary>What a page shows, which sets how wide its column may grow.</summary>
public enum PageKind { Reading, List, Cards, Gallery, Brief, Calendar }

/// <summary>
/// Every page's column. A list or a table (Overview, Needs you, Connect apps and an app's connections, Plan &amp; usage, the purchases,
/// Calendar) begins beside the sidebar and takes the window's width, up to 1680, as on the web. What's read or written keeps a line that
/// can be read, centred in the window: 720 for Account, Devices, People, Alerts and Block all, 980 for cards side by side (Choose a plan),
/// 640 for the gallery, 1100 for the Brief. A window narrower than the cap gives the column all of its width.
/// </summary>
public static class PageWidths
{
    public static double Cap(PageKind kind) => kind switch
    {
        PageKind.List or PageKind.Calendar => 1680,
        PageKind.Cards => 980,
        PageKind.Gallery => 640,
        PageKind.Brief => 1100,
        _ => 720,
    };

    /// <summary>Whether a page of this kind begins beside the sidebar: its rows start where the eye is, and what a big screen has over stands at their end.</summary>
    public static bool BeginsBeside(PageKind kind) => kind is PageKind.List or PageKind.Calendar;

    /// <summary>The column's left edge and width in a page <paramref name="available"/> wide, never past the page.</summary>
    public static (double Left, double Width) Place(double available, PageKind kind)
    {
        if (double.IsNaN(available) || available <= 0) return (0, 0);
        var width = Math.Min(available, Cap(kind));
        return (BeginsBeside(kind) ? 0 : (available - width) / 2, width);
    }
}
