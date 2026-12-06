using System.Diagnostics;
using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>
/// When a chat between races may start and when it ends (co-announcer plan,
/// phase 4), with the words the card shows. Pure, so every way in and out is
/// tested without a window.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, co-announcer plan phase 4, revised after its lookback;
/// Asher: "when done planning perform a lookback, then build"): between races
/// the announcer can just talk to HeatCaller in the headset, without holding
/// a key, and hear the answers in the earpiece. That needs the mic that only
/// they speak into (the aux send is the PA mic's own channel, so the room
/// would hear every question), Silero to tell talk from engine noise, and an
/// earpiece, because a chat answer never goes to the room.
/// </remarks>
internal static class ChatRules
{
    /// <summary>A chat with nothing said for this long ends.</summary>
    public static readonly TimeSpan QuietEnds = TimeSpan.FromSeconds(30);

    /// <summary>The longest a chat runs.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(5);

    /// <summary>The most questions one chat sends to the brain.</summary>
    public const int MostQuestions = 20;

    /// <summary>This many turns in a row that weren't questions end the chat.</summary>
    public const int DroppedInARowEnds = 4;

    public const string StartCaption = "Chat";
    public const string EndCaption = "End chat";
    public const string OnLine = "Chatting with HeatCaller. Only you hear the answers.";

    public const string OnlyBetweenRaces = "Chat is only between races.";
    // WHY (6 Dec 2026, lookback of the Announcer layout build): these said
    // "above", but they show under the ask bar now, and the mic and the
    // earpiece are in Co-announcer Settings.
    public const string PickAMic = "Pick a mic in Co-announcer Settings to chat.";
    public const string HeadsetOnly = "Chat needs the mic coming in as Headset or desk mic, so the room doesn't hear the questions.";
    public const string NeedsSilero = "Chat needs the Silero model to hear when you talk, and it isn't running on this PC.";
    public const string PickAnEarpiece = "Pick an earpiece in Co-announcer Settings to chat - the answers are only for you.";
    public const string QuietIsOn = "Quiet is on.";
    public const string YouTakeItIsOn = "You Take It is on.";

    public const string EndedQuiet = "Chat ended - nothing was said for 30 seconds.";
    public const string EndedRaceComing = "Chat ended - the next race is starting.";
    public const string EndedQuietPressed = "Chat ended - Quiet is on.";
    public const string EndedYouTakeIt = "Chat ended - You Take It is on.";
    public const string EndedMicGone = "Chat ended - the mic stopped.";
    public const string EndedSileroStopped = "Chat ended - the Silero model stopped, so talk can't be told from engine noise.";
    public const string LetGoOfHoldToAsk = "Let go of Hold to ask first.";
    public const string EndedEarGone = "Chat ended - the earpiece stopped.";
    public const string EndedLongest = "Chat ended - 5 minutes is the longest a chat runs.";
    public const string EndedNotQuestions = "Chat ended - nothing sounded like a question.";
    public const string EndedMostQuestions = "Chat ended - 20 questions is the most one chat asks.";
    public const string EndedByYou = "Chat ended.";

    /// <summary>Why a chat can't start now, in plain words, or null when it can.</summary>
    public static string? WhyNot(BoothPhase phase, bool racing, MicMode mode, bool micListening, bool hearsWithSilero, bool earpieceOk, bool quiet, bool youTakeIt) =>
        phase != BoothPhase.BetweenRaces || racing ? OnlyBetweenRaces
        : mode == MicMode.Off || !micListening ? PickAMic
        : mode != MicMode.Headset ? HeadsetOnly
        : !hearsWithSilero ? NeedsSilero
        : !earpieceOk ? PickAnEarpiece
        : quiet ? QuietIsOn
        : youTakeIt ? YouTakeItIsOn
        : null;

    /// <summary>Why a chat under way ends now, in plain words, or null when it goes on.</summary>
    public static string? WhyEnd(
        BoothPhase phase, bool racing, TimeSpan sinceLastTalk, TimeSpan lasted, bool quiet, bool youTakeIt,
        bool micListening, bool hearsWithSilero, MicMode mode, bool earpieceOk, int droppedInARow, int asked) =>
        phase != BoothPhase.BetweenRaces || racing ? EndedRaceComing
        : quiet ? EndedQuietPressed
        : youTakeIt ? EndedYouTakeIt
        : !micListening || mode != MicMode.Headset ? EndedMicGone
        : !hearsWithSilero ? EndedSileroStopped
        : !earpieceOk ? EndedEarGone
        : droppedInARow >= DroppedInARowEnds ? EndedNotQuestions
        : asked >= MostQuestions ? EndedMostQuestions
        : lasted >= Longest ? EndedLongest
        : sinceLastTalk >= QuietEnds ? EndedQuiet
        : null;

    private static readonly Regex Asking = new(
        @"^(?:and|what|what's|whats|where|where's|wheres|who|who's|whos|how|how's|hows|which|when|has|have|is|are|was|were|did|does|do|can|could|any|gap|give|tell|remind)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether heard words read as a question: a question word first (the
    /// throw word's, and "and ..." for a follow-up), or a question mark from
    /// Whisper, and at least two words.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 4 plan): between races the
    /// announcer reads results, calls marshals, and music with words plays.
    /// Only what sounds like a question is asked; the rest is dropped with
    /// nothing said in the ear.
    /// </remarks>
    public static bool LooksLikeAQuestion(string? words)
    {
        if (string.IsNullOrWhiteSpace(words))
        {
            return false;
        }

        var trimmed = words.Trim().TrimStart('.', ',', '-', ' ');
        if (trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 2)
        {
            return false;
        }

        return trimmed.Contains('?') || Asking.IsMatch(trimmed);
    }
}

/// <summary>One thing said in a chat, ended by a pause: 16 kHz samples and when it ended.</summary>
internal sealed record ChatTurn(float[] Samples, DateTime EndedUtc);

/// <summary>
/// Cuts a chat's turns from Silero's verdicts: a pause of 0.8 s ends a
/// turn, talk under 0.4 s (a cough) is no turn, and a turn over 10 s is
/// dropped, not cut - it's someone reading results, not a question.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, lookback of the phase 4 plan): the hearing pieces of
/// phase 2c end at a breath and are cut at 5 s, which is right for
/// commentary and wrong for a question: a question is a whole turn, and a
/// long one isn't a question at all. Its own class, so hearing the room is
/// left exactly as phase 2c made it.
/// </remarks>
internal sealed class ChatTurns
{
    public static readonly TimeSpan PauseEnds = TimeSpan.FromSeconds(0.8);
    public static readonly TimeSpan ShortestTalk = TimeSpan.FromSeconds(0.4);
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    private const int Rate = MicResampler.Rate;
    private const int PreRoll = Rate / 5;
    private const int Shortest = Rate;

    private readonly Queue<float> _before = new();
    private readonly List<float> _turn = new();
    private bool _inTurn;
    private bool _tooLong;
    private int _quiet;
    private int _talk;

    /// <summary>Forget any turn under way.</summary>
    public void Reset()
    {
        _before.Clear();
        _turn.Clear();
        _inTurn = false;
        _tooLong = false;
        _quiet = 0;
        _talk = 0;
    }

    /// <summary>16 kHz samples and whether Silero took them for talk; returns the turn they end, if any.</summary>
    public ChatTurn? Add(ReadOnlySpan<float> samples, bool talking, DateTime nowUtc)
    {
        if (!_inTurn)
        {
            if (!talking)
            {
                foreach (var s in samples)
                {
                    _before.Enqueue(s);
                    if (_before.Count > PreRoll)
                    {
                        _before.Dequeue();
                    }
                }

                return null;
            }

            _inTurn = true;
            _turn.AddRange(_before);
            _before.Clear();
        }

        if (!_tooLong)
        {
            _turn.AddRange(samples.ToArray());
        }

        _talk += talking ? samples.Length : 0;
        _quiet = talking ? 0 : _quiet + samples.Length;

        if (_turn.Count >= Longest.TotalSeconds * Rate)
        {
            // Too long to be a question: drop it, and skip to the next pause.
            _tooLong = true;
            _turn.Clear();
        }

        if (_quiet < PauseEnds.TotalSeconds * Rate)
        {
            return null;
        }

        var keep = !_tooLong && _talk >= ShortestTalk.TotalSeconds * Rate;
        var done = keep
            ? (_turn.Count < Shortest ? _turn.Concat(new float[Shortest - _turn.Count]).ToArray() : _turn.ToArray())
            : null;
        Reset();
        return done is null ? null : new ChatTurn(done, nowUtc);
    }
}

/// <summary>
/// A chat under way: fed the mic's frames with Silero's verdict, it cuts
/// turns, hears each on this PC (Whisper, or Windows' recognition when
/// Whisper can't), and asks the ones that sound like a question, one at a
/// time. Never ElevenLabs: chat's sound stays on this PC.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, co-announcer plan phase 4, revised after its lookback):
/// - A turn heard while the last is still being answered waits; a third
///   replaces the second, so the announcer's latest question wins.
/// - A turn that waited more than 10 s after it ended is dropped: the
///   answer would be about a moment that's gone.
/// - A gap in the frames (the mic went deaf while HeatCaller spoke to the
///   room) drops the turn under way: it lost its middle.
/// - While the earpiece speaks, and for 0.5 s after, nothing is heard, so
///   an answer leaking into the headset mic isn't taken for a question.
/// - If Whisper takes over 6 s on a turn twice, the rest of the chat is
///   heard by Windows' recognition, which is quicker on a slow PC.
/// </remarks>
internal sealed class ChatSession : IDisposable
{
    /// <summary>A turn that waited longer than this after it ended is dropped.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(10);

    /// <summary>Nothing is heard for this long after the earpiece stops.</summary>
    public static readonly TimeSpan AfterTheEar = TimeSpan.FromSeconds(0.5);

    /// <summary>A Whisper run longer than this counts as slow.</summary>
    public static readonly TimeSpan SlowRun = TimeSpan.FromSeconds(6);

    /// <summary>This many slow runs and the chat hears with Windows' recognition.</summary>
    public const int SlowRunsGiveUp = 2;

    private readonly Func<float[], IReadOnlyCollection<string>, CancellationToken, Task<WhisperHeard>> _whisper;
    private readonly Func<byte[], IReadOnlyList<string>, string?> _windows;
    private readonly Func<string, Task> _ask;
    private readonly Func<DateTime> _clock;
    private readonly Func<bool> _earBusy;
    private readonly ChatTurns _turns = new();
    private readonly MicResampler _resampler = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private ChatTurn? _waiting;
    private bool _working;
    private DateTime _lastFrameUtc;
    private DateTime _earLastBusyUtc = DateTime.MinValue;
    private int _slowRuns;
    private IReadOnlyList<string> _names = Array.Empty<string>();

    /// <param name="whisper">Hears a turn with Whisper (WhisperEngine.HearAsync for talkback).</param>
    /// <param name="windows">Hears a turn's 16-bit PCM with Windows' recognition.</param>
    /// <param name="ask">Asks words that sound like a question, and finishes when answered.</param>
    /// <param name="earBusy">Whether the earpiece is saying something now.</param>
    /// <param name="clock">UTC now.</param>
    public ChatSession(
        Func<float[], IReadOnlyCollection<string>, CancellationToken, Task<WhisperHeard>> whisper,
        Func<byte[], IReadOnlyList<string>, string?> windows,
        Func<string, Task> ask,
        Func<bool> earBusy,
        Func<DateTime> clock)
    {
        _whisper = whisper;
        _windows = windows;
        _ask = ask;
        _earBusy = earBusy;
        _clock = clock;
        StartedUtc = LastTalkUtc = clock();
    }

    public DateTime StartedUtc { get; }

    /// <summary>A Whisper run longer than this counts as slow; shorter in tests.</summary>
    internal TimeSpan SlowAfter { get; init; } = SlowRun;

    /// <summary>When talk was last heard (for the 30 s end).</summary>
    public DateTime LastTalkUtc { get; private set; }

    /// <summary>Turns in a row that weren't questions.</summary>
    public int DroppedInARow { get; private set; }

    /// <summary>Questions asked in this chat.</summary>
    public int Asked { get; private set; }

    /// <summary>Hearing with Windows' recognition for the rest of this chat.</summary>
    public bool OnWindows { get; private set; }

    /// <summary>Tonight's names, to help each turn be heard.</summary>
    public IReadOnlyList<string> Names
    {
        set => Volatile.Write(ref _names, value);
    }

    /// <summary>Said once when the chat moves to Windows' recognition, for the console.</summary>
    public event Action<string>? Note;

    /// <summary>A mic frame with Silero's verdict, from BoothMic.FrameHeard. On the mic's thread.</summary>
    public void Feed(float[] frame, int sampleRate, bool talking)
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        var now = _clock();
        ChatTurn? turn;
        lock (_gate)
        {
            if (TalkPieces.IsGap(_lastFrameUtc, now, WhisperTranscriber.Gap))
            {
                _turns.Reset();
                _resampler.Reset();
            }

            _lastFrameUtc = now;

            if (_earBusy())
            {
                _earLastBusyUtc = now;
            }

            if (now - _earLastBusyUtc < AfterTheEar)
            {
                _turns.Reset();
                return;
            }

            if (talking)
            {
                LastTalkUtc = now;
            }

            turn = _turns.Add(_resampler.To16k(frame, sampleRate), talking, now);
            if (turn is null)
            {
                return;
            }

            if (_working)
            {
                _waiting = turn;
                return;
            }

            _working = true;
        }

        _ = Task.Run(() => WorkAsync(turn));
    }

    /// <summary>Hears turns one at a time until none is waiting.</summary>
    private async Task WorkAsync(ChatTurn? turn)
    {
        while (turn is not null && !_stop.IsCancellationRequested)
        {
            try
            {
                await HearAndAskAsync(turn).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // One turn going wrong doesn't end the chat; the next is heard as normal.
            }

            lock (_gate)
            {
                turn = _waiting;
                _waiting = null;
                if (turn is null)
                {
                    _working = false;
                }
            }
        }

        // WHY (3 Dec 2026, lookback of the phase 4 build): the flag is cleared
        // only above, under the same lock that hands the next turn over. A
        // second clear here could clear a worker Feed had just started, and
        // two would run at once. A stopped chat keeps the flag: nothing more runs.
    }

    private async Task HearAndAskAsync(ChatTurn turn)
    {
        if (_clock() - turn.EndedUtc > FreshFor)
        {
            return;
        }

        var names = Volatile.Read(ref _names);
        string? words = null;
        bool heard = false;
        if (!OnWindows)
        {
            var timer = Stopwatch.StartNew();
            var whisper = await _whisper(turn.Samples, names, _stop.Token).ConfigureAwait(false);
            if (timer.Elapsed > SlowAfter && ++_slowRuns >= SlowRunsGiveUp)
            {
                OnWindows = true;
                Note?.Invoke("Whisper took over 6 seconds twice, so the rest of this chat is heard by Windows' recognition.");
            }

            if (!whisper.AskWindowsInstead)
            {
                words = whisper.Words;
                heard = true;
            }
        }

        if (!heard)
        {
            words = _windows(MicResampler.ToPcm16(turn.Samples), names);
        }

        if (_stop.IsCancellationRequested || _clock() - turn.EndedUtc > FreshFor)
        {
            return;
        }

        if (!ChatRules.LooksLikeAQuestion(words))
        {
            DroppedInARow++;
            return;
        }

        DroppedInARow = 0;
        Asked++;
        await _ask(words!.Trim()).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _stop.Cancel();
        lock (_gate)
        {
            _waiting = null;
            _turns.Reset();
        }
    }
}
