namespace HeatCaller;

public sealed partial class MainForm
{
    /// <summary>
    /// The announcer's mic, heard for turn-taking and the ear. Owned here,
    /// not by the Announcer window, so it keeps listening with that window
    /// closed.
    /// </summary>
    private BoothMic? _boothMic;

    private System.Windows.Forms.Timer? _boothMicRetry;

    /// <summary>The human's words, heard on this PC when the club ticks it (phase 2b).</summary>
    private HumanHearing? _humanHearing;

    /// <summary>
    /// Starts listening to the mic picked on the Announcer window, if any,
    /// and tries it again every few seconds while it is unplugged.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to
    /// phase without seeking approval"; co-announcer plan phase 2 step 2): a
    /// mic knocked out of its socket mid-night should come back by itself
    /// when it is put back, without anyone finding the setting again. Only
    /// the picked mic: another one plugged in is never taken instead.
    /// </remarks>
    private BoothMic StartBoothMic()
    {
        var mic = _boothMic ??= BoothMic.ForThisPc();
        mic.Use(_settings.CoAnnouncerMicMode, _settings.CoAnnouncerMicId);

        if (_boothMicRetry is null)
        {
            // Turn-taking (phase 2 step 3): the human's turn holds the voice
            // queue (AnnouncementService.HumanTurn) and ducks the bed.
            // WHY (3 Dec 2026, lookback of the phase 4 plan): talk in a chat
            // between races isn't on air, so it doesn't duck the music.
            bool OnAir() => mic.Talking && _announcerControl?.Chatting != true;
            mic.TurnChanged += _ => _announcer.SetHumanTalking(OnAir());
            mic.StateChanged += () => _announcer.SetHumanTalking(OnAir());
            _announcer.HumanTalkingChanged += DuckForTheHuman;

            // The words in what the mic hears, when hearing words is on (phase 2b).
            var hearing = HumanHearingNow();
            mic.FrameHeard += hearing.Feed;

            // WHY (3 Dec 2026, phase 2c): which model hears the mic is said
            // once, and so is a fall back, so a club can tell why HeatCaller
            // hears the room less well than it did.
            OnClientRawMessage($"{AppTime.LogStampNow()}  [mic] {(SileroModel.Shared() is not null ? "Talk is heard by the Silero model on this PC." : $"Talk is heard by loudness - {SileroModel.LoadProblem ?? "the Silero model couldn't be used"}.")}");
            mic.DetectorFellBack += why =>
            {
                OnClientRawMessage($"{AppTime.LogStampNow()}  [mic] The Silero model stopped ({why}), so talk is heard by loudness until the mic is picked again.");

                // Whisper is only handed what Silero takes for talk.
                hearing.FallBackNow("the Silero model stopped, and Whisper needs it");
            };
            if (WhisperEngine.WhyNot is { } whisperWhyNot)
            {
                OnClientRawMessage($"{AppTime.LogStampNow()}  [mic] Words are heard by Windows' recognition, not Whisper - {whisperWhyNot}.");
            }

            hearing.FellBack += why => OnClientRawMessage($"{AppTime.LogStampNow()}  [mic] Words are heard by Windows' recognition for the rest of tonight - {why}.");

            // While HeatCaller is on speakers the mic can hear, the mic isn't
            // heard and the turn stays as it was (HumanTurns.MicHeard).
            _announcer.SpeakingChanged += speaking =>
                mic.Deaf = mic.Mode != MicMode.Off
                           && !HumanTurns.MicHeard(mic.Mode, speaking, _settings.CoAnnouncerMicCantHearSpeakers);

            _boothMicRetry = new System.Windows.Forms.Timer { Interval = 3000 };
            _boothMicRetry.Tick += (_, _) =>
            {
                if (mic.Unplugged && SoundDevices.Mics().Any(d => string.Equals(d.Id, mic.DeviceId, StringComparison.OrdinalIgnoreCase)))
                {
                    mic.TryAgain();
                }
            };
            _boothMicRetry.Start();

            FormClosed += (_, _) =>
            {
                _boothMicRetry?.Stop();
                _boothMicRetry?.Dispose();
                _boothMicRetry = null;
                _boothMic?.Dispose();
                _humanHearing?.Dispose();
            };
        }

        return mic;
    }

    /// <summary>The human's words, started as the settings say. One for the app, like the mic.</summary>
    private HumanHearing HumanHearingNow()
    {
        var hearing = _humanHearing ??= HumanHearing.ForThisPc();
        hearing.KeepForTheNight = _settings.CoAnnouncerKeepHeardWords;
        hearing.Use(_settings.CoAnnouncerHearWords);
        return hearing;
    }

    /// <summary>
    /// The music and the crowd go down while the human talks, as they do
    /// under HeatCaller's voice, and come back up once neither is talking.
    /// No onset delay, unlike the voice's: the human is already talking.
    /// </summary>
    private void DuckForTheHuman(bool talking)
    {
        lock (_duckLock)
        {
            ++_duckGeneration;
            var ducked = HumanTurns.DuckTheBed(_voiceSpeakingForDuck, talking);
            _ambience.SetDucked(ducked);
            _music.SetDucked(ducked);
        }
    }
}
