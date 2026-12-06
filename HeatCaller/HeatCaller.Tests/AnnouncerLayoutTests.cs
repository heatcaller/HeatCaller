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

    [Fact]
    public void The_earpiece_line_says_why_it_takes_the_output_for_the_speakers()
    {
        var why = EarRules.WhyNotUsable(Speakers.Id, new[] { Speakers, EarDevice }, Speakers.Id);

        Assert.Equal("This is Windows' default output, where HeatCaller's voice plays, so the room would hear the nudges. Pick another output, or make the speakers the default in Windows.", why);
    }
}
