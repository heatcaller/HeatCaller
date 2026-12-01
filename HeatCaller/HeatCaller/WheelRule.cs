namespace HeatCaller;

/// <summary>
/// Where a turn of the mouse wheel goes: to the control under the pointer,
/// or to the page that scrolls round it.
///
/// WHY (30 Nov 2026, Asher): scrolling a page down with the wheel stopped
/// dead whenever the pointer came to rest over a drop-down, a number box, a
/// slider, a list or a table - and the drop-down or the number changed
/// instead, with nobody having picked anything. On the Stream page that was
/// the Camera: box, which re-points OBS at another camera. It had been
/// fixed a box at a time (the Website page's text boxes, 11 Nov; Backup and
/// Restore's list, 21 Nov; five drop-downs on Setup, bug hunt 24) and every
/// other one still took the wheel.
///
/// The rule now, for every one of them:
///
///  - The wheel scrolls the page under the pointer.
///  - A drop-down never changes on the wheel while it is closed. Click it
///    and the wheel scrolls the open list.
///  - A number box, slider, fader or time changes on the wheel only once it
///    has been clicked into, and only with the pointer over it.
///  - A list, table or text box scrolls itself once it has been clicked
///    into, up to its top or bottom, and then the page carries on. It also
///    scrolls itself when the page has nowhere left to go that way - there
///    is nothing else the turn could be for.
///  - A scroll that began on the page stays the page's: a box that was
///    clicked into earlier does not take the wheel as it slides under a
///    pointer that has not moved.
///
/// Kept here as a plain function, away from any window, so it is tested
/// without one - a hidden test window cannot be given the keyboard focus.
/// The windows side is WheelPassThrough (ControlSkins.cs).
/// </summary>
internal static class WheelRule
{
    /// <summary>What sort of control the pointer is over.</summary>
    internal enum Kind
    {
        /// <summary>A drop-down: changes what is picked.</summary>
        DropDown,

        /// <summary>A number box, slider, fader or time: changes a value.</summary>
        Value,

        /// <summary>A list, table or text box: scrolls its own rows or lines.</summary>
        Scroller,
    }

    /// <summary>Who gets the turn.</summary>
    internal enum Goes
    {
        /// <summary>The control, as Windows would have it.</summary>
        Control,

        /// <summary>The scrolling page round the control.</summary>
        Page,

        /// <summary>Nobody: there is no page to scroll, and the control is not to change.</summary>
        Nowhere,
    }

    /// <summary>
    /// What is known when the wheel turns.
    /// </summary>
    /// <param name="Kind">The sort of control.</param>
    /// <param name="ListOpen">A drop-down's list is open.</param>
    /// <param name="WorkedIn">The control has been clicked into (it has the keyboard), or is a read-only text box, which is there to be scrolled.</param>
    /// <param name="PointerOver">The pointer is over the control.</param>
    /// <param name="CanScroll">A list, table or text box still has somewhere to go the way the wheel turned.</param>
    /// <param name="HasPage">There is a scrolling page round the control.</param>
    /// <param name="PageCanScroll">That page still has somewhere to go the way the wheel turned.</param>
    /// <param name="PageScrolling">The page was being scrolled a moment ago with the pointer where it is now.</param>
    internal readonly record struct Facts(
        Kind Kind,
        bool ListOpen,
        bool WorkedIn,
        bool PointerOver,
        bool CanScroll,
        bool HasPage,
        bool PageCanScroll,
        bool PageScrolling);

    internal static Goes Decide(in Facts facts)
    {
        var elsewhere = facts.HasPage ? Goes.Page : Goes.Nowhere;

        switch (facts.Kind)
        {
            case Kind.DropDown:
                return facts.ListOpen ? Goes.Control : elsewhere;

            case Kind.Value:
                return facts.WorkedIn && facts.PointerOver && !facts.PageScrolling ? Goes.Control : elsewhere;

            default:
                // With no scrolling page round it, a list keeps the wheel as
                // it always did: scrolling it is all the turn could mean.
                if (!facts.HasPage)
                {
                    return Goes.Control;
                }

                if (facts.WorkedIn && facts.CanScroll && !facts.PageScrolling)
                {
                    return Goes.Control;
                }

                // The page is at its end that way and the list is not.
                if (!facts.PageCanScroll && facts.CanScroll)
                {
                    return Goes.Control;
                }

                return Goes.Page;
        }
    }

    /// <summary>How long after a turn of the wheel the next one still counts as the same scroll, in milliseconds.</summary>
    internal const int SameScrollMs = 400;

    /// <summary>How far the pointer may have moved, in pixels, and still be "where it was".</summary>
    internal const int SameScrollSlack = 6;

    /// <summary>
    /// Whether a turn at <paramref name="where"/> is part of the scroll the
    /// page was given at <paramref name="lastWhere"/>: soon after it, with
    /// the pointer not moved. Moving the pointer onto a box is a thing
    /// somebody meant to do, so that ends it.
    /// </summary>
    internal static bool SameScroll(long nowMs, Point where, long lastMs, Point lastWhere) =>
        nowMs >= lastMs
        && nowMs - lastMs <= SameScrollMs
        && Math.Abs(where.X - lastWhere.X) <= SameScrollSlack
        && Math.Abs(where.Y - lastWhere.Y) <= SameScrollSlack;
}
