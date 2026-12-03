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
            mic.TurnChanged += _ => _announcer.SetHumanTalking(mic.Talking);
            mic.StateChanged += () => _announcer.SetHumanTalking(mic.Talking);
            _announcer.HumanTalkingChanged += DuckForTheHuman;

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
            };
        }

        return mic;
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
