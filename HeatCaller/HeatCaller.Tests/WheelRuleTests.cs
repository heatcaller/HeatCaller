namespace HeatCaller.Tests;

/// <summary>
/// Where a turn of the mouse wheel goes (WheelRule), without a window.
///
/// 30 Nov 2026, Asher: scrolling the Stream page down stopped at the
/// Camera: box, and the wheel changed the camera instead. The same was true
/// of every drop-down, number box, slider, list and table in the app but the
/// handful fixed one at a time. The rule: the wheel scrolls the page; a
/// closed drop-down never changes on it; a number, slider or time changes
/// only once clicked into with the pointer over it; a list, table or text
/// box scrolls itself once clicked into, then the page carries on.
/// </summary>
public sealed class WheelRuleTests
{
    private static WheelRule.Facts Facts(
        WheelRule.Kind kind,
        bool listOpen = false,
        bool workedIn = false,
        bool pointerOver = true,
        bool canScroll = false,
        bool hasPage = true,
        bool pageCanScroll = true,
        bool pageScrolling = false) =>
        new(kind, listOpen, workedIn, pointerOver, canScroll, hasPage, pageCanScroll, pageScrolling);

    // --- Drop-downs -----------------------------------------------------------

    [Fact]
    public void A_closed_drop_down_never_takes_the_wheel_even_once_clicked()
    {
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.DropDown)));
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.DropDown, workedIn: true)));
    }

    [Fact]
    public void A_closed_drop_down_with_no_page_round_it_still_does_not_change()
    {
        Assert.Equal(WheelRule.Goes.Nowhere, WheelRule.Decide(Facts(WheelRule.Kind.DropDown, workedIn: true, hasPage: false)));
    }

    [Fact]
    public void An_open_list_scrolls_itself()
    {
        Assert.Equal(WheelRule.Goes.Control, WheelRule.Decide(Facts(WheelRule.Kind.DropDown, listOpen: true)));
        Assert.Equal(WheelRule.Goes.Control, WheelRule.Decide(Facts(WheelRule.Kind.DropDown, listOpen: true, hasPage: false)));
    }

    // --- Numbers, sliders, faders, times --------------------------------------

    [Fact]
    public void A_number_not_clicked_into_leaves_the_wheel_to_the_page()
    {
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.Value)));
        Assert.Equal(WheelRule.Goes.Nowhere, WheelRule.Decide(Facts(WheelRule.Kind.Value, hasPage: false)));
    }

    [Fact]
    public void A_number_clicked_into_changes_on_the_wheel_with_the_pointer_over_it()
    {
        Assert.Equal(WheelRule.Goes.Control, WheelRule.Decide(Facts(WheelRule.Kind.Value, workedIn: true)));
        Assert.Equal(WheelRule.Goes.Control, WheelRule.Decide(Facts(WheelRule.Kind.Value, workedIn: true, hasPage: false)));
    }

    [Fact]
    public void A_number_clicked_into_does_not_change_with_the_pointer_somewhere_else()
    {
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.Value, workedIn: true, pointerOver: false)));
    }

    [Fact]
    public void A_number_clicked_into_earlier_does_not_take_a_scroll_already_under_way()
    {
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.Value, workedIn: true, pageScrolling: true)));
    }

    // --- Lists, tables, text boxes --------------------------------------------

    [Fact]
    public void A_list_nobody_clicked_lets_the_page_scroll()
    {
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.Scroller, canScroll: true)));
    }

    [Fact]
    public void A_list_clicked_into_scrolls_itself_until_its_end_then_the_page_carries_on()
    {
        Assert.Equal(WheelRule.Goes.Control, WheelRule.Decide(Facts(WheelRule.Kind.Scroller, workedIn: true, canScroll: true)));
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.Scroller, workedIn: true, canScroll: false)));
    }

    [Fact]
    public void A_list_scrolls_itself_when_the_page_has_nowhere_left_to_go()
    {
        Assert.Equal(WheelRule.Goes.Control, WheelRule.Decide(Facts(WheelRule.Kind.Scroller, canScroll: true, pageCanScroll: false)));

        // Neither has anywhere to go: the page's, as ever.
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.Scroller, canScroll: false, pageCanScroll: false)));
    }

    [Fact]
    public void A_list_with_no_page_round_it_keeps_the_wheel_as_it_always_did()
    {
        Assert.Equal(WheelRule.Goes.Control, WheelRule.Decide(Facts(WheelRule.Kind.Scroller, hasPage: false)));
        Assert.Equal(WheelRule.Goes.Control, WheelRule.Decide(Facts(WheelRule.Kind.Scroller, hasPage: false, canScroll: true)));
    }

    [Fact]
    public void A_list_clicked_into_earlier_does_not_take_a_scroll_already_under_way()
    {
        Assert.Equal(WheelRule.Goes.Page, WheelRule.Decide(Facts(WheelRule.Kind.Scroller, workedIn: true, canScroll: true, pageScrolling: true)));
    }

    // --- The same scroll ------------------------------------------------------

    [Fact]
    public void The_next_turn_soon_after_with_the_pointer_where_it_was_is_the_same_scroll()
    {
        var where = new Point(400, 300);

        Assert.True(WheelRule.SameScroll(1_000 + WheelRule.SameScrollMs, where, 1_000, where));
        Assert.True(WheelRule.SameScroll(1_050, new Point(403, 297), 1_000, where));
    }

    [Fact]
    public void A_pause_or_a_move_of_the_pointer_ends_the_scroll()
    {
        var where = new Point(400, 300);

        Assert.False(WheelRule.SameScroll(1_001 + WheelRule.SameScrollMs, where, 1_000, where));
        Assert.False(WheelRule.SameScroll(1_050, new Point(400 + WheelRule.SameScrollSlack + 1, 300), 1_000, where));
        Assert.False(WheelRule.SameScroll(1_050, new Point(400, 300 - WheelRule.SameScrollSlack - 1), 1_000, where));

        // The clock gone backwards is not "soon after".
        Assert.False(WheelRule.SameScroll(900, where, 1_000, where));
    }
}
