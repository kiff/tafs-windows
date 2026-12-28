using Tafs.Core.Home;
using Xunit;

namespace Tafs.Core.Tests.Home;

[Part("home")]
public class OverviewColumnsTests
{
    [Fact]
    public void A_name_stands_whole_and_the_others_share_what_is_left()
    {
        Assert.Equal(new OverviewColumns(330, true), OverviewColumns.Of(1632, 330));
        Assert.Equal(new OverviewColumns(330, true), OverviewColumns.Of(330 + 48 + 450, 330));
    }

    [Fact]
    public void Last_result_goes_before_a_name_is_cut()
    {
        Assert.Equal(new OverviewColumns(330, false), OverviewColumns.Of(330 + 48 + 449, 330));
        Assert.Equal(new OverviewColumns(330, false), OverviewColumns.Of(330 + 48 + 300, 330));
    }

    [Fact]
    public void With_no_room_left_the_name_is_cut_and_the_others_can_be_read()
    {
        Assert.Equal(new OverviewColumns(329, false), OverviewColumns.Of(329 + 48 + 300, 330));
        // A window narrower than all of that shares its width in three.
        Assert.Equal(new OverviewColumns(104, false), OverviewColumns.Of(360, 330));
        Assert.Equal(new OverviewColumns(0, false), OverviewColumns.Of(0, 330));
    }

    [Fact]
    public void One_very_long_name_doesnt_take_every_lines_room_and_a_short_one_still_has_a_columns_width()
    {
        Assert.Equal(new OverviewColumns(400, true), OverviewColumns.Of(1632, 900));
        Assert.Equal(new OverviewColumns(150, true), OverviewColumns.Of(1632, 60));
    }
}
