using System.Runtime.CompilerServices;

namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE'S WIRING (28 Nov 2026, stream setup plan S1). The page
/// (StreamPageControl) only draws; this works out what its six lights are
/// from the parts that know - the OBS link, tonight's pieces, the phone
/// pages server, the relay - and answers its buttons.
/// </summary>
public sealed partial class MainForm
{
    private readonly Panel pageStream = new();
    private StreamPageControl? _streamPage;
    private Section? _raceVideoCard;
    private RelaySettingsControl? _clubWebsite;

    private void BuildStreamPage()
    {
        ConfigurePage(pageStream);
        pageStream.Dock = DockStyle.Fill;
        pageStream.BackColor = AppTheme.Background;
        pageStream.Visible = false;

        var page = new StreamPageControl { InputSource = StreamInput };
        page.FixRequested += OnStreamFix;

        if (_raceVideoCard is { } card)
        {
            page.HostCard(card, last: true);
        }

        pageStream.Controls.Add(page);
        _streamPage = page;

        _streamWatch = Task.Run(() => WatchStreamAsync(_streamWatchStop.Token));
        FormClosed += (_, _) => _streamWatchStop.Cancel();
    }

    // --- What the laptop asks YouTube and the relay about tonight's stream (S4.2, S4.5, S4.8) ---

    private readonly CancellationTokenSource _streamWatchStop = new();
    private Task? _streamWatch;
    private readonly HttpClient _oembedHttp = YouTubeOEmbed.NewClient();
    private readonly HttpClient _relayLiveHttp = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>The video the laptop last asked YouTube about, and YouTube's answer.</summary>
    private volatile string _checkedVideo = string.Empty;
    private volatile StrongBox<YouTubeVerdict?> _checkedVerdict = new(null);
    private DateTime _checkedUtc;

    /// <summary>What the relay's video/live last answered, and when; null until asked.</summary>
    private volatile string? _relayLiveVideo;
    private DateTime? _relayLiveAskedUtc;
    private DateTime _relayLiveNextUtc;

    /// <summary>Asks for a check of the open piece's link on the next pass (Check again).</summary>
    private void CheckStreamLinkNow()
    {
        _checkedUtc = DateTime.MinValue;
        _relayLiveNextUtc = DateTime.MinValue;
    }

    /// <summary>
    /// WHY (28 Nov 2026, stream setup plan S4.2 and S4.8): on 16 Nov a pasted
    /// link YouTube wouldn't embed was only found out by the relay's next
    /// look, and the director by a phone with no button. The laptop now asks
    /// YouTube itself the moment a piece gets its link (and every two minutes
    /// while it isn't playable), tells the relay to look again when YouTube
    /// says yes, and asks the relay's own video/live every 30 s while a piece
    /// is open, so the phones light says what phones really see.
    /// Off the UI thread and never touching timing; every failure is "not known".
    /// </summary>
    private async Task WatchStreamAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), token);
                var now = DateTime.UtcNow;
                var open = _streamTonight?.Pieces.LastOrDefault(p => p.EndedUtc is null);

                if (!_settings.VideoEnabled || open is null)
                {
                    _relayLiveVideo = null;
                    continue;
                }

                if (open.VideoId is { Length: > 0 } id)
                {
                    var due = id != _checkedVideo
                              || (_checkedVerdict.Value != YouTubeVerdict.Playable && now - _checkedUtc >= TimeSpan.FromMinutes(2));

                    if (due)
                    {
                        _checkedUtc = now;
                        var verdict = await YouTubeOEmbed.CheckAsync(_oembedHttp, id, token);
                        _checkedVideo = id;
                        _checkedVerdict = new StrongBox<YouTubeVerdict?>(verdict);

                        if (verdict == YouTubeVerdict.Playable && _relayPublisher.DeadVideos.Contains(id))
                        {
                            await _relayPublisher.AskRelayToCheckVideoAgainAsync(id, verdict, token);
                        }
                    }
                }

                if (_settings.RelayEnabled && now >= _relayLiveNextUtc && RelayLiveAddress() is { } address)
                {
                    _relayLiveNextUtc = now.AddSeconds(30);
                    using var answer = await _relayLiveHttp.GetAsync(address, token);

                    if (answer.IsSuccessStatusCode)
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(await answer.Content.ReadAsStringAsync(token));
                        _relayLiveVideo = doc.RootElement.TryGetProperty("live", out var live) && live.ValueKind == System.Text.Json.JsonValueKind.String
                            ? live.GetString() ?? string.Empty
                            : string.Empty;
                        _relayLiveAskedUtc = DateTime.UtcNow;
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                // Not known this time; the next pass asks again.
            }
        }
    }

    /// <summary>The relay's public video/live address for this club, or null without a relay set up.</summary>
    private string? RelayLiveAddress()
    {
        var root = (_settings.RelayBaseUrl ?? string.Empty).Trim().TrimEnd('/');
        var club = (_settings.RelayClub ?? string.Empty).Trim();
        return root.Length == 0 || club.Length == 0 ? null : $"{root}/api/v1/c/{Uri.EscapeDataString(club)}/video/live";
    }

    /// <summary>What the laptop's own check found for <paramref name="videoId"/>, as StreamChain's kinds.</summary>
    private StreamChain.VideoCheck LinkCheckFor(string videoId)
    {
        if (videoId.Length == 0)
        {
            return StreamChain.VideoCheck.NotAsked;
        }

        if (videoId == _checkedVideo && _checkedVerdict.Value is { } verdict)
        {
            return verdict switch
            {
                YouTubeVerdict.Playable => StreamChain.VideoCheck.Playable,
                YouTubeVerdict.Refused => StreamChain.VideoCheck.Refused,
                _ => StreamChain.VideoCheck.CouldNotAsk,
            };
        }

        return _relayPublisher.DeadVideos.Contains(videoId) ? StreamChain.VideoCheck.Refused : StreamChain.VideoCheck.NotAsked;
    }

    /// <summary>What the OBS link's State says, as StreamChain's kinds.</summary>
    internal static StreamChain.ObsState ObsStateOf(string? state) => state switch
    {
        null or "" or "off" => StreamChain.ObsState.Off,
        "connecting" => StreamChain.ObsState.Connecting,
        "connected" => StreamChain.ObsState.Connected,
        "streaming" => StreamChain.ObsState.Streaming,
        var s when s.Contains("password", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.PasswordRefused,
        var s when s.Contains("refused", StringComparison.OrdinalIgnoreCase) && !s.Contains("password", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.Refused,
        var s when s.Contains("can't reach", StringComparison.OrdinalIgnoreCase) || s.Contains("no route", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.NoRoute,
        var s when s.Contains("too old", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.TooOld,
        _ => StreamChain.ObsState.NotAnswering,
    };

    /// <summary>Everything the Stream page's lights are worked out from, now.</summary>
    private StreamChain.Input StreamInput()
    {
        var now = DateTime.UtcNow;
        var pieces = _streamTonight?.Pieces ?? Array.Empty<StreamTonight.Piece>();
        var open = pieces.LastOrDefault(p => p.EndedUtc is null);
        var dead = _relayPublisher.DeadVideos;
        var host = (_settings.VideoObsHost ?? string.Empty).Trim();

        return new StreamChain.Input
        {
            NowUtc = now,
            VideoOn = _settings.VideoEnabled,
            Obs = ObsStateOf(_obsLink?.State),
            ObsHost = host.Length > 0 ? host : "localhost",
            ObsPort = _settings.VideoObsPort,
            ObsOnThisPc = ObsHost.IsThisPc(host),
            // HeatCaller's own scene collection isn't built yet (S3): the
            // lights say "connected" without "set up" until it is.
            ObsSetUp = _settings.ObsSwitchScenes,
            WebServerRunning = _webServer.IsRunning,
            OpenPieceSinceUtc = open?.StartedUtc,
            OpenPieceVideoId = open?.VideoId ?? string.Empty,
            PiecesWithoutLink = pieces.Count(p => p.EndedUtc is not null && string.IsNullOrEmpty(p.VideoId) && !p.Hidden),
            LinkCheck = LinkCheckFor(open?.VideoId ?? string.Empty),
            Racing = _race.State is RaceState.Racing,
            PublishingOn = _settings.RelayEnabled,
            RelayLiveVideo = _relayLiveVideo,
            RelayAskedUtc = _relayLiveAskedUtc,

            // Sound (S9): HeatCaller's own stream mix, and the songs it leaves off.
            StreamMixOn = _settings.StreamMixEnabled && StreamMix.Current?.Running == true,
            SilentSeconds = StreamMix.Current?.Running == true ? StreamMix.Current.Reading().SilentSeconds : 0,
            UnsafeSongs = StreamMusic.LeftOffCount(_musicStore.Current.Tracks),
        };
    }

    /// <summary>The Next Up bar's STREAM block (S7.1): "All good" when nothing is wrong, else the worst link's name and words.</summary>
    internal static (string Words, StreamChain.Light Light) StreamBarWords(StreamChain.Status worst) =>
        worst.Light switch
        {
            StreamChain.Light.Red or StreamChain.Light.Amber => ($"{worst.Name}: {worst.Words}", worst.Light),
            StreamChain.Light.Green => ("All good", StreamChain.Light.Green),
            _ => ("Not streaming", StreamChain.Light.Off),
        };

    /// <summary>When Test the stream last passed (S6), for Ready to race's stream line. Tonight only.</summary>
    private DateTime? _streamTestedUtc;

    /// <summary>Ready to race's stream line (S1.4): null with race video off, empty when no light is red or amber, else the worst light's words.</summary>
    private string? StreamProblemForReady()
    {
        if (!_settings.VideoEnabled)
        {
            return null;
        }

        var worst = StreamChain.Worst(StreamChain.For(StreamInput()));
        return worst.Light is StreamChain.Light.Red or StreamChain.Light.Amber ? $"{worst.Name}: {worst.Words}" : string.Empty;
    }

    /// <summary>A fix button beside one of the Stream page's lights.</summary>
    private void OnStreamFix(StreamChain.Fix fix)
    {
        switch (fix)
        {
            case StreamChain.Fix.StartWebServer:
                _localScreens?.StartServerFromElsewhere();
                break;
            case StreamChain.Fix.TurnOnPublishing:
                GoToPage("Club Website");
                break;
            case StreamChain.Fix.TryPort4455:
                _settings.VideoObsPort = 4455;
                _settings.Save();
                break;
            case StreamChain.Fix.CheckLinkAgain:
                CheckStreamLinkNow();
                break;
            case StreamChain.Fix.OpenObsHelp:
            case StreamChain.Fix.CopyObsPasswordAgain:
                AppSupport.OpenGuide(GuidePages.For("Stream"));
                break;
        }
    }
}
