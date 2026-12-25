using System.Globalization;
using Tafs.Core.Coach;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>When each chat message was sent, as the phones' ChatTime (kiff/tafs docs/chat.md, "When each message was sent").</summary>
[Part("coach")]
public class ChatTimeTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly DateTimeOffset Now = new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero);
    static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");

    [Fact]
    public void The_time_under_a_message_follows_this_PC_s_12_or_24_hour_setting_in_the_account_s_zone()
    {
        var at = new DateTimeOffset(2026, 11, 18, 13, 5, 0, TimeSpan.Zero);
        Assert.Equal("14:05", ChatTime.Time(at, Paris, En, twentyFour: true));
        Assert.Equal("2:05 PM", ChatTime.Time(at, Paris, En, twentyFour: false));
        Assert.Equal("13:05", ChatTime.Time(at, TimeZoneInfo.Utc, En, twentyFour: true));
        Assert.True(ChatTime.Uses24Hour(CultureInfo.GetCultureInfo("fr-FR")));
        Assert.False(ChatTime.Uses24Hour(CultureInfo.GetCultureInfo("en-US")));
    }

    /// <summary>"Since 18:05" on a taf halted three days ago reads as today's: in every language the day is said, and today's isn't.</summary>
    [Fact]
    public void A_moment_that_may_be_days_old_says_its_day_in_every_language()
    {
        var at = new DateTimeOffset(2026, 11, 15, 17, 5, 0, TimeSpan.Zero);
        foreach (var language in WordBook.Shipped(SharedFiles.Strings))
        {
            var w = WordBook.Load(SharedFiles.Strings, language);
            foreach (var (today, otherDay) in new[] { ("halt.explain.halted_since", "halt.explain.halted_since_day"), ("people.last_ran", "people.last_ran_day") })
            {
                Assert.Equal(w.Get(today, ("time", "18:05")), ChatTime.Since(w, today, otherDay, at, at.AddHours(1), Paris));
                var said = ChatTime.Since(w, today, otherDay, at, Now, Paris);
                Assert.Contains("18:05", said);
                Assert.Contains(ChatTime.Day(at, Now, Paris, w), said);
            }
        }
        // Midnight is the zone's: 23:30 UTC on Sunday is Monday in Paris.
        Assert.Equal("Last ran at 00:30", ChatTime.Since(En, "people.last_ran", "people.last_ran_day", new(2026, 11, 15, 23, 30, 0, TimeSpan.Zero), new(2026, 11, 16, 8, 0, 0, TimeSpan.Zero), Paris));
    }

    /// <summary>The app's own two lines for a next run, where the server sends no words: with its day too.</summary>
    [Fact]
    public void A_taf_s_page_says_the_day_of_its_next_run()
    {
        foreach (var page in new[] { "TafPage.Work.cs", "TafPage.Starts.cs" })
            Assert.Contains("NextRunWords ??", string.Concat(File.ReadAllLines(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", page)).Where(l => l.Contains("ChatTime.Deadline(next, "))));
    }

    [Fact]
    public void A_day_is_Today_Yesterday_then_its_date_with_the_year_only_when_it_isn_t_this_one()
    {
        Assert.Equal("Today", ChatTime.Day(Now.AddHours(-2), Now, Paris, En));
        Assert.Equal("Yesterday", ChatTime.Day(Now.AddDays(-1), Now, Paris, En));
        Assert.Equal("Mon, Nov 16", ChatTime.Day(Now.AddDays(-2), Now, Paris, En));
        Assert.Equal("Tue, Nov 18, 2025", ChatTime.Day(Now.AddYears(-1), Now, Paris, En));
        // Midnight is the account's: 23:30 UTC on the 17th is already the 18th in Paris.
        Assert.Equal("Today", ChatTime.Day(new DateTimeOffset(2026, 11, 17, 23, 30, 0, TimeSpan.Zero), Now, Paris, En));
    }

    [Fact]
    public void A_deadline_names_its_day_unless_it_s_today()
    {
        var at = new DateTimeOffset(2026, 11, 18, 13, 5, 0, TimeSpan.Zero);
        // Today: the time alone, 24-hour.
        Assert.Equal("14:05", ChatTime.Deadline(at, Now, Paris, En));
        // Two days ahead: its day, in the language's own order, then the time.
        Assert.Equal("Fri, Nov 20 14:05", ChatTime.Deadline(at.AddDays(2), Now, Paris, En));
        var fr = WordBook.Load(SharedFiles.Strings, "fr");
        var de = WordBook.Load(SharedFiles.Strings, "de");
        Assert.StartsWith("ven. 20 nov.", ChatTime.Deadline(at.AddDays(2), Now, Paris, fr));
        Assert.EndsWith("14:05", ChatTime.Deadline(at.AddDays(2), Now, Paris, fr));
        // Its day is the chat's own header for that day, in each language's order.
        Assert.StartsWith(ChatTime.Day(at.AddDays(2), Now, Paris, de), ChatTime.Deadline(at.AddDays(2), Now, Paris, de));
        Assert.EndsWith("14:05", ChatTime.Deadline(at.AddDays(2), Now, Paris, de));
        // Tomorrow is a day like any other; another year says its year.
        Assert.NotEqual("14:05", ChatTime.Deadline(at.AddDays(1), Now, Paris, En));
        Assert.Equal("Sat, Jan 2, 2027 14:05", ChatTime.Deadline(new DateTimeOffset(2027, 1, 2, 13, 5, 0, TimeSpan.Zero), Now, Paris, En));
        // The day is the account's: 23:30 UTC on the 18th is already the 19th in Paris.
        Assert.StartsWith("Thu, Nov 19", ChatTime.Deadline(new DateTimeOffset(2026, 11, 18, 23, 30, 0, TimeSpan.Zero), Now, Paris, En));
        // And so is today: at 23:30 UTC on the 18th it's the 19th in Paris, so a deadline at 14:05 on the 19th is today's.
        var lateNow = new DateTimeOffset(2026, 11, 18, 23, 30, 0, TimeSpan.Zero);
        Assert.Equal("14:05", ChatTime.Deadline(at.AddDays(1), lateNow, Paris, En));
    }

    [Fact]
    public void Yesterday_holds_across_a_year_s_end_and_a_later_day_is_never_Today()
    {
        var newYear = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
        // The day before the first of January is Yesterday, never a date with last year's number.
        Assert.Equal("Yesterday", ChatTime.Day(newYear.AddDays(-1), newYear, Paris, En));
        Assert.Equal("Tue, Dec 30, 2025", ChatTime.Day(newYear.AddDays(-2), newYear, Paris, En));
        // A message stamped after now (this PC's clock behind the server's) is its date, never Today or Yesterday.
        Assert.Equal("Thu, Nov 19", ChatTime.Day(Now.AddDays(1), Now, Paris, En));
    }

    [Fact]
    public void A_12_hour_clock_reads_midnight_and_noon_as_12()
    {
        var midnight = new DateTimeOffset(2026, 11, 18, 0, 5, 0, TimeSpan.Zero);
        Assert.Equal("12:05 AM", ChatTime.Time(midnight, TimeZoneInfo.Utc, En, twentyFour: false));
        Assert.Equal("12:05 PM", ChatTime.Time(midnight.AddHours(12), TimeZoneInfo.Utc, En, twentyFour: false));
        Assert.Equal("00:05", ChatTime.Time(midnight, TimeZoneInfo.Utc, En, twentyFour: true));
    }

    [Theory]
    [InlineData("en-US", "ddd, MMM d")]
    [InlineData("fr-FR", "ddd d MMM")]
    [InlineData("de-DE", "ddd, d. MMM")]
    [InlineData("es-ES", "ddd, d 'de' MMM")]
    [InlineData("ja-JP", "M月d日ddd")]
    public void The_date_keeps_the_language_s_own_order_without_this_year(string culture, string expected) =>
        Assert.Equal(expected, ChatTime.DayPattern(CultureInfo.GetCultureInfo(culture), withYear: false));

    [Fact]
    public void Every_shipped_language_s_date_without_its_year_names_no_year()
    {
        foreach (var dir in Directory.GetDirectories(SharedFiles.Strings))
        {
            var culture = Locale.Culture(Path.GetFileName(dir));
            var pattern = ChatTime.DayPattern(culture, withYear: false);
            // Outside quoted words: no year, and the day and the month still there.
            var bare = System.Text.RegularExpressions.Regex.Replace(pattern, "'[^']*'", "");
            Assert.True(!bare.Contains('y') && bare.Contains('d') && bare.Contains('M'), $"{culture.Name}: {pattern}");
        }
    }

    [Fact]
    public void A_header_where_a_day_starts_in_the_account_s_zone()
    {
        static ThreadItem At(int day, int hour) => new(new ChatMessage(new DateTimeOffset(2026, 11, day, hour, 0, 0, TimeSpan.Zero),
            ChatFrom.Owner, false, "hi", "s"), null);
        IReadOnlyList<ThreadItem> items = [At(17, 10), At(17, 22), At(17, 23), At(18, 9)];
        Assert.True(ChatTime.StartsDay(items, 0, TimeZoneInfo.Utc));
        Assert.False(ChatTime.StartsDay(items, 1, TimeZoneInfo.Utc));
        Assert.False(ChatTime.StartsDay(items, 2, TimeZoneInfo.Utc));
        Assert.True(ChatTime.StartsDay(items, 3, TimeZoneInfo.Utc));
        // In Paris, 23:00 UTC is already the next day.
        Assert.True(ChatTime.StartsDay(items, 2, Paris));
        Assert.False(ChatTime.StartsDay(items, 3, Paris));
    }
}
