using System.Collections.Concurrent;

namespace HeatCaller;

/// <summary>
/// What plain-text labels and buttons measured to, shared by every one in
/// the app: the same caption in the same face, asked at the same size, is
/// measured once and remembered.
///
/// WHY (19 Nov 2026): layout asks a label or a button its size many times
/// over, and Windows' own controls measure their text afresh nearly every
/// time - and a new window's controls always do. A CPU profile of Driver
/// Profile's opening had 62% of it in Label's own measure (its field
/// grids' captions); Broadcast's had two thirds in Button's (the announcer
/// strip's row of buttons, laid out again each time a line on it changed).
/// The captions are the same every time.
///
/// The key is everything the measure reads: the text, font, padding, least
/// and most sizes, the screen's DPI and the drawing settings. A control
/// with an image is measured as Windows measures it, every time.
/// </summary>
internal static class RememberedSizes
{
    private const int Kept = 8192;

    private readonly record struct LabelKey(
        string Text, Font Font, Padding Padding, Size Least, Size Most, Size Asked, int Dpi,
        FlatStyle Flat, BorderStyle Border, ContentAlignment Align, bool Mnemonic, bool Ellipsis, bool Compatible,
        RightToLeft RightToLeft);

    private readonly record struct ButtonKey(
        string Text, Font Font, Padding Padding, Size Least, Size Most, Size Asked, int Dpi,
        FlatStyle Flat, int BorderSize, bool Checked, ContentAlignment Align, TextImageRelation Relation,
        bool Mnemonic, bool Ellipsis, bool Compatible, RightToLeft RightToLeft, AutoSizeMode Mode, Size Grown,
        bool IsDefault);

    private static readonly ConcurrentDictionary<LabelKey, Size> Labels = new();
    private static readonly ConcurrentDictionary<ButtonKey, Size> Buttons = new();

    /// <summary>
    /// <paramref name="label"/>'s preferred size at <paramref name="proposedSize"/>;
    /// <paramref name="measure"/> is the label's own (base.GetPreferredSize),
    /// asked only when it has to be.
    /// </summary>
    public static Size Of(Label label, Size proposedSize, Func<Size> measure)
    {
        if (label.Image is not null || label.ImageList is not null || !HasTakenItsFont(label))
        {
            return measure();
        }

        var key = new LabelKey(label.Text ?? string.Empty, label.Font, label.Padding, label.MinimumSize, label.MaximumSize,
            proposedSize, label.DeviceDpi, label.FlatStyle, label.BorderStyle, label.TextAlign, label.UseMnemonic,
            label.AutoEllipsis, label.UseCompatibleTextRendering, label.RightToLeft);

        return Remember(Labels, key, measure);
    }

    /// <summary>The same for a button - see MeasuredButton, which knows whether it is the form's default.</summary>
    internal static Size Of(Button button, bool isDefault, Size proposedSize, Func<Size> measure)
    {
        if (button.Image is not null || button.ImageList is not null || button.BackgroundImage is not null || !HasTakenItsFont(button))
        {
            return measure();
        }

        // A button left to grow only is never measured smaller than it is.
        var grown = button.AutoSizeMode == AutoSizeMode.GrowAndShrink ? Size.Empty : button.Size;

        var key = new ButtonKey(button.Text ?? string.Empty, button.Font, button.Padding, button.MinimumSize, button.MaximumSize,
            proposedSize, button.DeviceDpi, button.FlatStyle, button.FlatAppearance.BorderSize,
            !button.FlatAppearance.CheckedBackColor.IsEmpty, button.TextAlign, button.TextImageRelation, button.UseMnemonic,
            button.AutoEllipsis, button.UseCompatibleTextRendering, button.RightToLeft, button.AutoSizeMode, grown, isDefault);

        return Remember(Buttons, key, measure);
    }

    /// <summary>
    /// The font each control measured through here last took in its own
    /// OnFontChanged - see HasTakenItsFont. Weak, so a closed window's
    /// controls are not kept alive by it.
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, Font> FontsTaken = new();

    /// <summary>
    /// Notes that <paramref name="control"/> has taken the font it has now:
    /// called as it is made, and at the end of its OnFontChanged.
    /// </summary>
    internal static void TookFont(Control control) => FontsTaken.AddOrUpdate(control, control.Font);

    /// <summary>
    /// Whether what <paramref name="control"/> measures now is in the font it
    /// says it has - and so can be remembered under that font.
    ///
    /// WHY (30 Nov 2026, Asher: the layout test's "Status:" needs 22px tall
    /// and has 19px on the Connection page): a control that wears its
    /// parent's font reports the parent's new font the moment the parent's
    /// changes, but Windows' own measure still answers in the old one until
    /// the font change has reached the control itself. Anything that lays a
    /// page out from inside the page's own font change - TextSize.Apply,
    /// from a FontChanged handler, lines the captions up and so lays the
    /// grids out - measured captions in that gap. They answered in Segoe UI
    /// 9pt (15px tall), and that was remembered under Barlow 11.5pt for the
    /// rest of the run: "Status:" was measured 15px tall in every window
    /// after, its row was worked out too short, and the caption was squeezed
    /// to 19px of the 22 it needs - and at 150% and 200% to 24 of 32 and 29
    /// of 42, its last letters cut off along the bottom. The layout test
    /// asked through the same remembered size and saw nothing wrong, except
    /// when the cache had let everything go between building the page and
    /// checking it, which is why it failed once in a while in a full run.
    /// Measured in that gap, a size is used but not remembered.
    /// </summary>
    private static bool HasTakenItsFont(Control control) =>
        !_fresh && FontsTaken.TryGetValue(control, out var taken) && Equals(taken, control.Font);

    /// <summary>On this thread, inside Fresh: everything is measured, nothing remembered or looked up.</summary>
    [ThreadStatic]
    private static bool _fresh;

    /// <summary>
    /// Measures afresh on this thread until disposed - for the layout check,
    /// which must see what a control really needs, not what was remembered.
    ///
    /// WHY (30 Nov 2026, Asher): the check asked through the same remembered
    /// sizes as the page, so a size remembered wrong (see HasTakenItsFont)
    /// fooled both alike, and "Status:" was cut off at every start with the
    /// check passing.
    /// </summary>
    internal static IDisposable Fresh()
    {
        var was = _fresh;
        _fresh = true;
        return new Restore(was);
    }

    private sealed class Restore(bool was) : IDisposable
    {
        public void Dispose() => _fresh = was;
    }

    private static Size Remember<TKey>(ConcurrentDictionary<TKey, Size> sizes, TKey key, Func<Size> measure)
        where TKey : notnull
    {
        if (sizes.TryGetValue(key, out var known))
        {
            return known;
        }

        if (sizes.Count > Kept)
        {
            sizes.Clear();
        }

        var size = measure();
        sizes[key] = size;
        return size;
    }
}

/// <summary>
/// A Label that measures through RememberedSizes - for the captions and
/// hints the layout kit makes in every window. Otherwise a Label.
/// </summary>
internal class MeasuredLabel : Label
{
    public MeasuredLabel() => RememberedSizes.TookFont(this);

    /// <summary>Its own font change done: what it measures from now on is in this font - see RememberedSizes.HasTakenItsFont.</summary>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        RememberedSizes.TookFont(this);
    }

    public override Size GetPreferredSize(Size proposedSize) =>
        RememberedSizes.Of(this, proposedSize, () => base.GetPreferredSize(proposedSize));
}

/// <summary>
/// A Button that measures through RememberedSizes - for a row of buttons
/// laid out again and again (the announcer strip). Otherwise a Button.
/// </summary>
internal class MeasuredButton : Button
{
    public MeasuredButton() => RememberedSizes.TookFont(this);

    /// <summary>See MeasuredLabel.OnFontChanged.</summary>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        RememberedSizes.TookFont(this);
    }

    public override Size GetPreferredSize(Size proposedSize) =>
        RememberedSizes.Of(this, IsDefault, proposedSize, () => base.GetPreferredSize(proposedSize));
}
