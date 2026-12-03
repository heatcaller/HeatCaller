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

    [Fact]
    public void The_name_kind_is_one_the_laptop_takes_and_files_by_itself()
    {
        Assert.True(DriverAsk.IsKind(DriverAsk.Name));
        Assert.True(DriverAsk.IsWrite(DriverAsk.Name));
        Assert.Equal(12, DriverRequestStore.LimitOf("key"));
    }
}
