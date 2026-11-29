namespace HeatCaller.Tests;

/// <summary>
/// A car's livery (28 Nov 2026, asked for by Asher): kept on the Garage car,
/// said in the driver introductions and the race calls, shown on the Big
/// Screen's intro card - and never a brand the club hasn't allowed on the PA.
/// </summary>
public sealed class CarLiveryTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    // ==================== The words and colours ====================

    [Theory]
    [InlineData(new string[0], "")]
    [InlineData(new[] { "red" }, "red")]
    [InlineData(new[] { "red", "gold" }, "red and gold")]
    [InlineData(new[] { "red", "white", "blue" }, "red, white and blue")]
    [InlineData(new[] { "Red", "teal", "red", "Light Blue" }, "red and light blue")]
    public void Colours_are_said_as_a_list_from_the_palette_only(string[] colours, string said) =>
        Assert.Equal(said, CarLivery.ColourWords(colours));

    [Fact]
    public void At_most_three_colours_are_kept_each_once()
    {
        Assert.Equal(new[] { "red", "white", "blue" }, CarLivery.CleanColours(new[] { "red", "white", "RED", "blue", "gold", null, "" }));
    }

    [Fact]
    public void The_words_are_one_line_with_no_brackets_and_at_most_sixty_characters()
    {
        // The brackets go, so a typed audio tag can never be read as one.
        Assert.Equal("matte black with green shouting flames", CarLivery.CleanText("  matte black\r\nwith  green [shouting] flames "));
        Assert.Equal(CarLivery.MaxText, CarLivery.CleanText(new string('a', 200)).Length);
        Assert.Equal(string.Empty, CarLivery.CleanText(null));
    }

    [Fact]
    public void The_voice_says_the_words_and_falls_back_to_the_colours()
    {
        Assert.Equal("matte black with green flames", CarLivery.Spoken("matte black with green flames", new[] { "black", "green" }));
        Assert.Equal("black and green", CarLivery.Spoken("", new[] { "black", "green" }));
        Assert.Equal(string.Empty, CarLivery.Spoken("", null));
    }

    [Theory]
    [InlineData("Monster Energy green", "Monster Energy")]
    [InlineData("the gulf blue and orange", "Gulf")]
    [InlineData("Red Bull colours", "Red Bull")]
    [InlineData("redbull colours", "Red Bull")]
    [InlineData("Shell yellow", "Shell")]
    [InlineData("Martini stripes", "Martini")]
    [InlineData("Tamiya Racing blue", "Tamiya")]
    public void A_brand_is_found_as_a_whole_word(string livery, string brand) =>
        Assert.Equal(brand, CarLivery.BrandIn(livery));

    [Theory]
    [InlineData("red shell with white stripes")]
    [InlineData("Shellfish pink")]
    [InlineData("fox orange and total black")]
    [InlineData("gold and goldfinch yellow")]
    [InlineData("matte black with green flames")]
    public void Ordinary_words_are_not_brands(string livery) =>
        Assert.Null(CarLivery.BrandIn(livery));

    [Fact]
    public void A_brand_is_said_as_the_colours_instead()
    {
        Assert.Equal("green and black", CarLivery.Spoken("Monster Energy", new[] { "green", "black" }));

        // No colours picked: nothing about the paint, rather than the brand.
        Assert.Equal(string.Empty, CarLivery.Spoken("Monster Energy", null));
    }

    [Fact]
    public void A_brand_that_is_a_club_sponsor_or_the_drivers_own_is_said()
    {
        Assert.Equal("Red Bull blue", CarLivery.Spoken("Red Bull blue", new[] { "blue" }, new[] { "Red Bull Racing Shop" }));
        Assert.Equal("Castrol green", CarLivery.Spoken("Castrol green", new[] { "green" }, new[] { "Joe's Hobbies, castrol" }));
        Assert.Equal("green", CarLivery.Spoken("Castrol green", new[] { "green" }, new[] { "Joe's Hobbies" }));
    }

    [Fact]
    public void A_rude_livery_is_said_and_shown_as_its_colours()
    {
        Assert.True(CarLivery.IsRude("Red with SHIT stripes"));
        Assert.False(CarLivery.IsRude("bass boat blue"));
        Assert.False(CarLivery.IsRude("peacock blue"));

        Assert.Equal("red", CarLivery.Spoken("red with shit stripes", new[] { "red" }));
        Assert.Equal("Red", CarLivery.Screen("red with shit stripes", new[] { "red" }));
        Assert.Equal(string.Empty, CarLivery.Screen("poopy brown", null));
    }

    [Fact]
    public void The_livery_is_only_looked_up_for_a_line_that_says_it()
    {
        var asked = 0;
        string Livery()
        {
            asked++;
            return "red";
        }

        Assert.Equal("Go Sam!", "Go Sam!".WithLivery(Livery));
        Assert.Equal(0, asked);
        Assert.Equal("Go Sam, in red!", "Go Sam, in {livery}!".WithLivery(Livery));
        Assert.Equal(1, asked);
    }

    [Fact]
    public void A_screen_shows_the_words_as_typed_brand_and_all()
    {
        Assert.Equal("Monster Energy", CarLivery.Screen("Monster Energy", new[] { "green" }));
        Assert.Equal("Red and gold", CarLivery.Screen("", new[] { "red", "gold" }));
        Assert.Equal(string.Empty, CarLivery.Screen(null, null));
    }

    // ==================== On the car ====================

    [Fact]
    public void The_livery_is_saved_loaded_and_kept_by_undo()
    {
        var cars = CarStore.Load();
        cars.Upsert(new Car { Id = "a", Name = "Red", Livery = "red and gold", LiveryColours = new() { "red", "gold" } });

        var loaded = CarStore.Load().Get("a")!;
        Assert.Equal("red and gold", loaded.Livery);
        Assert.Equal(new[] { "red", "gold" }, loaded.LiveryColours);

        var copy = loaded.CloneForUndo();
        loaded.LiveryColours.Add("white");
        Assert.Equal(new[] { "red", "gold" }, copy.LiveryColours);
        Assert.Equal("red and gold", copy.Livery);
    }

    [Fact]
    public void A_hand_edited_file_with_bad_colours_or_no_livery_loads_clean()
    {
        var path = Path.Combine(AppPaths.Root, "garage.json");
        Directory.CreateDirectory(AppPaths.Root);
        File.WriteAllText(path, """
            [
              { "Id": "a", "Name": "Old" },
              { "Id": "b", "Name": "Odd", "Livery": null, "LiveryColours": [ "teal", null, "gold", "gold" ] }
            ]
            """);

        var cars = CarStore.Load();

        Assert.Equal(string.Empty, cars.Get("a")!.Livery);
        Assert.Empty(cars.Get("a")!.LiveryColours);
        Assert.Equal(string.Empty, cars.Get("b")!.Livery);
        Assert.Equal(new[] { "gold" }, cars.Get("b")!.LiveryColours);
    }

    [Fact]
    public void A_desk_edit_keeps_a_phones_livery_it_didnt_touch()
    {
        var opened = new Car { Id = "a", Name = "Red", Livery = "", LiveryColours = new() };
        var edited = opened.CloneForUndo();
        edited.Name = "Big Red";

        var live = opened.CloneForUndo();
        live.Livery = "red and gold";
        live.LiveryColours = new() { "red", "gold" };

        var merged = CarDetailForm.MergeEdit(opened, edited, live);

        Assert.Equal("Big Red", merged.Name);
        Assert.Equal("red and gold", merged.Livery);
        Assert.Equal(new[] { "red", "gold" }, merged.LiveryColours);

        // And the desk's own colours stand when it changed them.
        edited.LiveryColours = new() { "blue" };
        Assert.Equal(new[] { "blue" }, CarDetailForm.MergeEdit(opened, edited, live).LiveryColours);
    }

    // ==================== Which car they are in ====================

    private static (ProfileStore Profiles, CarStore Cars) Garage()
    {
        var profiles = ProfileStore.Load();
        profiles.Upsert(new DriverProfile { Transponder = "100", DriverName = "Maya", CarModel = "Blue" });
        profiles.Upsert(new DriverProfile { Transponder = "200", DriverName = "Dev" });

        var cars = CarStore.Load();
        cars.Upsert(new Car { Id = "red", Name = "Red", OwnerTransponder = "100", Livery = "red and gold", AddedUtc = DateTime.UtcNow.AddDays(-2) });
        cars.Upsert(new Car { Id = "blue", Name = "Blue", OwnerTransponder = "100", Livery = "all blue", AddedUtc = DateTime.UtcNow.AddDays(-1) });
        cars.Upsert(new Car { Id = "club", Name = "Club car", Livery = "white with a club badge" });

        return (profiles, cars);
    }

    [Fact]
    public void Their_active_car_is_the_one_whose_livery_is_said()
    {
        var (profiles, cars) = Garage();

        Assert.Equal("blue", GarageSync.CarFor("100", null, "night", profiles, cars)?.Id);
    }

    [Fact]
    public void A_car_lent_to_them_for_tonight_is_the_one_they_are_in_and_last_weeks_loan_is_not()
    {
        var (profiles, cars) = Garage();

        cars.Lend("club", "100", "night");
        Assert.Equal("club", GarageSync.CarFor("100", null, "night", profiles, cars)?.Id);

        // A loan for another night answers for nobody tonight.
        Assert.Equal("blue", GarageSync.CarFor("100", null, "another night", profiles, cars)?.Id);
    }

    [Fact]
    public void Two_cars_and_an_active_car_naming_neither_gives_no_livery_rather_than_a_guess()
    {
        var (profiles, cars) = Garage();
        var maya = ProfileStore.Snapshot(profiles.Get("100")!);
        maya.CarModel = "Something typed";
        profiles.Upsert(maya);

        Assert.Null(GarageSync.CarFor("100", null, null, profiles, cars));
    }

    [Fact]
    public void Their_only_car_in_use_is_theirs_and_a_retired_one_is_not()
    {
        var (profiles, cars) = Garage();
        cars.Upsert(new Car { Id = "dev", Name = "Dev's", OwnerTransponder = "200", Livery = "orange" });
        cars.Upsert(new Car { Id = "old", Name = "Old", OwnerTransponder = "200", Livery = "brown", Retired = true });

        Assert.Equal("dev", GarageSync.CarFor("200", null, null, profiles, cars)?.Id);
        Assert.Null(GarageSync.CarFor("999", null, null, profiles, cars));
    }

    [Fact]
    public void The_voice_gets_the_livery_with_brands_left_out_unless_a_sponsor()
    {
        var (profiles, cars) = Garage();
        profiles.RaceCarFor = row => GarageSync.CarFor(row, null, null, profiles, cars);

        Assert.Equal("all blue", profiles.LiveryFor("100"));

        var blue = cars.Get("blue")!.CloneForUndo();
        blue.Livery = "Gulf blue";
        blue.LiveryColours = new() { "light blue", "orange" };
        cars.Upsert(blue);

        Assert.Equal("light blue and orange", profiles.LiveryFor("100"));

        profiles.ClubSponsorNames = () => new[] { "Gulf Hobbies" };
        Assert.Equal("Gulf blue", profiles.LiveryFor("100"));

        Assert.Equal(string.Empty, profiles.LiveryFor("999"));
    }

    // ==================== Introductions ====================

    [Fact]
    public void An_introduction_lists_the_paint_labelled_as_how_the_car_looks()
    {
        var line = DriverIntros.FactLine(new IntroDriver("100", 1, "Maya", "Maya", "7", Livery: "red and gold"), 0);

        Assert.Equal("1. grid position 1; name Maya; racing number 7; car painted in red and gold", line);
        Assert.DoesNotContain("painted", DriverIntros.FactLine(new IntroDriver("100", 1, "Maya", "Maya"), 0));
    }

    [Fact]
    public void Introductions_written_ahead_go_stale_when_only_the_livery_changed()
    {
        var before = new[] { new IntroDriver("100", 1, "Maya", "Maya", Livery: "red"), new IntroDriver("200", 2, "Dev", "Dev") };
        var after = new[] { before[0] with { Livery = "blue" }, before[1] };

        Assert.NotEqual(RaceControlControl.IntroductionsFingerprint(before), RaceControlControl.IntroductionsFingerprint(after));
    }

    [Fact]
    public void The_intro_card_shows_the_livery_as_typed_with_its_colours()
    {
        var driver = new IntroDriver("100", 1, "Maya", "Maya", Livery: "red and gold");
        var car = new Car { Livery = "Monster Energy", LiveryColours = new() { "green", "black" } };

        var card = IntroCardsFromProfiles.CardFor(driver, null, car);
        Assert.Equal("Monster Energy", card.Livery);
        Assert.Equal(new[] { "green", "black" }, card.LiveryColours);

        // Switched off: no car is handed in, and the card has none.
        var plain = IntroCardsFromProfiles.CardFor(driver, null);
        Assert.Equal(string.Empty, plain.Livery);
        Assert.Empty(plain.LiveryColours ?? Array.Empty<string>());
    }

    // ==================== Race calls ====================

    [Theory]
    [InlineData("Go Sam, in {livery}!", "", "Go Sam!")]
    [InlineData("Go Sam, in {livery}!", "red and gold", "Go Sam, in red and gold!")]
    [InlineData("[excited] Sam, in {livery}, with Bill right behind!", "", "[excited] Sam with Bill right behind!")]
    [InlineData("[excited] Last lap! Sam leads, in {livery}!", "", "[excited] Last lap! Sam leads!")]
    [InlineData("[excited] Sam in {livery} - right on Bill, and there's history here!", "", "[excited] Sam - right on Bill, and there's history here!")]
    public void An_empty_livery_takes_its_words_out_of_the_line(string line, string livery, string said) =>
        Assert.Equal(said, line.Replace("{livery}", AnnouncementText.OrMissing(livery), StringComparison.OrdinalIgnoreCase).TidyTemplate());

    [Fact]
    public void The_winners_line_says_the_livery_when_there_is_one()
    {
        Assert.Equal("[shouting] Maya wins it, in red and gold!",
            AnnouncementService.WinnerLine(new[] { "[shouting] {winner} wins it, in {livery}!" }, "Maya", "red and gold"));
        Assert.Equal("[shouting] Maya wins it!",
            AnnouncementService.WinnerLine(new[] { "[shouting] {winner} wins it, in {livery}!" }, "Maya"));
    }

    [Fact]
    public void Every_default_line_with_a_livery_reads_right_without_one()
    {
        var lines = VoiceProfile.CreateDefault().Events.Values
            .SelectMany(e => e.Templates)
            .Where(t => t.Contains("{livery}", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(5, lines.Count);

        foreach (var line in lines)
        {
            var without = line.Replace("{livery}", AnnouncementText.OrMissing(null), StringComparison.OrdinalIgnoreCase).TidyTemplate();

            Assert.False(without.Contains(AnnouncementText.Missing, StringComparison.Ordinal), without);
            Assert.DoesNotContain(" in ", without.Replace("in front", string.Empty));
            Assert.DoesNotContain(",,", without);
            Assert.DoesNotContain(" ,", without);
        }
    }

    // ==================== The recap ====================

    [Fact]
    public void The_recap_says_the_paint_with_the_cars_other_fact_or_on_its_own()
    {
        var since = CommentaryRaceFacts.CarRaced(new RaceCar("100", "Maya", InGarageSince: "March 2025", Livery: "red and gold"), "n")!;
        Assert.Equal("Maya has had that car in the club's garage since March 2025. Maya's car is painted in red and gold.", since.Text);

        var alone = CommentaryRaceFacts.CarRaced(new RaceCar("100", "Maya", Livery: "red and gold"), "n")!;
        Assert.Equal("Maya's car is painted in red and gold.", alone.Text);

        Assert.Null(CommentaryRaceFacts.CarRaced(new RaceCar("100", "Maya"), "n"));
    }
}
