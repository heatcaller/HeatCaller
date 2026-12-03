namespace HeatCaller.Tests;

/// <summary>
/// Drivers checking how their name is said (co-announcer plan, phase 3c).
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): a family's answer is about one clip - the
/// words and the voice the room hears now - so a respelling or a new voice
/// leaves old answers behind. A yes never counts as the desk's check, and a
/// "not quite" takes the name back to not checked until the desk marks it
/// right again, so the co-announcer doesn't say it to the room meanwhile.
/// </remarks>
public sealed class NameClipsTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    private static readonly NameEar Ear = new(name => name, () => "kokoro:af_heart");
    private static readonly DateTime Marked = new(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);

    private static DriverProfile Mia(NameFamilySays? family = null, bool marked = true) => new()
    {
        Transponder = "100",
        DriverName = "Mia Torres",
        NameHeard = marked ? NameChecks.Mark("Mia Torres", "kokoro:af_heart", Marked, NameChecks.FromNameCheck) : null,
        NameFamily = family,
    };

    private static string KeyNow => NameClips.Key("Mia Torres", "kokoro:af_heart");

    [Fact]
    public void The_key_is_twelve_hex_and_changes_with_the_words_or_the_voice()
    {
        Assert.True(NameClips.IsAKey(KeyNow));
        Assert.Equal(KeyNow, NameClips.Key(" Mia Torres ", "kokoro:af_heart"));
        Assert.NotEqual(KeyNow, NameClips.Key("Mee-ah Torres", "kokoro:af_heart"));
        Assert.NotEqual(KeyNow, NameClips.Key("Mia Torres", "elevenlabs:abc"));
        Assert.Equal(KeyNow, NameClips.KeyNow(Mia(), Ear));
    }

    [Fact]
    public void Only_missing_or_changed_clips_are_sent_and_clips_nobody_wants_are_taken_away()
    {
        var held = new Dictionary<string, string> { ["badgeA"] = "aaaaaaaaaaaa", ["badgeB"] = "bbbbbbbbbbbb", ["badgeGone"] = "cccccccccccc" };
        var wanted = new[] { ("badgeA", "aaaaaaaaaaaa"), ("badgeB", "dddddddddddd"), ("badgeNew", "eeeeeeeeeeee") };

        Assert.Equal(new[] { ("badgeB", "dddddddddddd"), ("badgeNew", "eeeeeeeeeeee") }, NameClips.ToSend(wanted, held));
        Assert.Equal(new[] { "badgeGone" }, NameClips.ToRemove(wanted, held));
    }

    [Fact]
    public void A_not_quite_after_the_desk_checked_it_takes_the_name_back_to_not_checked()
    {
        var notQuite = new NameFamilySays { Verdict = NameClips.NotQuite, Key = KeyNow, AtUtc = Marked.AddHours(1) };

        Assert.True(NameChecks.IsHeardRight(Mia(), Ear));
        Assert.False(NameChecks.IsHeardRight(Mia(notQuite), Ear));
        Assert.Single(NameChecks.NotHeardRight(new[] { Mia(notQuite) }, Ear));
    }

    [Fact]
    public void The_desk_marking_it_right_after_the_not_quite_counts_again()
    {
        var notQuite = new NameFamilySays { Verdict = NameClips.NotQuite, Key = KeyNow, AtUtc = Marked.AddHours(-1) };
        Assert.True(NameChecks.IsHeardRight(Mia(notQuite), Ear));
    }

    [Fact]
    public void A_not_quite_about_an_old_clip_is_left_behind()
    {
        var old = new NameFamilySays { Verdict = NameClips.NotQuite, Key = NameClips.Key("Mya Torres", "kokoro:af_heart"), AtUtc = Marked.AddHours(1) };

        Assert.True(NameChecks.IsHeardRight(Mia(old), Ear));
        Assert.Equal(string.Empty, NameClips.Words(Mia(old), KeyNow));
    }

    [Fact]
    public void A_familys_yes_never_counts_as_the_desks_check()
    {
        var yes = new NameFamilySays { Verdict = NameClips.Right, Key = KeyNow, AtUtc = Marked.AddHours(1) };

        Assert.False(NameChecks.IsHeardRight(Mia(yes, marked: false), Ear));
        Assert.Equal("Right", NameClips.Words(Mia(yes), KeyNow));
    }

    [Theory]
    [InlineData("right", "0123456789ab", true)]
    [InlineData("notquite", "0123456789ab", true)]
    [InlineData("maybe", "0123456789ab", false)]
    [InlineData("right", "0123456789AB", false)]
    [InlineData("right", "0123", false)]
    public void Only_a_verdict_and_a_clip_key_are_an_answer(string verdict, string key, bool reads) =>
        Assert.Equal(reads, NameClips.Read(verdict, key, Marked) is not null);

    [Fact]
    public void Check_Names_shows_what_the_family_said_about_the_clip_the_room_hears()
    {
        var notQuite = new NameFamilySays { Verdict = NameClips.NotQuite, Key = KeyNow, AtUtc = Marked.AddHours(1) };
        var rows = NameCheckForm.NamesToCheck(new[] { Mia(notQuite) }, Ear);

        Assert.Equal("Not quite", rows[0].FamilySays);
        Assert.False(rows[0].HeardRight);
    }

    [Fact]
    public void A_name_answer_from_a_phone_is_kept_on_the_profile_and_answered()
    {
        var profiles = ProfileStore.Load();
        Assert.True(profiles.TryAdd(new DriverProfile { Transponder = "100", DriverName = "Mia Torres" }, out _));
        const string badge = "0123456789abcdef0123";
        var store = DriverRequestStore.Load();
        var desk = new DriverRequestDesk(store, new AppSettings(), profiles, null, SessionHistoryStore.FromSessions(Array.Empty<SessionRecord>()), new UndoService(), _ => { },
            b => b == badge ? "100" : null);

        var ask = new DriverRequest { Id = 1.ToString("x24"), Badge = badge, Kind = DriverAsk.Name, AskedUtc = Marked, Proof = DriverAsk.ByBadge };
        ask.Texts["verdict"] = NameClips.NotQuite;
        ask.Texts["key"] = KeyNow;
        store.FileAll(new[] { ask }, Marked, out _);

        Assert.Equal(1, desk.FileWaitingWrites());
        Assert.Equal(DriverAsk.Approved, store.Get(ask.Id)!.State);
        Assert.Equal(NameClips.NotQuite, profiles.Get("100")!.NameFamily!.Verdict);
        Assert.Equal(KeyNow, profiles.Get("100")!.NameFamily!.Key);
    }

    [Fact]
    public void A_name_answer_that_isnt_one_is_declined_and_changes_nothing()
    {
        var profiles = ProfileStore.Load();
        Assert.True(profiles.TryAdd(new DriverProfile { Transponder = "100", DriverName = "Mia Torres" }, out _));
        const string badge = "0123456789abcdef0123";
        var store = DriverRequestStore.Load();
        var desk = new DriverRequestDesk(store, new AppSettings(), profiles, null, SessionHistoryStore.FromSessions(Array.Empty<SessionRecord>()), new UndoService(), _ => { },
            b => b == badge ? "100" : null);

        var ask = new DriverRequest { Id = 2.ToString("x24"), Badge = badge, Kind = DriverAsk.Name, AskedUtc = Marked, Proof = DriverAsk.ByBadge };
        ask.Texts["verdict"] = "sure";
        ask.Texts["key"] = KeyNow;
        store.FileAll(new[] { ask }, Marked, out _);

        desk.FileWaitingWrites();
        Assert.Equal(DriverAsk.Declined, store.Get(ask.Id)!.State);
        Assert.Null(profiles.Get("100")!.NameFamily);
    }

    [Fact]
    public void The_relays_list_of_clips_is_read_with_real_badges_and_keys_only()
    {
        var read = RelayPublisher.NameKeysFrom("""{"ok":true,"names":{"0123456789abcdef0123":"0123456789ab","bad":"0123456789ab","fedcba9876543210fedc":"nope"}}""");

        Assert.NotNull(read);
        Assert.Equal(new[] { "0123456789abcdef0123" }, read!.Keys);
        Assert.Null(RelayPublisher.NameKeysFrom("[]"));
        Assert.Null(RelayPublisher.NameKeysFrom("not json"));
    }

    // ------------------------------------------------------------------
    // Lookback of the build (3 Dec 2026, review of phase 3c)
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(false, true, false, RaceState.Racing, false, NameClipsStep.RemoveAll)]
    [InlineData(false, true, true, RaceState.Idle, true, NameClipsStep.Nothing)]
    [InlineData(false, false, false, RaceState.Idle, true, NameClipsStep.Nothing)]
    [InlineData(true, true, false, RaceState.Idle, true, NameClipsStep.Send)]
    [InlineData(true, true, false, RaceState.Finished, true, NameClipsStep.Send)]
    [InlineData(true, true, false, RaceState.Staging, true, NameClipsStep.Nothing)]
    [InlineData(true, true, false, RaceState.Countdown, true, NameClipsStep.Nothing)]
    [InlineData(true, true, false, RaceState.Racing, true, NameClipsStep.Nothing)]
    [InlineData(true, true, false, RaceState.Idle, false, NameClipsStep.Nothing)]
    public void A_pass_removes_until_the_relay_says_gone_and_renders_only_between_races_with_the_voice_idle(
        bool wanted, bool relayOn, bool removedSinceOff, RaceState state, bool voiceFree, NameClipsStep step) =>
        Assert.Equal(step, NameClips.PassNow(wanted, relayOn, removedSinceOff, state, voiceFree));

    [Fact]
    public void A_clip_that_failed_waits_and_the_next_names_get_their_turn()
    {
        var now = Marked;
        var toSend = new[] { ("b1", "111111111111"), ("b2", "222222222222"), ("b3", "333333333333"), ("b4", "444444444444"), ("b5", "555555555555") };
        var misses = new Dictionary<string, NameClipMiss>
        {
            ["111111111111"] = NameClips.Missed(null, now),
            ["222222222222"] = NameClips.Missed(NameClips.Missed(null, now.AddHours(-2)), now),
        };

        Assert.Equal(new[] { "b3", "b4", "b5" }, NameClips.PickToSend(toSend, misses, now.AddMinutes(1), 4).Select(p => p.Badge));
        Assert.Equal(new[] { "b1", "b3", "b4", "b5" }, NameClips.PickToSend(toSend, misses, now.AddMinutes(16), 4).Select(p => p.Badge));
        Assert.Equal(TimeSpan.FromMinutes(15), NameClips.BackOff(1));
        Assert.Equal(now.AddHours(1), misses["222222222222"].UntilUtc);
        Assert.Equal(2, misses["222222222222"].Times);
    }

    [Fact]
    public void A_name_answer_is_stamped_with_this_pcs_clock_when_filed_not_the_relays()
    {
        var profiles = ProfileStore.Load();
        Assert.True(profiles.TryAdd(new DriverProfile { Transponder = "100", DriverName = "Mia Torres" }, out _));
        const string badge = "0123456789abcdef0123";
        var store = DriverRequestStore.Load();
        var desk = new DriverRequestDesk(store, new AppSettings(), profiles, null, SessionHistoryStore.FromSessions(Array.Empty<SessionRecord>()), new UndoService(), _ => { },
            b => b == badge ? "100" : null);

        // The relay's clock a month out: the answer still dates from now.
        var ask = new DriverRequest { Id = 3.ToString("x24"), Badge = badge, Kind = DriverAsk.Name, AskedUtc = DateTime.UtcNow.AddDays(30), Proof = DriverAsk.ByPin };
        ask.Texts["verdict"] = NameClips.NotQuite;
        ask.Texts["key"] = KeyNow;
        store.FileAll(new[] { ask }, DateTime.UtcNow, out _);

        var before = DateTime.UtcNow;
        Assert.Equal(1, desk.FileWaitingWrites());
        var at = profiles.Get("100")!.NameFamily!.AtUtc;
        Assert.InRange(at, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
    }

    [Fact]
    public void A_juniors_name_clip_goes_through_the_room_render_that_keeps_juniors_on_this_pc()
    {
        // The words the clip says are the announcer name, so the junior
        // register has to know it: "Zhock" for Sam, and "Sam" shortened.
        var announcer = new AnnouncementService(ProfileStore.Load(), VoiceSettingsStore.Load(), SoundEffectsStore.Load())
        {
            JuniorRegister = () => PublicPrivacy.From(new[] { new DriverProfile { Transponder = "T1", DriverName = "Sam Parker", AnnouncerName = "Zhock", IsJunior = true } }),
            JuniorsStayOnThisPc = () => true,
        };

        Assert.True(announcer.KeepsJuniorLineHere("Zhock"));
        Assert.True(announcer.KeepsJuniorLineHere("Sam P."));

        var render = Source("AnnouncementService.NameClips.cs");
        Assert.Contains("await RenderLineAsync(", render);
        Assert.DoesNotContain("SynthesizeGated", render);
        Assert.DoesNotContain("RenderWithHeatCallerAsync", render);
        Assert.Contains("LineSource.StandIn", render);
    }

    private static string Source(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", file));
    }

    [Fact]
    public void The_name_kind_is_one_the_laptop_takes_and_files_by_itself()
    {
        Assert.True(DriverAsk.IsKind(DriverAsk.Name));
        Assert.True(DriverAsk.IsWrite(DriverAsk.Name));
        Assert.Equal(12, DriverRequestStore.LimitOf("key"));
    }
}
