namespace HeatCaller;

/// <summary>
/// A driver's name rendered for their own phone (co-announcer plan, phase
/// 3c): the words and the voice the room hears, as Check Names' Say It
/// would say them.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, review of the phase 3c plan): the first draft had Kokoro
/// say every name, so a family could approve a voice the room never hears.
/// It goes through the same render as a room line - the cloud voice for an
/// adult, Kokoro on this PC for a junior with "Offline voices for juniors"
/// on - and a line Kokoro only stood in for isn't sent, because it isn't the
/// room's voice.
/// </remarks>
public sealed partial class AnnouncementService
{
    /// <summary>
    /// The driver's name as the room hears it (NameAsTheRoomHearsIt), as an mp3, in the voice the room hears it
    /// in, or null when only a stand-in voice could say it.
    /// </summary>
    internal async Task<byte[]?> RenderNameForPhoneAsync(string heard, CancellationToken cancel = default)
    {
        RenderingAhead.Value = true;
        var result = await RenderLineAsync(_voiceStore.Current, heard, cancel: cancel);

        if (result.Source == LineSource.StandIn || result.Audio.Length == 0)
        {
            return null;
        }

        return LooksLikeWav(result.Audio) ? CrewSamples.WavToMp3(result.Audio) : result.Audio;
    }

    /// <summary>
    /// Nothing is being said, queued or held, so a name clip rendered now
    /// keeps no call waiting (3 Dec 2026, review of phase 3c).
    /// </summary>
    internal bool VoiceIsFree => !_isVoiceSpeaking && !QueueHasAnything() && !_heldOver.IsHolding;

    private static bool LooksLikeWav(byte[] audio) =>
        audio.Length > 12 && audio[0] == (byte)'R' && audio[1] == (byte)'I' && audio[2] == (byte)'F' && audio[3] == (byte)'F';
}
