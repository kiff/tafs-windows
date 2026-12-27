using System.Collections.ObjectModel;
using Tafs.Core.NeedsYou;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>A list read again while somebody reads it: the row they're on is the same row, with what they opened on it.</summary>
[Part("approvals")]
public class KeptRowsTests
{
    sealed class Row(string key, string says)
    {
        public string Key { get; } = key;
        public string Says { get; set; } = says;
        public bool Open { get; set; }
    }

    readonly ObservableCollection<Row> rows = [];
    readonly List<string> changes = [];

    void Show(params (string Key, string Says)[] next) =>
        KeptRows.Show(rows, next, r => r.Key, n => n.Key, n => new Row(n.Key, n.Says), (r, n) => r.Says = n.Says, rows.Move);

    void Watch() => rows.CollectionChanged += (_, e) => changes.Add(e.Action.ToString());

    [Fact]
    public void The_second_of_two_stays_the_same_card_and_open_when_another_comes_in_above()
    {
        Show(("a", "1"), ("b", "2"));
        var read = rows[1];
        read.Open = true;
        Watch();
        Show(("new", "0"), ("a", "1"), ("b", "2"));
        Assert.Equal(["new", "a", "b"], rows.Select(r => r.Key));
        Assert.Same(read, rows[2]);
        Assert.True(rows[2].Open);
        Assert.Equal(["Add"], changes);
    }

    [Fact]
    public void A_read_that_changes_nothing_touches_no_row()
    {
        Show(("a", "1"), ("b", "2"));
        Watch();
        Show(("a", "1"), ("b", "2"));
        Assert.Empty(changes);
    }

    [Fact]
    public void A_row_that_stays_takes_what_is_new()
    {
        Show(("a", "1"));
        var was = rows[0];
        Show(("a", "sending"));
        Assert.Same(was, rows[0]);
        Assert.Equal("sending", rows[0].Says);
    }

    [Fact]
    public void One_that_was_answered_goes_and_the_others_stay()
    {
        Show(("a", "1"), ("b", "2"), ("c", "3"));
        var (first, last) = (rows[0], rows[2]);
        Watch();
        Show(("a", "1"), ("c", "3"));
        Assert.Equal([first, last], rows);
        Assert.Equal(["Remove"], changes);
    }

    [Fact]
    public void Another_order_moves_the_rows_and_makes_none_anew()
    {
        Show(("a", "1"), ("b", "2"), ("c", "3"));
        var were = rows.ToList();
        Watch();
        Show(("c", "3"), ("a", "1"), ("b", "2"));
        Assert.Equal([were[2], were[0], were[1]], rows);
        Assert.All(changes, c => Assert.Equal("Move", c));
    }

    [Fact]
    public void Two_under_one_key_are_two_rows()
    {
        Show(("a", "1"), ("a", "2"));
        Assert.Equal(["1", "2"], rows.Select(r => r.Says));
        Show(("a", "2"));
        Assert.Equal(["2"], rows.Select(r => r.Says));
        Show();
        Assert.Empty(rows);
    }
}
