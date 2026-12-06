namespace HeatCaller;

/// <summary>
/// The Announcer window's arranged columns (plans/announcer-layout-plan.md,
/// section 3): the four cards in two columns, the line between them, the
/// menu on each card that moves it, and the two settings that keep it.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "build 2 with customizable column"): see
/// AnnouncerCardColumns. The cards are the ones BuildLayout always made, moved into
/// the columns, never made again: their hooks, sizes and tests stay theirs.
/// </remarks>
public sealed partial class AnnouncerControl
{
    // The menu's words, as they read on screen.
    internal const string MoveLeftCaption = "Move to Left Column";
    internal const string MoveRightCaption = "Move to Right Column";
    internal const string MoveUpCaption = "Move Up";
    internal const string MoveDownCaption = "Move Down";
    internal const string HideCardCaption = "Hide This Card";
    internal const string ShowHiddenCaption = "Show Hidden Cards";
    internal const string PutCardsBackCaption = "Put the Cards Back";

    private AnnouncerCardColumns? _columns;
    private readonly Dictionary<AnnouncerCard, ContextMenuStrip> _cardMenus = new();
    private ContextMenuStrip? _gearMenu;

    /// <summary>A card's name, as its menu and Show Hidden Cards say it.</summary>
    internal static string CardName(AnnouncerCard card) => card switch
    {
        AnnouncerCard.RunningOrder => "Running order",
        AnnouncerCard.TalkingPoints => "Talking points",
        AnnouncerCard.Spotlight => "Spotlight",
        _ => "Last race summary",
    };

    /// <summary>The columns, with the cards BuildLayout made, arranged as this PC last left them.</summary>
    private AnnouncerCardColumns BuildColumns(Section order, Section talk, Section spotlight, Section summary)
    {
        var cards = new Dictionary<AnnouncerCard, Section>
        {
            [AnnouncerCard.RunningOrder] = order,
            [AnnouncerCard.TalkingPoints] = talk,
            [AnnouncerCard.Spotlight] = spotlight,
            [AnnouncerCard.LastRaceSummary] = summary,
        };

        // How narrow each card can be: what the page's columns always kept
        // (the old SideWidth) - the running order's headings, the spotlight
        // picker's longest name, Clear Points, and each caption whole.
        var leasts = new Dictionary<AnnouncerCard, Func<int>>
        {
            [AnnouncerCard.RunningOrder] = () => Math.Max(GridHeadingsWidth(), order.CaptionWidth) + Section.Inset.Horizontal,
            [AnnouncerCard.TalkingPoints] = () => Math.Max(UiLayout.WidthFor(ClearPointsCaption) + UiLayout.ButtonGap, talk.CaptionWidth) + Section.Inset.Horizontal,
            [AnnouncerCard.Spotlight] = () => Math.Max(SpotlightPickerWidth(), spotlight.CaptionWidth) + Section.Inset.Horizontal,
            [AnnouncerCard.LastRaceSummary] = () => _lblSummaryCaption.GetPreferredSize(Size.Empty).Width + Section.Inset.Horizontal,
        };

        var columns = new AnnouncerCardColumns(cards, leasts)
        {
            Arrangement = AnnouncerColumns.Parse(_settings?.AnnouncerCards),
            Share = _settings?.AnnouncerColumnShare ?? AnnouncerColumns.DefaultShare,
        };

        columns.ShareChanged += () => SaveColumns(columns.Arrangement, columns.Share);

        foreach (var (card, section) in cards)
        {
            var menu = new ContextMenuStrip();
            AppTheme.StyleContextMenu(menu);
            menu.Opening += (_, _) => FillCardMenu(menu, card);
            section.ContextMenuStrip = menu;
            _cardMenus[card] = menu;
        }

        // The summary's caption is the page's own label, not the card's: a
        // right-click on it reaches the card's menu the same way.
        Disposed += (_, _) =>
        {
            foreach (var menu in _cardMenus.Values)
            {
                menu.Dispose();
            }

            _gearMenu?.Dispose();
        };

        _columns = columns;
        return columns;
    }

    /// <summary>A card's menu, as things stand when it opens.</summary>
    private void FillCardMenu(ContextMenuStrip menu, AnnouncerCard card)
    {
        menu.Items.Clear();

        if (_columns is not { } columns)
        {
            return;
        }

        var now = columns.Arrangement;
        var column = now.ColumnOf(card);

        var other = column == CardColumn.Left ? CardColumn.Right : CardColumn.Left;
        menu.Items.Add(Item(other == CardColumn.Left ? MoveLeftCaption : MoveRightCaption, true,
            () => Arrange(AnnouncerColumns.MoveTo(now, card, other))));
        menu.Items.Add(Item(MoveUpCaption, AnnouncerColumns.CanMoveUp(now, card),
            () => Arrange(AnnouncerColumns.MoveUp(now, card))));
        menu.Items.Add(Item(MoveDownCaption, AnnouncerColumns.CanMoveDown(now, card),
            () => Arrange(AnnouncerColumns.MoveDown(now, card))));
        menu.Items.Add(Item(HideCardCaption, AnnouncerColumns.CanHide(now, card),
            () => Arrange(AnnouncerColumns.Hide(now, card))));
        menu.Items.Add(new ToolStripSeparator());
        AddComeBackItems(menu.Items);
    }

    /// <summary>Show Hidden Cards and Put the Cards Back: on every card's menu and on the settings button's.</summary>
    private void AddComeBackItems(ToolStripItemCollection items)
    {
        if (_columns is not { } columns)
        {
            return;
        }

        var now = columns.Arrangement;
        var hidden = new ToolStripMenuItem(ShowHiddenCaption) { Enabled = now.Hidden.Count > 0 };

        foreach (var card in now.Hidden)
        {
            hidden.DropDownItems.Add(Item(CardName(card), true, () => Arrange(AnnouncerColumns.Show(columns.Arrangement, card))));
        }

        items.Add(hidden);

        var asBuilt = now.SameAs(AnnouncerColumns.Default) && columns.Share.Equals(AnnouncerColumns.DefaultShare);
        items.Add(Item(PutCardsBackCaption, !asBuilt, PutCardsBack));
    }

    private static ToolStripMenuItem Item(string text, bool enabled, Action click)
    {
        var item = new ToolStripMenuItem(text) { Enabled = enabled };
        item.Click += (_, _) => click();
        return item;
    }

    /// <summary>The settings button's menu: Co-announcer Settings, then the cards' way back.</summary>
    private void ShowGearMenu()
    {
        if (_gearMenu is null)
        {
            _gearMenu = new ContextMenuStrip();
            AppTheme.StyleContextMenu(_gearMenu);
        }

        _gearMenu.Items.Clear();
        _gearMenu.Items.Add(Item(SettingsWindowTitle, true, () => OpenCoAnnouncerSettings(CoAnnouncerPart.Mic)));
        _gearMenu.Items.Add(new ToolStripSeparator());
        AddComeBackItems(_gearMenu.Items);
        _gearMenu.Show(_btnSettings, new Point(0, _btnSettings.Height));
    }

    /// <summary>Moves the cards and keeps where they went.</summary>
    internal void Arrange(AnnouncerArrangement arrangement)
    {
        if (_columns is not { } columns)
        {
            return;
        }

        columns.Arrangement = arrangement;
        SaveColumns(columns.Arrangement, columns.Share);
    }

    /// <summary>Put the Cards Back: the page as it was built, the line in the middle.</summary>
    internal void PutCardsBack()
    {
        if (_columns is not { } columns)
        {
            return;
        }

        columns.Arrangement = AnnouncerColumns.Default;
        columns.Share = AnnouncerColumns.DefaultShare;
        SaveColumns(columns.Arrangement, columns.Share);
    }

    private void SaveColumns(AnnouncerArrangement arrangement, double share)
    {
        if (_settings is not { } settings)
        {
            return;
        }

        var cards = AnnouncerColumns.Write(arrangement);
        if (settings.AnnouncerCards == cards && settings.AnnouncerColumnShare.Equals(share))
        {
            return;
        }

        settings.AnnouncerCards = cards;
        settings.AnnouncerColumnShare = share;
        settings.Save();
    }

    // ---- For tests ----------------------------------------------------------

    internal AnnouncerCardColumns? ColumnsNow => _columns;

    /// <summary>A card's own control, for tests.</summary>
    internal Section CardNow(AnnouncerCard card) => (Section)_columns!.Controls.Cast<Control>()
        .Single(c => ReferenceEquals(c, card switch
        {
            AnnouncerCard.RunningOrder => _orderCard,
            AnnouncerCard.TalkingPoints => _talkCard,
            AnnouncerCard.Spotlight => _spotlightCard,
            _ => _summaryCard,
        }));

    /// <summary>A card's menu as it would open now, for tests: each item's words and whether it can be picked.</summary>
    internal IReadOnlyList<(string Text, bool Enabled)> CardMenuNow(AnnouncerCard card)
    {
        var menu = _cardMenus[card];
        FillCardMenu(menu, card);
        return menu.Items.OfType<ToolStripMenuItem>().Select(i => (i.Text ?? string.Empty, i.Enabled)).ToList();
    }

    /// <summary>Picks an item on a card's menu, as a click would, for tests.</summary>
    internal void PickOnCardMenu(AnnouncerCard card, string text)
    {
        var menu = _cardMenus[card];
        FillCardMenu(menu, card);
        menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == text).PerformClick();
    }
}
