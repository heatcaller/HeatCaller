using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The Announcer screen's arranged columns (plans/announcer-layout-plan.md,
/// section 3, 6 Dec 2026): where each card goes, how the arrangement is
/// kept, and how the line between the columns shares out the width.
/// </summary>
public class AnnouncerColumnsTests
{
    private static readonly AnnouncerArrangement Default = AnnouncerColumns.Default;

    private static void EveryCardOnce(AnnouncerArrangement arrangement)
    {
        var all = arrangement.Left.Concat(arrangement.Right).Concat(arrangement.Hidden).ToList();
        Assert.Equal(AnnouncerColumns.AllCards.OrderBy(c => c), all.OrderBy(c => c));
    }

    [Fact]
    public void The_default_is_todays_page()
    {
        Assert.Equal(new[] { AnnouncerCard.RunningOrder, AnnouncerCard.Spotlight }, Default.Left);
        Assert.Equal(new[] { AnnouncerCard.TalkingPoints, AnnouncerCard.LastRaceSummary }, Default.Right);
        Assert.Empty(Default.Hidden);
    }

    [Fact]
    public void Write_then_parse_gives_the_same_arrangement()
    {
        var moved = AnnouncerColumns.Hide(AnnouncerColumns.MoveTo(Default, AnnouncerCard.TalkingPoints, CardColumn.Left), AnnouncerCard.Spotlight);
        var saved = AnnouncerColumns.Write(moved);

        Assert.Equal("L=order,talk;R=summary;H=spotlight", saved);
        Assert.True(AnnouncerColumns.Parse(saved).SameAs(moved));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("rubbish")]
    [InlineData(";;;===,,,")]
    [InlineData("X=order,talk")]
    public void A_missing_or_broken_value_is_the_default(string? saved)
    {
        var arrangement = AnnouncerColumns.Parse(saved);

        Assert.True(arrangement.SameAs(Default));
    }

    [Fact]
    public void A_card_the_string_does_not_name_goes_where_the_default_puts_it()
    {
        // Only the summary named, on the left: the rest go home.
        var arrangement = AnnouncerColumns.Parse("L=summary");

        Assert.Equal(new[] { AnnouncerCard.LastRaceSummary, AnnouncerCard.RunningOrder, AnnouncerCard.Spotlight }, arrangement.Left);
        Assert.Equal(new[] { AnnouncerCard.TalkingPoints }, arrangement.Right);
        EveryCardOnce(arrangement);
    }

    [Fact]
    public void Unknown_cards_and_cards_named_twice_never_throw_and_every_card_is_there_once()
    {
        var arrangement = AnnouncerColumns.Parse("L=order,order,nonsense,TALK;R=order,spotlight;H=talk;Q=summary");

        Assert.Equal(new[] { AnnouncerCard.RunningOrder, AnnouncerCard.TalkingPoints }, arrangement.Left);
        Assert.Equal(new[] { AnnouncerCard.Spotlight, AnnouncerCard.LastRaceSummary }, arrangement.Right);
        Assert.Empty(arrangement.Hidden);
        EveryCardOnce(arrangement);
    }

    [Fact]
    public void Every_card_hidden_in_a_saved_string_is_the_default()
    {
        Assert.True(AnnouncerColumns.Parse("L=;R=;H=order,talk,spotlight,summary").SameAs(Default));
    }

    [Fact]
    public void Move_to_the_other_column_puts_the_card_at_its_end()
    {
        var moved = AnnouncerColumns.MoveTo(Default, AnnouncerCard.RunningOrder, CardColumn.Right);

        Assert.Equal(new[] { AnnouncerCard.Spotlight }, moved.Left);
        Assert.Equal(new[] { AnnouncerCard.TalkingPoints, AnnouncerCard.LastRaceSummary, AnnouncerCard.RunningOrder }, moved.Right);
        EveryCardOnce(moved);
    }

    [Fact]
    public void Move_to_its_own_column_changes_nothing()
    {
        Assert.Same(Default, AnnouncerColumns.MoveTo(Default, AnnouncerCard.Spotlight, CardColumn.Left));
    }

    [Fact]
    public void Move_up_and_down_swap_within_the_column_and_stop_at_the_ends()
    {
        Assert.False(AnnouncerColumns.CanMoveUp(Default, AnnouncerCard.RunningOrder));
        Assert.True(AnnouncerColumns.CanMoveDown(Default, AnnouncerCard.RunningOrder));
        Assert.False(AnnouncerColumns.CanMoveDown(Default, AnnouncerCard.Spotlight));

        var down = AnnouncerColumns.MoveDown(Default, AnnouncerCard.RunningOrder);
        Assert.Equal(new[] { AnnouncerCard.Spotlight, AnnouncerCard.RunningOrder }, down.Left);
        Assert.Equal(Default.Right, down.Right);

        var up = AnnouncerColumns.MoveUp(down, AnnouncerCard.RunningOrder);
        Assert.True(up.SameAs(Default));

        Assert.Same(Default, AnnouncerColumns.MoveUp(Default, AnnouncerCard.RunningOrder));
        Assert.Same(Default, AnnouncerColumns.MoveDown(Default, AnnouncerCard.LastRaceSummary));
    }

    [Fact]
    public void A_hidden_card_cannot_move_up_or_down()
    {
        var hidden = AnnouncerColumns.Hide(Default, AnnouncerCard.Spotlight);

        Assert.False(AnnouncerColumns.CanMoveUp(hidden, AnnouncerCard.Spotlight));
        Assert.False(AnnouncerColumns.CanMoveDown(hidden, AnnouncerCard.Spotlight));
    }

    [Fact]
    public void Hide_then_show_puts_the_card_back_in_its_default_column_at_the_end()
    {
        var moved = AnnouncerColumns.MoveDown(AnnouncerColumns.MoveTo(Default, AnnouncerCard.TalkingPoints, CardColumn.Left), AnnouncerCard.RunningOrder);
        var hidden = AnnouncerColumns.Hide(moved, AnnouncerCard.TalkingPoints);

        Assert.Equal(new[] { AnnouncerCard.TalkingPoints }, hidden.Hidden);
        Assert.DoesNotContain(AnnouncerCard.TalkingPoints, hidden.Left);

        var shown = AnnouncerColumns.Show(hidden, AnnouncerCard.TalkingPoints);
        Assert.Equal(new[] { AnnouncerCard.LastRaceSummary, AnnouncerCard.TalkingPoints }, shown.Right);
        Assert.Empty(shown.Hidden);
        EveryCardOnce(shown);
    }

    [Fact]
    public void The_last_card_shown_cannot_be_hidden()
    {
        var one = Default;
        foreach (var card in new[] { AnnouncerCard.TalkingPoints, AnnouncerCard.Spotlight, AnnouncerCard.LastRaceSummary })
        {
            one = AnnouncerColumns.Hide(one, card);
        }

        Assert.Equal(new[] { AnnouncerCard.RunningOrder }, one.Left);
        Assert.False(AnnouncerColumns.CanHide(one, AnnouncerCard.RunningOrder));
        Assert.Same(one, AnnouncerColumns.Hide(one, AnnouncerCard.RunningOrder));
        Assert.Same(one, AnnouncerColumns.MoveTo(one, AnnouncerCard.RunningOrder, CardColumn.Hidden));
    }

    [Fact]
    public void An_empty_column_is_not_shown_and_the_line_cannot_be_dragged()
    {
        var allLeft = AnnouncerColumns.MoveTo(AnnouncerColumns.MoveTo(Default, AnnouncerCard.TalkingPoints, CardColumn.Left), AnnouncerCard.LastRaceSummary, CardColumn.Left);

        Assert.Equal((true, false), AnnouncerColumns.ColumnsShown(allLeft));
        Assert.False(AnnouncerColumns.CanDrag(allLeft));
        Assert.True(AnnouncerColumns.CanDrag(Default));
    }

    [Theory]
    [InlineData(double.NaN, 0.5)]
    [InlineData(double.PositiveInfinity, 0.5)]
    [InlineData(double.NegativeInfinity, 0.5)]
    [InlineData(0.0, 0.25)]
    [InlineData(-3.0, 0.25)]
    [InlineData(0.4, 0.4)]
    [InlineData(0.9, 0.75)]
    public void The_share_is_kept_between_a_quarter_and_three_quarters(double share, double kept)
    {
        Assert.Equal(kept, AnnouncerColumns.ClampShare(share), 6);
    }

    [Fact]
    public void Widths_follow_the_share_and_add_up_to_the_room()
    {
        Assert.Equal((500, 500), AnnouncerColumns.Widths(1000, 0.5, 200, 200));
        Assert.Equal((300, 700), AnnouncerColumns.Widths(1000, 0.3, 200, 200));
        Assert.Equal((750, 250), AnnouncerColumns.Widths(1000, 0.9, 200, 200));
    }

    [Fact]
    public void Widths_never_go_under_a_columns_least_while_there_is_room_for_both()
    {
        // At a quarter the left would be 250, but its cards need 400.
        Assert.Equal((400, 600), AnnouncerColumns.Widths(1000, 0.25, 400, 200));

        // At three quarters the right would be 250, but its cards need 350.
        Assert.Equal((650, 350), AnnouncerColumns.Widths(1000, 0.75, 200, 350));
    }

    [Fact]
    public void Too_little_room_for_both_and_each_gives_up_the_same_part_of_its_least()
    {
        var (left, right) = AnnouncerColumns.Widths(600, 0.5, 600, 300);

        Assert.Equal(600, left + right);
        Assert.Equal(400, left);
    }

    [Fact]
    public void A_drag_stops_at_the_leasts_and_at_the_quarter_marks()
    {
        Assert.Equal(0.4, AnnouncerColumns.ShareFromDrag(1000, 400, 200, 200, 0.5), 6);

        // Past what the right column's cards need: stops there.
        Assert.Equal(0.7, AnnouncerColumns.ShareFromDrag(1000, 900, 200, 300, 0.5), 6);

        // Under what the left needs: stops there.
        Assert.Equal(0.3, AnnouncerColumns.ShareFromDrag(1000, 100, 300, 200, 0.5), 6);

        // Past three quarters with small leasts: stops at three quarters.
        Assert.Equal(0.75, AnnouncerColumns.ShareFromDrag(1000, 990, 10, 10, 0.5), 6);

        // No room for both: the share doesn't move.
        Assert.Equal(0.6, AnnouncerColumns.ShareFromDrag(500, 100, 300, 300, 0.6), 6);
    }

    [Fact]
    public void Only_the_running_order_and_the_talking_points_take_the_height_left()
    {
        Assert.True(AnnouncerColumns.Fills(AnnouncerCard.RunningOrder));
        Assert.True(AnnouncerColumns.Fills(AnnouncerCard.TalkingPoints));
        Assert.False(AnnouncerColumns.Fills(AnnouncerCard.Spotlight));
        Assert.False(AnnouncerColumns.Fills(AnnouncerCard.LastRaceSummary));
    }
}
