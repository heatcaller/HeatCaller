namespace HeatCaller;

/// <summary>
/// Chatting with HeatCaller between races (co-announcer plan, phase 4):
/// Chat beside Hold to ask, or F16, and each question said into the headset
/// is answered in the earpiece, without holding a key.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher: "when done planning perform a lookback, then
/// build"; the phase 4 plan, revised after its lookback): built on
/// HeatCaller's own chain, not an ElevenLabs Agent, so every answer goes
/// through the same checks as a typed one, and the sound stays on this PC.
/// While a chat is on, what the mic hears isn't the night's commentary, the
/// co-announcer says nothing to the room, and the music isn't ducked.
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>The pad's chat key.</summary>
    internal const Keys ChatKey = Keys.F16;

    private readonly Button _btnChat = new() { Text = ChatRules.StartCaption, AutoSize = true };
    private readonly ToolTip _chatTip = new();
    private System.Windows.Forms.Timer? _chatTimer;
    private ChatSession? _chat;
    private string? _chatTipShown;

    /// <summary>A chat is on.</summary>
    internal bool Chatting => _chat is not null;

    /// <summary>The chat under way, for tests.</summary>
    internal ChatSession? ChatNow => _chat;

    /// <summary>Why the last chat ended, for tests.</summary>
    internal string? ChatEndedBecause { get; private set; }

    /// <summary>The Chat button, added to the ask row after Hold to ask.</summary>
    private void BuildChat(FieldRow row)
    {
        if (Mic is null || Earpiece is null)
        {
            return;
        }

        _textSize.Wear(_btnChat, () => AppTheme.BodyFont);
        _btnChat.Click += (_, _) => ToggleChat();
        row.Add(null, _btnChat);

        _chatTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _chatTimer.Tick += (_, _) => ChatTick();
        _chatTimer.Start();
        Disposed += (_, _) =>
        {
            _chatTimer?.Dispose();
            EndChat(ChatRules.EndedByYou);
        };
    }

    /// <summary>Why a chat can't start now, or null.</summary>
    internal string? ChatWhyNot()
    {
        var mic = Mic;
        return ChatRules.WhyNot(
            _boothRole.Phase,
            ChatRacing,
            mic?.Mode ?? MicMode.Off,
            mic?.Listening == true,
            mic?.HearsWithSilero == true,
            EarReady,
            _hands.Quiet,
            _hands.TakenOver);
    }

    private bool ChatRacing => _race.State is RaceState.Staging or RaceState.Countdown or RaceState.Racing;

    private bool EarReady => Earpiece is { } ear && !string.IsNullOrWhiteSpace(ear.EarId) && ear.CheckDevice();

    /// <summary>The button and F16: start a chat, or end the one on.</summary>
    internal void ToggleChat()
    {
        if (Chatting)
        {
            EndChat(ChatRules.EndedByYou);
            return;
        }

        StartChat();
    }

    /// <summary>Starts a chat, or says on the card why it can't.</summary>
    internal bool StartChat()
    {
        if (Chatting)
        {
            return true;
        }

        if (ChatWhyNot() is { } why)
        {
            SetText(_lblAskAnswer, why);
            return false;
        }

        // Talkback still capturing would send what's said to ElevenLabs (lookback of the phase 4 build).
        if (Talk?.Held == true)
        {
            SetText(_lblAskAnswer, ChatRules.LetGoOfHoldToAsk);
            return false;
        }

        var mic = Mic!;
        var session = ChatSessionFactory?.Invoke(this) ?? new ChatSession(
            (samples, names, cancel) => WhisperEngine.HearAsync(samples, names, talkback: true, TimeSpan.FromSeconds(5), cancel),
            WindowsTranscriber.RecogniseOnce,
            AskFromChatAsync,
            () => Earpiece?.Saying == true,
            () => DateTime.UtcNow);
        session.Names = AskEntriesNow().Select(e => e.Name).ToList();
        session.Note += note => _announcer.SayToConsole($"{AppTime.LogStampNow()}  [chat] {note}");

        _chat = session;
        ChatEndedBecause = null;
        mic.FrameHeard += session.Feed;
        _btnChat.Text = ChatRules.EndCaption;
        SetText(_lblAskAnswer, ChatRules.OnLine);
        _announcer.SayToConsole($"{AppTime.LogStampNow()}  [chat] Chat started.");
        RefreshHearingMark();
        ChatDuckAgain();
        return true;
    }

    /// <summary>Ends the chat on, if any, says why on the card, and stops an answer still being said.</summary>
    internal void EndChat(string why)
    {
        if (_chat is not { } session)
        {
            return;
        }

        _chat = null;
        if (Mic is { } mic)
        {
            mic.FrameHeard -= session.Feed;
        }

        session.Dispose();
        Earpiece?.Stop();
        ChatEndedBecause = why;
        ChatDuckAgain();

        if (IsDisposed)
        {
            return;
        }

        _btnChat.Text = ChatRules.StartCaption;
        SetText(_lblAskAnswer, session.Asked > 0 ? $"{why} {session.Asked} asked." : why);
        _announcer.SayToConsole($"{AppTime.LogStampNow()}  [chat] {why}");
        RefreshHearingMark();
    }

    /// <summary>Once a second: end the chat when it should end, and keep the button's tooltip saying why it's greyed.</summary>
    internal void ChatTick()
    {
        if (_chat is { } session)
        {
            var now = DateTime.UtcNow;
            var mic = Mic;
            if (ChatRules.WhyEnd(
                    _boothRole.Phase, ChatRacing, now - session.LastTalkUtc, now - session.StartedUtc,
                    _hands.Quiet, _hands.TakenOver, mic?.Listening == true, mic?.HearsWithSilero == true,
                    mic?.Mode ?? MicMode.Off, EarReady, session.DroppedInARow, session.Asked) is { } why)
            {
                EndChat(why);
            }
            else
            {
                session.Names = AskEntriesNow().Select(e => e.Name).ToList();
            }

            return;
        }

        var whyNot = ChatWhyNot();
        if (whyNot != _chatTipShown)
        {
            _chatTipShown = whyNot;
            _chatTip.SetToolTip(_btnChat, whyNot ?? "Talk to HeatCaller in the headset; the answers are only in your ear.");

            // Muted rather than disabled: a disabled button can't be pressed to
            // find out why, and pressing it says why on the card.
            _btnChat.ForeColor = whyNot is null ? AppTheme.TextDark : AppTheme.TextMuted;
        }
    }

    /// <summary>A question heard in the chat, asked on the window's thread; finishes when it's answered.</summary>
    private Task AskFromChatAsync(string words)
    {
        if (IsDisposed)
        {
            return Task.CompletedTask;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        RunOnUiThread(async () =>
        {
            try
            {
                if (Chatting)
                {
                    await AskAsync(words, chat: true);
                }
            }
            catch (Exception)
            {
                SetText(_lblAskAnswer, "That question went wrong. Ask it again.");
            }
            finally
            {
                done.TrySetResult();
            }
        });
        return done.Task;
    }

    /// <summary>
    /// Works the human's turn out again when a chat starts or ends: chat talk
    /// isn't on air, and the duck was only worked out when the mic's turn
    /// changed (lookback of the phase 4 build).
    /// </summary>
    private void ChatDuckAgain() => _announcer.SetHumanTalking(!Chatting && Mic?.Talking == true);

    /// <summary>Makes the chat session instead of the one on this PC, for tests.</summary>
    internal Func<AnnouncerControl, ChatSession>? ChatSessionFactory { get; init; }
}
