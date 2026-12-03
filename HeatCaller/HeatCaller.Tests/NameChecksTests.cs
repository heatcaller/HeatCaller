namespace HeatCaller.Tests;

/// <summary>
/// The "heard and right" mark on a driver's name (plans/co-announcer-plan.md,
/// section 10). WHY (2 Dec 2026, Asher: "do step 2"): nothing remembered
/// which names somebody had listened to and found right, so the
/// co-announcer could not tell a checked name from a guess.
/// </summary>
public sealed class NameChecksTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    private const string Voice = "elevenlabs:abc";

    /// <summary>An ear that hears names as written, in <paramref name="voice"/>.</summary>
    private static NameEar Ear(string voice = Voice, Func<string, string>? heardAs = null) =>
        new(heardAs ?? (name => name), () => voice);

    private static DriverProfile Driver(string transponder, string name, string announcer = "", NameHeardRight? heard = null) =>
        new() { Transponder = transponder, DriverName = name, AnnouncerName = announcer, NameHeard = heard };

    private static NameHeardRight Heard(string words, string voice = Voice) =>
        NameChecks.Mark(words, voice, new DateTime(2026, 12, 2, 19, 0, 0, DateTimeKind.Utc), NameChecks.FromNameCheck);

    // ---- The mark ----------------------------------------------------------

    [Fact]
    public void A_name_heard_right_in_this_voice_counts()
    {
        var driver = Driver("4000137", "Jacques Dupont", "Zhock Doo-pon", Heard("Zhock Doo-pon"));

        Assert.True(NameChecks.IsHeardRight(driver, Ear()));
    }

    [Fact]
    public void A_new_respelling_needs_checking_again()
    {
        var driver = Driver("4000137", "Jacques Dupont", "Zhock Dupon", Heard("Zhock Doo-pon"));

        Assert.False(NameChecks.IsHeardRight(driver, Ear()));
    }

    [Fact]
    public void A_new_voice_needs_checking_again()
    {
        var driver = Driver("4000137", "Sam Bell", heard: Heard("Sam Bell"));

        Assert.False(NameChecks.IsHeardRight(driver, Ear("kokoro:am_michael")));
    }

    [Fact]
    public void A_name_the_room_now_hears_shortened_needs_checking_again()
    {
        // Heard as "Sam Bell"; with Shorten published names on, an online
        // voice now says "Sam".
        var driver = Driver("4000137", "Sam Bell", heard: Heard("Sam Bell"));

        Assert.False(NameChecks.IsHeardRight(driver, Ear(heardAs: name => name.Split(' ')[0])));
    }

    [Fact]
    public void A_name_never_checked_is_not_heard_right() =>
        Assert.False(NameChecks.IsHeardRight(Driver("4000137", "Sam Bell"), Ear()));

    [Fact]
    public void The_mark_keeps_where_and_when_it_was_checked()
    {
        var mark = NameChecks.Mark("  Sam Bell ", Voice, new DateTime(2026, 12, 2, 19, 0, 0, DateTimeKind.Utc), NameChecks.FromProfile);

        Assert.Equal("Sam Bell", mark.Heard);
        Assert.Equal(Voice, mark.Voice);
        Assert.Equal("Driver profile", mark.Where);
        Assert.Equal(2026, mark.CheckedUtc.Year);
    }

    // ---- Which voice ---------------------------------------------------------

    [Fact]
    public void Each_voice_and_engine_has_its_own_key()
    {
        var eleven = new VoiceProfile { Engine = VoiceEngine.ElevenLabs, VoiceId = "abc" };
        var otherEleven = new VoiceProfile { Engine = VoiceEngine.ElevenLabs, VoiceId = "xyz" };
        var kokoro = new VoiceProfile { Engine = VoiceEngine.Kokoro };
        var heatCaller = new VoiceProfile { Engine = VoiceEngine.HeatCaller, HeatCallerVoice = "clubhouse", HeatCallerRev = "1" };
        var retuned = new VoiceProfile { Engine = VoiceEngine.HeatCaller, HeatCallerVoice = "clubhouse", HeatCallerRev = "2" };

        var keys = new[] { eleven, otherEleven, kokoro, heatCaller, retuned }.Select(NameChecks.VoiceKey).ToList();

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("kokoro:am_michael", NameChecks.VoiceKey(kokoro));
    }

    // ---- Tonight's list and the reminder ----------------------------------

    [Fact]
    public void Tonight_lists_each_unchecked_driver_once_in_order()
    {
        var tonight = new DriverProfile?[]
        {
            Driver("1", "Mia Torres"),
            null,
            Driver("2", "Sam Bell", heard: Heard("Sam Bell")),
            Driver("3", "Lily Chen"),
            Driver("1", "Mia Torres"),
            Driver("4", string.Empty),
        };

        var left = NameChecks.NotHeardRight(tonight, Ear());

        // Driver 4 has no name but is still read as their transponder, so
        // they are on the list to check.
        Assert.Equal(new[] { "1", "3", "4" }, left.Select(d => d.Transponder));
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "1 name not checked yet. Check it now.")]
    [InlineData(4, "4 names not checked yet. Check them now.")]
    public void The_reminder_says_how_many(int count, string expected) =>
        Assert.Equal(expected, NameChecks.Reminder(count));

    [Fact]
    public void A_mark_kept_on_a_profile_is_saved()
    {
        var store = ProfileStore.Load();
        store.Upsert(Driver("4000137", "Sam Bell"));

        NameChecks.KeepOn(store, "4000137", Heard("Sam Bell"));

        var again = ProfileStore.Load().Get("4000137");
        Assert.NotNull(again?.NameHeard);
        Assert.True(NameChecks.IsHeardRight(again, Ear()));
    }

    [Fact]
    public void Keeping_a_mark_for_a_driver_who_has_gone_does_nothing()
    {
        var store = ProfileStore.Load();

        NameChecks.KeepOn(store, "nobody", Heard("Sam Bell"));

        Assert.Null(store.Get("nobody"));
    }

    // ---- Name Check's That's Right -------------------------------------

    [Fact]
    public void Thats_right_in_name_check_keeps_the_mark_and_moves_on()
    {
        var kept = new List<(string Transponder, NameHeardRight Mark)>();
        var drivers = new[] { Driver("1", "Mia Torres"), Driver("2", "Sam Bell") };

        var (heardColumn, picked) = StaThread.Run(() =>
        {
            using var form = new NameCheckForm(drivers, _ => { }, null, Ear(), (t, m) => kept.Add((t, m)));
            form.MarkThisOneRight();

            var grid = Inside(form).OfType<DataGridView>().Single();
            return ((string?)grid.Rows[0].Cells["heard"].Value, grid.SelectedRows[0].Index);
        }, TimeSpan.FromSeconds(30), () => "marking a name in the name check");

        var (transponder, mark) = Assert.Single(kept);
        Assert.Equal("1", transponder);
        Assert.Equal("Mia Torres", mark.Heard);
        Assert.Equal("Name Check", mark.Where);
        Assert.Equal("Yes", heardColumn);
        Assert.Equal(1, picked);
    }

    [Fact]
    public void Name_check_without_an_ear_has_no_thats_right()
    {
        var buttons = StaThread.Run(() =>
        {
            using var form = new NameCheckForm(new[] { Driver("1", "Mia Torres") }, _ => { });
            return Inside(form).OfType<Button>().Select(b => b.Text).ToList();
        }, TimeSpan.FromSeconds(30), () => "a name check with no ear");

        Assert.DoesNotContain("That's Right", buttons);
    }

    // ---- The profile's That's Right ------------------------------------

    [Fact]
    public void Thats_right_on_a_profile_is_saved_with_it()
    {
        var saved = StaThread.Run(() =>
        {
            using var form = new ProfileForm(Driver("4000137", "Sam Bell"), RaceClassStore.Load(), speakName: _ => { }, ear: Ear());
            form.MarkNameHeardRight();
            return form.ProfileAsShown();
        }, TimeSpan.FromMinutes(2), () => "That's Right on a driver profile");

        Assert.Equal("Sam Bell", saved.NameHeard?.Heard);
        Assert.Equal("Driver profile", saved.NameHeard?.Where);
    }

    [Fact]
    public void An_edit_keeps_the_mark_the_profile_had()
    {
        var mark = Heard("Sam Bell");

        var saved = StaThread.Run(() =>
        {
            using var form = new ProfileForm(Driver("4000137", "Sam Bell", heard: mark), RaceClassStore.Load());
            return form.ProfileAsShown();
        }, TimeSpan.FromMinutes(2), () => "editing a checked driver");

        Assert.Same(mark, saved.NameHeard);
    }

    // ---- The Announcer window's reminder -------------------------------

    [Fact]
    public void The_announcer_window_says_how_many_names_are_not_checked()
    {
        var tonight = new DriverProfile?[]
        {
            Driver("1", "Mia Torres"),
            Driver("2", "Sam Bell", heard: Heard("Sam Bell")),
            Driver("3", "Lily Chen"),
        };

        var text = StaThread.Run(() =>
        {
            var profiles = ProfileStore.Load();
            using var announcer = new AnnouncerControl(
                new RaceTiming(new RaceControlSession()),
                profiles,
                SessionHistoryStore.FromSessions(new List<SessionRecord>()),
                DayScheduleStore.Load(),
                new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
                commentary: null,
                settings: new AppSettings(),
                undo: new UndoService())
            {
                Ear = Ear(),
                DriversTonight = () => tonight,
                CheckNames = _ => { },
            };

            announcer.RefreshNameReminder(force: true);
            return announcer.NameReminderText;
        }, TimeSpan.FromMinutes(2), () => "the Announcer window's name reminder");

        Assert.Equal("2 names not checked yet. Check them now.", text);
    }

    private static IEnumerable<Control> Inside(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;

            foreach (var deeper in Inside(child))
            {
                yield return deeper;
            }
        }
    }
}
