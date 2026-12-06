using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The 2.0 Announcer screen's new layout (plans/announcer-layout-plan.md,
/// 6 Dec 2026, Asher: "build 2 with customizable column"): Co-announcer
/// Settings and its chips, the ask bar, the banner and the arranged columns.
/// </summary>
public class AnnouncerLayoutTests
{
    private static readonly SoundDevice Speakers = new("spk", "Speakers");
    private static readonly SoundDevice EarDevice = new("ear", "Earpiece");

    internal sealed class StillMic : IMicSource
    {
        public int SampleRate => 16000;

        public event Action<float[]>? FrameReady;

        public event Action? Lost;

        public void Push() => FrameReady?.Invoke(new float[320]);

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public void Gone() => Lost?.Invoke();

        public void Dispose()
        {
        }
    }

    internal static BoothEar Ear(string earId, string? speakersId = "spk") =>
        new(
            text => Task.FromResult(System.Text.Encoding.UTF8.GetBytes(text)),
            (_, _, _) => Task.CompletedTask,
            () => new[] { Speakers, EarDevice },
            () => speakersId,
            () => DateTime.UtcNow)
        {
            EarId = earId,
        };

    /// <summary>The page as MainForm builds it: the parts handed in as init properties, so the rows are made at the first refresh.</summary>
    internal static AnnouncerControl BuiltLikeMainForm(BoothEar? ear, BoothMic? mic, AppSettings settings, HumanHearing? hearing = null)
    {
        var profiles = ProfileStore.Load();
        return new AnnouncerControl(
            new RaceTiming(new RaceControlSession()),
            profiles,
            SessionHistoryStore.FromSessions(new List<SessionRecord>()),
            DayScheduleStore.Load(),
            new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
            commentary: null,
            settings: settings,
            undo: new UndoService())
        {
            NextRaces = () => new[] { new UpcomingRace("Heat 4", new[] { "A", "B" }, OnTrack: false) },
            SayToRoom = _ => true,
            Earpiece = ear,
            Mic = mic,
            Hearing = hearing,
        };
    }

    // ---- Step 2: Co-announcer Settings and the chips ----------------------

    [Fact]
    public void The_mic_status_and_its_dot_come_from_one_rule()
    {
        Assert.Equal(new ChipStatus("Not listening.", ChipLevel.Off), MicWords.Status(MicMode.Off, true, false, false, false, false));
        Assert.Equal(ChipLevel.Check, MicWords.Status(MicMode.Headset, micPicked: false, false, false, false, false).Level);
        Assert.Equal(ChipLevel.Check, MicWords.Status(MicMode.Headset, true, unplugged: true, false, false, false).Level);
        Assert.Equal(ChipLevel.Check, MicWords.Status(MicMode.Headset, true, false, false, letGo: true, false).Level);
        Assert.Equal(new ChipStatus("Listening.", ChipLevel.Fine), MicWords.Status(MicMode.Headset, true, false, false, false, false));

        // The mark is the same line, word for word.
        Assert.Equal("Hearing you.", MicWords.Mark(MicMode.Headset, true, false, true, false, false));
    }

    [Fact]
    public void The_rows_go_into_the_settings_groups_at_the_first_refresh_and_their_hooks_work_with_the_window_never_opened()
    {
        var source = new StillMic();
        var (groupsBefore, chipsBefore, micChipBefore, micChipAfter, groupsFilled, windowMade) = StaThread.Run(() =>
        {
            using var mic = new BoothMic(_ => source, () => new EnergyTalkDetector());
            using var page = BuiltLikeMainForm(Ear(EarDevice.Id), mic, new AppSettings { CoAnnouncerMicId = "mic", CoAnnouncerEarId = EarDevice.Id });

            var before = page.SettingsGroups.Sum(g => g.Controls.Count);
            var chips = page.ChipsShown;
            page.RefreshBooth();
            var micBefore = page.ChipsNow.Mic.Level;

            // The mic's hook (StateChanged) is made with the row: picking a mode moves the chip.
            mic.Use(MicMode.Headset, "mic");
            var micAfter = page.ChipsNow.Mic;

            var filled = page.SettingsGroups.Take(2).All(g => g.Controls.Count > 1);
            return (before, chips, micBefore, micAfter, filled, page.SettingsWindow is not null);
        }, TimeSpan.FromMinutes(2), () => "the settings rows");

        // Only the four captions before the first refresh.
        Assert.Equal(4, groupsBefore);
        Assert.Equal((false, false, false), chipsBefore);
        Assert.Equal(ChipLevel.Off, micChipBefore);
        Assert.NotEqual(ChipLevel.Off, micChipAfter.Level);
        Assert.NotEqual("Not listening.", micChipAfter.Line);
        Assert.True(groupsFilled);
        Assert.False(windowMade);
    }

    [Fact]
    public void An_earpiece_that_is_the_speakers_shows_an_amber_chip_with_the_new_line()
    {
        var chip = StaThread.Run(() =>
        {
            using var page = BuiltLikeMainForm(Ear(EarDevice.Id, speakersId: EarDevice.Id), null, new AppSettings { CoAnnouncerEarId = EarDevice.Id });
            page.RefreshBooth();
            return page.ChipsNow.Earpiece;
        }, TimeSpan.FromMinutes(2), () => "the earpiece chip");

        Assert.Equal(ChipLevel.Check, chip.Level);
        Assert.Equal(EarRules.SpeakersLine, chip.Line);
    }

    [Fact]
    public void No_earpiece_picked_is_a_gray_chip_and_a_part_this_pc_lacks_has_no_chip_or_group()
    {
        var (chip, shown, micGroupShown) = StaThread.Run(() =>
        {
            using var page = BuiltLikeMainForm(Ear(string.Empty), null, new AppSettings());
            page.RefreshBooth();
            return (page.ChipsNow.Earpiece, page.ChipsShown, page.SettingsGroups[0].Visible);
        }, TimeSpan.FromMinutes(2), () => "the gray chip");

        Assert.Equal(ChipLevel.Off, chip.Level);
        Assert.Equal((false, true, false), shown);
        Assert.False(micGroupShown);
    }

    [Fact]
    public void A_chip_opens_the_window_once_and_closing_hides_it_and_keeps_the_rows()
    {
        var (sameWindow, hiddenAfterClose, disposedAfterClose, groupsInWindow, title) = StaThread.Run(() =>
        {
            using var host = new Form();
            var page = BuiltLikeMainForm(Ear(EarDevice.Id), null, new AppSettings { CoAnnouncerEarId = EarDevice.Id });
            host.Controls.Add(page);
            page.RefreshBooth();

            page.OpenCoAnnouncerSettings(CoAnnouncerPart.Earpiece);
            var first = page.SettingsWindow!;
            var inWindow = page.SettingsGroups.All(g => g.FindForm() == first);
            first.Close();
            var hidden = !first.Visible;
            var disposed = first.IsDisposed;

            page.OpenCoAnnouncerSettings(CoAnnouncerPart.Mic);
            var same = ReferenceEquals(first, page.SettingsWindow);
            var text = first.Text;
            first.Hide();
            return (same, hidden, disposed, inWindow, text);
        }, TimeSpan.FromMinutes(2), () => "the settings window");

        Assert.True(sameWindow);
        Assert.True(hiddenAfterClose);
        Assert.False(disposedAfterClose);
        Assert.True(groupsInWindow);
        Assert.Equal("Co-announcer Settings", title);
    }

    [Fact]
    public void The_room_switch_in_the_settings_and_the_one_on_the_screen_stay_in_step()
    {
        var settings = new AppSettings();
        var (afterSetting, savedAfterSetting) = StaThread.Run(() =>
        {
            using var page = BuiltLikeMainForm(Ear(EarDevice.Id), null, settings);
            page.RefreshBooth();
            page.TickRoomSwitchInSettings(true);
            return (page.BoothTalksToRoomTicked, settings.CoAnnouncerTalksToRoom);
        }, TimeSpan.FromMinutes(2), () => "the room switches");

        Assert.True(afterSetting);
        Assert.True(savedAfterSetting);
    }

    // ---- Step 3: the ask bar -------------------------------------------------

    [Fact]
    public void Asking_the_chips_the_room_switch_and_the_gear_are_in_the_ask_bar_not_on_the_card()
    {
        var source = new StillMic();
        var (inBar, onCardBefore, chatOnPage) = StaThread.Run(() =>
        {
            using var mic = new BoothMic(_ => source, () => new EnergyTalkDetector());
            using var page = BuiltLikeMainForm(Ear(EarDevice.Id), mic, new AppSettings { CoAnnouncerMicId = "mic", CoAnnouncerEarId = EarDevice.Id, CoAnnouncerMicMode = MicMode.Headset });
            var before = page.ChatButtonOnCard;
            page.RefreshBooth();
            return (page.AskBarParts.All(page.InAskBar), before, page.ChatButtonOnCard);
        }, TimeSpan.FromMinutes(2), () => "the ask bar");

        Assert.True(inBar);
        Assert.False(onCardBefore);
        Assert.True(chatOnPage);
    }

    [Fact]
    public void Talkback_without_a_mic_points_to_the_settings_window_not_above()
    {
        var talkback = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "AnnouncerControl.Talkback.cs"));

        Assert.Contains("\"Pick a mic in Co-announcer Settings to use talkback.\"", talkback);
        Assert.DoesNotContain("\"Pick a mic above to use talkback.\"", talkback);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }

    // ---- Step 4: the banner ------------------------------------------------

    [Fact]
    public void Every_look_reads_on_the_banner_at_four_and_a_half_to_one()
    {
        var weak = Looks.All
            .Select(l => (l.Name, Look: Looks.Resolve(l)))
            .Select(x => (x.Name,
                Text: Looks.Contrast(BannerColors.Text(x.Look), BannerColors.Back(x.Look)),
                Muted: Looks.Contrast(BannerColors.Muted(x.Look), BannerColors.Back(x.Look))))
            .Where(x => x.Text < BannerColors.LeastContrast || x.Muted < BannerColors.LeastContrast)
            .Select(x => $"{x.Name}: text {x.Text:0.00}, muted {x.Muted:0.00}")
            .ToList();

        Assert.Empty(weak);
    }

    [Fact]
    public void Quiet_and_you_take_it_are_on_the_banner_and_it_keeps_its_height_as_lines_come_and_go_and_grows_rather_than_cut_one_off()
    {
        var (onBanner, heights, grown) = StaThread.Run(() =>
        {
            using var page = BuiltLikeMainForm(Ear(EarDevice.Id), null, new AppSettings { CoAnnouncerEarId = EarDevice.Id });
            page.RefreshBooth();
            var banner = page.BannerNow!;
            var on = page.HandsButtons.All(b => b.Parent == banner);

            var tall = new List<int>();
            foreach (var (big, small) in new[] { ("Short.", ""), ("Jake on pole, Sam two tenths back.", "And a small line under it, which wraps when the band is narrow."), ("", "") })
            {
                page.SetBannerLinesForTests(big, small);
                tall.Add(banner.GetPreferredSize(new Size(900, 0)).Height);
            }

            // A line longer than its two kept lines grows the band rather than being cut off.
            page.SetBannerLinesForTests(string.Concat(Enumerable.Repeat("A line far too long for two lines. ", 8)), "");
            var grown = banner.GetPreferredSize(new Size(900, 0)).Height;
            return (on, tall, grown);
        }, TimeSpan.FromMinutes(2), () => "the banner");

        Assert.True(onBanner);
        Assert.Single(heights.Distinct());
        Assert.True(grown > heights[0]);
    }

    // ---- Step 5: the columns you arrange ------------------------------------

    /// <summary>The page in a window of a size, laid out, with the arrangement and share given; what the test reads, worked out on the window's thread.</summary>
    private static T OnPage<T>(AppSettings settings, Func<AnnouncerControl, AnnouncerCardColumns, T> read, int width = 1400, int height = 1000)
    {
        return StaThread.Run(() =>
        {
            using var host = new Form { ClientSize = new Size(width, height) };
            var page = BuiltLikeMainForm(null, null, settings);
            page.Dock = DockStyle.Fill;
            host.Controls.Add(page);
            host.CreateControl();
            host.PerformLayout();
            var columns = page.ColumnsNow!;
            columns.PerformLayout();
            return read(page, columns);
        }, TimeSpan.FromMinutes(2), () => "the columns");
    }

    [Fact]
    public void By_default_the_order_is_over_the_spotlight_beside_the_talking_points_over_the_summary_and_the_bottom_row_ends_level()
    {
        var (order, talk, spotlight, summary, width, height) = OnPage(new AppSettings(), (page, columns) => (
            page.CardNow(AnnouncerCard.RunningOrder).Bounds,
            page.CardNow(AnnouncerCard.TalkingPoints).Bounds,
            page.CardNow(AnnouncerCard.Spotlight).Bounds,
            page.CardNow(AnnouncerCard.LastRaceSummary).Bounds,
            columns.ClientSize.Width,
            columns.ClientSize.Height));

        Assert.Equal(0, order.Left);
        Assert.True(spotlight.Top > order.Bottom);
        Assert.True(talk.Left > order.Right);
        Assert.True(summary.Top > talk.Bottom);

        // Two columns of about half the width each.
        Assert.InRange(order.Width, width / 2 - 20, width / 2 + 20);

        // The bottom row ends level, at the bottom.
        Assert.Equal(spotlight.Top, summary.Top);
        Assert.Equal(spotlight.Bottom, summary.Bottom);
        Assert.Equal(height, spotlight.Bottom);
    }

    [Fact]
    public void A_saved_arrangement_is_put_back_and_a_hidden_card_is_off_the_page()
    {
        var (arrangement, order, talk, summary) = OnPage(
            new AppSettings { AnnouncerCards = "L=order;R=talk,summary;H=spotlight" },
            (page, columns) => (columns.Arrangement, page.CardNow(AnnouncerCard.RunningOrder).Bounds,
                page.CardNow(AnnouncerCard.TalkingPoints).Bounds, page.CardNow(AnnouncerCard.LastRaceSummary).Bounds));

        Assert.Equal(new[] { AnnouncerCard.Spotlight }, arrangement.Hidden);

        // The order alone in its column takes all of its height.
        Assert.Equal(summary.Bottom, order.Bottom);
        Assert.True(talk.Left > order.Right);
    }

    [Fact]
    public void Hiding_a_card_from_its_menu_saves_it_and_it_comes_back_from_show_hidden_cards()
    {
        var settings = new AppSettings();
        var (hiddenSaved, menuAfterHide, shownSaved) = OnPage(settings, (page, columns) =>
        {
            page.PickOnCardMenu(AnnouncerCard.Spotlight, AnnouncerControl.HideCardCaption);
            var saved = settings.AnnouncerCards;
            var menu = page.CardMenuNow(AnnouncerCard.RunningOrder);

            // Show Hidden Cards lists the spotlight, by its name.
            page.Arrange(AnnouncerColumns.Show(columns.Arrangement, AnnouncerCard.Spotlight));
            return (saved, menu, settings.AnnouncerCards);
        });

        Assert.Contains("H=spotlight", hiddenSaved);
        Assert.Contains((AnnouncerControl.ShowHiddenCaption, true), menuAfterHide);
        Assert.Contains((AnnouncerControl.PutCardsBackCaption, true), menuAfterHide);
        Assert.DoesNotContain("spotlight", shownSaved.Split(';').Single(p => p.StartsWith("H=", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_last_card_shown_cant_be_hidden_and_a_card_moves_between_columns()
    {
        var (lastMenu, oneColumn, orderWidth, width) = OnPage(
            new AppSettings { AnnouncerCards = "L=order;R=;H=talk,spotlight,summary" },
            (page, columns) =>
            {
                var menu = page.CardMenuNow(AnnouncerCard.RunningOrder);
                return (menu, columns.LineBounds.IsEmpty, page.CardNow(AnnouncerCard.RunningOrder).Width, columns.ClientSize.Width);
            });

        Assert.Contains((AnnouncerControl.HideCardCaption, false), lastMenu);
        Assert.Contains((AnnouncerControl.MoveRightCaption, true), lastMenu);

        // One column: the whole width, and no line to drag.
        Assert.True(oneColumn);
        Assert.Equal(width, orderWidth);

        var settings = new AppSettings();
        var (left, right, tabs) = OnPage(settings, (page, columns) =>
        {
            page.PickOnCardMenu(AnnouncerCard.RunningOrder, AnnouncerControl.MoveRightCaption);
            var order = new[] { AnnouncerCard.Spotlight, AnnouncerCard.TalkingPoints, AnnouncerCard.LastRaceSummary, AnnouncerCard.RunningOrder }
                .Select(c => page.CardNow(c).TabIndex).ToList();
            return (columns.Arrangement.Left, columns.Arrangement.Right, order);
        });

        // Tab goes down the left column, then the right.
        Assert.Equal(tabs.OrderBy(t => t), tabs);

        Assert.Equal(new[] { AnnouncerCard.Spotlight }, left);
        Assert.Equal(new[] { AnnouncerCard.TalkingPoints, AnnouncerCard.LastRaceSummary, AnnouncerCard.RunningOrder }, right);
        Assert.StartsWith("L=spotlight;", settings.AnnouncerCards);
    }

    [Fact]
    public void Dragging_the_line_keeps_its_share_and_stops_where_the_cards_need_it()
    {
        var settings = new AppSettings();
        var (dragged, orderWidth, width, stopped, orderLeast) = OnPage(settings, (page, columns) =>
        {
            var room = columns.ClientSize.Width - AnnouncerCardColumns.Gutter;
            columns.DragLineTo((int)(room * 0.7));
            columns.PerformLayout();
            var share = settings.AnnouncerColumnShare;
            var widthNow = page.CardNow(AnnouncerCard.RunningOrder).Width;

            // Far to the left: it stops at 0.25, or where the order's headings need it.
            columns.DragLineTo(5);
            columns.PerformLayout();
            return (share, widthNow, room, page.CardNow(AnnouncerCard.RunningOrder).Width, page.CardNow(AnnouncerCard.RunningOrder).LeastHeight(1));
        });

        Assert.InRange(dragged, 0.69, 0.71);
        Assert.InRange(orderWidth, (int)(width * 0.69), (int)(width * 0.71));
        Assert.True(stopped >= (int)(width * 0.25) - 1);
        Assert.True(orderLeast > 0);

        // Read again on the next start.
        var share = OnPage(new AppSettings { AnnouncerColumnShare = dragged }, (_, columns) => columns.Share);
        Assert.Equal(dragged, share, 3);
    }

    [Fact]
    public void Put_the_cards_back_puts_the_default_and_the_middle_line_back()
    {
        var settings = new AppSettings { AnnouncerCards = "L=summary;R=order;H=talk,spotlight", AnnouncerColumnShare = 0.7 };
        var (arrangement, share, menu) = OnPage(settings, (page, columns) =>
        {
            page.PickOnCardMenu(AnnouncerCard.RunningOrder, AnnouncerControl.PutCardsBackCaption);
            return (columns.Arrangement, columns.Share, page.CardMenuNow(AnnouncerCard.RunningOrder));
        });

        Assert.True(arrangement.SameAs(AnnouncerColumns.Default));
        Assert.Equal(AnnouncerColumns.DefaultShare, share);
        Assert.Equal(AnnouncerColumns.Write(AnnouncerColumns.Default), settings.AnnouncerCards);
        Assert.Contains((AnnouncerControl.PutCardsBackCaption, false), menu);
    }

    [Theory]
    [InlineData("")]
    [InlineData("L=order,talk;R=spotlight,summary;H=")]
    [InlineData("L=order,talk,spotlight,summary;R=;H=")]
    [InlineData("L=spotlight;R=summary,order,talk;H=")]
    [InlineData("L=summary;R=spotlight;H=order,talk")]
    [InlineData("L=talk;R=order;H=spotlight,summary")]
    public void At_its_least_height_every_arrangement_fits_with_no_card_cut_or_on_another(string cards)
    {
        var problems = OnPage(new AppSettings { AnnouncerCards = cards }, (page, columns) =>
        {
            var found = new List<string>();
            var width = columns.ClientSize.Width;
            var least = columns.LeastHeight(width);

            // The columns given no more than their least: every card inside
            // them, none on another.
            columns.Height = least;
            columns.PerformLayout();

            if (columns.ClientSize.Height < least)
            {
                found.Add($"columns {columns.ClientSize.Height} under their least {least}");
            }

            var shown = AnnouncerColumns.AllCards.Where(c => columns.Arrangement.ColumnOf(c) != CardColumn.Hidden)
                .Select(c => (Card: c, Bounds: page.CardNow(c).Bounds)).ToList();

            foreach (var (card, bounds) in shown)
            {
                if (bounds.Bottom > columns.ClientSize.Height || bounds.Right > width)
                {
                    found.Add($"{card} {bounds} outside {columns.ClientSize}");
                }

                if (AnnouncerColumns.Fills(card) && bounds.Height < page.CardNow(card).LeastHeight(bounds.Width))
                {
                    found.Add($"{card} {bounds.Height} under its least");
                }

                foreach (var (other, otherBounds) in shown.Where(s => s.Card != card))
                {
                    if (bounds.IntersectsWith(otherBounds))
                    {
                        found.Add($"{card} on {other}");
                    }
                }
            }

            return found;
        }, height: 700);

        Assert.Empty(problems);
    }

    [Fact]
    public void A_card_hidden_while_the_window_is_off_screen_stays_hidden_when_it_shows()
    {
        var (hiddenShown, othersShown) = StaThread.Run(() =>
        {
            using var host = new Form { ClientSize = new Size(1400, 1000), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-5000, 0) };
            var page = BuiltLikeMainForm(null, null, new AppSettings());
            page.Dock = DockStyle.Fill;
            host.Controls.Add(page);

            // Hidden before the window is on screen, where Visible reads false.
            page.PickOnCardMenu(AnnouncerCard.Spotlight, AnnouncerControl.HideCardCaption);
            host.Show();
            Application.DoEvents();
            var result = (page.CardNow(AnnouncerCard.Spotlight).Visible, page.CardNow(AnnouncerCard.RunningOrder).Visible);
            host.Hide();
            return result;
        }, TimeSpan.FromMinutes(2), () => "the hidden card");

        Assert.False(hiddenShown);
        Assert.True(othersShown);
    }

    [Fact]
    public void No_line_says_above_where_it_now_shows_under_the_ask_bar()
    {
        Assert.DoesNotContain("above", ChatRules.PickAMic);
        Assert.DoesNotContain("above", ChatRules.PickAnEarpiece);
        Assert.DoesNotContain("above", AnnouncerControl.HearingNeedsAMic);
    }

    [Fact]
    public void The_earpiece_line_says_why_it_takes_the_output_for_the_speakers()
    {
        var why = EarRules.WhyNotUsable(Speakers.Id, new[] { Speakers, EarDevice }, Speakers.Id);

        Assert.Equal("This is Windows' default output, where HeatCaller's voice plays, so the room would hear the nudges. Pick another output, or make the speakers the default in Windows.", why);
    }
}
