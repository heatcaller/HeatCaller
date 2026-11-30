using System.Globalization;

namespace HeatCaller;

/// <summary>
/// The standby PC's side of the warm standby (11 Nov 2026, race-night build
/// plan, Phase 6.2 - see WarmStandby for the rules): every fifteen seconds,
/// asks the timing PC for a copy of its race data and keeps the newest good
/// one as a zip in WarmStandby.MirrorFolder, ready for Take Over.
///
/// WHY it never writes into the data folder: this PC's HeatCaller is running
/// while it mirrors, with its own stores loaded in memory. Swapping files
/// under it would have those stores save their old copy straight back over
/// the new one, or worse, mix the two. So the copy waits beside the data
/// as a zip, and only Take Over - which restarts the app - puts it in place.
///
/// A copy is checked whole (WarmStandby.Validate) before it replaces the
/// last good one, and written to a temp file and moved, so a dropped
/// connection or a damaged answer never leaves Take Over with nothing - or
/// half a night - to restore. The copy before is kept too.
///
/// Never runs once this PC has taken over (WarmStandby.ReadTakenOver):
/// checked before every ask, not just at start.
/// </summary>
internal sealed class StandbyMirror : IDisposable
{
    /// <summary>What to copy from: the copy's address and the PIN, or null with why not. Read on each ask, so a changed setting takes effect at once.</summary>
    internal sealed record Target(Uri? Address, string Pin, string? Problem);

    private readonly Func<Target> _target;
    private readonly string _mirrorFolder;

    /// <summary>The other place copies may have been kept before (see WarmStandby.FolderForCopies), or null when there is none to look in.</summary>
    private readonly string? _oldFolder;
    private readonly string _dataRoot;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly object _gate = new();

    private System.Threading.Timer? _timer;
    private int _asking;
    private volatile WarmStandby.MirrorStatus _status = WarmStandby.MirrorStatus.Off;

    /// <summary>Said once something changes worth logging (a copy failing after working, or working again).</summary>
    public event Action<string>? Logged;

    public StandbyMirror(Func<Target> target, string? mirrorFolder = null, string? dataRoot = null, HttpMessageHandler? handler = null)
    {
        _target = target;
        _mirrorFolder = mirrorFolder ?? WarmStandby.MirrorFolder;
        _dataRoot = dataRoot ?? AppPaths.Root;

        // WHY (29 Nov 2026, bug hunt 25 #1): the copies now stay out of a
        // folder a cloud app uploads, so the ones made before - in whichever
        // of the two folders is not the one in use now - are brought over
        // here, before the look below for what is on disk: Take Over still
        // finds them, and none is left behind to be uploaded. Only for the
        // app's own folders (a folder handed in is the caller's business),
        // and never from a test run, which must not move anything in the
        // real Documents folder of whoever runs it.
        if (mirrorFolder is null && !AppPaths.IsRedirected)
        {
            _oldFolder = OtherFolder(_mirrorFolder, WarmStandby.UsualMirrorFolder, WarmStandby.LocalOnlyMirrorFolder);
            BringOldCopiesOver();
        }
        _ownsHttp = true;
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(30);

        var taken = WarmStandby.ReadTakenOver(_dataRoot);
        var latest = LatestPath;

        // What is already on disk from before a restart, so Take Over is
        // offered straight away rather than after the first ask.
        _status = new WarmStandby.MirrorStatus(
            false,
            File.Exists(latest) ? File.GetLastWriteTimeUtc(latest) : null,
            null,
            0,
            null,
            null,
            taken?.AtUtc);
    }

    public WarmStandby.MirrorStatus Status => _status;

    /// <summary>
    /// How long the copy may stop arriving part-way before the ask is given
    /// up. The 30 seconds on the request only covers the wait for the
    /// answer to start; a timing PC that lost power or dropped off the
    /// network mid-copy sent nothing more and never closed, so the read
    /// waited for good, no later ask ever ran, and the standby sat on an
    /// old copy without saying why (bug hunt 17). Counted from the last
    /// bytes that came, so a slow copy that keeps coming is not cut off.
    /// </summary>
    internal TimeSpan StalledAfter { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Whichever of the two folders is not <paramref name="inUse"/>.</summary>
    internal static string OtherFolder(string inUse, string usual, string localOnly) =>
        string.Equals(inUse, usual, StringComparison.OrdinalIgnoreCase) ? localOnly : usual;

    /// <summary>
    /// Copies left in the folder used before are brought to the one in use -
    /// see WarmStandby.BringCopiesOver. Tried again on every ask until none
    /// is left, because the app uploading one may be holding it the first
    /// time. Never throws.
    /// </summary>
    private void BringOldCopiesOver()
    {
        if (_oldFolder is { } old && !_oldCopiesGone)
        {
            _oldCopiesGone = WarmStandby.BringCopiesOver(old, _mirrorFolder);
        }
    }

    /// <summary>Set once nothing of the copies is left in the folder used before.</summary>
    private volatile bool _oldCopiesGone;

    /// <summary>The newest good copy.</summary>
    public string LatestPath => Path.Combine(_mirrorFolder, WarmStandby.LatestFileName);

    /// <summary>The copy before it.</summary>
    public string PreviousPath => Path.Combine(_mirrorFolder, WarmStandby.PreviousFileName);

    /// <summary>Whether a copy is there to take over from.</summary>
    public bool HasCopy => File.Exists(LatestPath);

    /// <summary>Starts asking every WarmStandby.PollEvery. Does nothing once this PC has taken over.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (WarmStandby.ReadTakenOver(_dataRoot) is { } taken)
            {
                _status = _status with { Enabled = false, TakenOverUtc = taken.AtUtc };
                return;
            }

            _status = _status with { Enabled = true, TakenOverUtc = null };
            _timer ??= new System.Threading.Timer(_ => _ = AskOnceAsync(), null, TimeSpan.FromSeconds(1), WarmStandby.PollEvery);
        }
    }

    /// <summary>Stops asking. The copies already kept stay.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            _status = _status with { Enabled = false };
        }
    }

    /// <summary>Marks the status taken over, after Take Over left its marker.</summary>
    public void MarkTakenOver(DateTime atUtc)
    {
        Stop();
        _status = _status with { TakenOverUtc = atUtc };
    }

    /// <summary>
    /// Asks the timing PC once and keeps the copy if it is good. Never
    /// throws; the outcome is in Status. Only one ask at a time - a slow
    /// answer is not stacked on by the next tick. Returns whether a new
    /// copy was kept.
    /// </summary>
    public async Task<bool> AskOnceAsync(CancellationToken cancel = default)
    {
        if (Interlocked.Exchange(ref _asking, 1) == 1)
        {
            return false;
        }

        var hadError = _status.LastError is not null;

        try
        {
            // Checked before every ask: the marker can arrive while this is
            // running (Take Over) and from then on nothing is copied.
            if (WarmStandby.ReadTakenOver(_dataRoot) is { } taken)
            {
                Stop();
                _status = _status with { TakenOverUtc = taken.AtUtc };
                return false;
            }

            BringOldCopiesOver();

            var target = _target();
            if (target.Address is null)
            {
                Fail(target.Problem ?? "Type the timing PC's address.");
                return false;
            }

            if (!WarmStandby.IsUsablePin(target.Pin))
            {
                Fail("Type the standby PIN (eight letters or digits or more) - the same one as on the timing PC.");
                return false;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, target.Address);
            request.Headers.Add("X-Pin", target.Pin);

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);

            // When the answer arrived, on this PC's clock - what the copy's
            // age is measured back from (see the WHY at takenAt below).
            var receivedUtc = DateTime.UtcNow;

            if (!response.IsSuccessStatusCode)
            {
                Fail((int)response.StatusCode switch
                {
                    404 => "The timing PC isn't sharing a copy. Tick \"Let a standby PC copy this one\" on its Backup & Restore page.",
                    403 => "The timing PC refused the PIN. Check it is the same on both PCs.",
                    429 => "The timing PC has had too many wrong PINs and is refusing for a few minutes.",
                    421 => "The timing PC doesn't answer to that address. Use the address its Local Screens page shows.",
                    _ => $"The timing PC answered {(int)response.StatusCode}. The standby will try again.",
                });
                return false;
            }

            if (response.Content.Headers.ContentLength is > WarmStandby.MaxSnapshotBytes)
            {
                Fail("The copy is far bigger than race data could be. It was not kept.");
                return false;
            }

            var partial = Path.Combine(_mirrorFolder, WarmStandby.LatestFileName + ".partial");

            // WHY (29 Nov 2026, bug hunt 25 #1): a fault saving the copy on
            // THIS PC - its file held by another program, a full disk, a
            // folder that can't be written - fell into the catch below with
            // every network fault and was reported as "Can't reach the timing
            // PC", sending the director to the wrong laptop. Each step that
            // touches this PC's disk now says so itself (CouldNotKeepCopy).
            FileStream file;

            try
            {
                Directory.CreateDirectory(_mirrorFolder);
                file = new FileStream(partial, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Fail(WarmStandby.CouldNotKeepCopy);
                return false;
            }

            using var stalled = CancellationTokenSource.CreateLinkedTokenSource(cancel);

            await using (file)
            await using (var body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            {
                var buffer = new byte[81920];
                long total = 0;

                while (true)
                {
                    // Each read has StalledAfter to bring something - see there.
                    stalled.CancelAfter(StalledAfter);
                    var read = await body.ReadAsync(buffer, stalled.Token).ConfigureAwait(false);

                    if (read <= 0)
                    {
                        break;
                    }

                    stalled.CancelAfter(Timeout.InfiniteTimeSpan);
                    total += read;
                    if (total > WarmStandby.MaxSnapshotBytes)
                    {
                        file.Close();
                        TryDelete(partial);
                        Fail("The copy is far bigger than race data could be. It was not kept.");
                        return false;
                    }

                    try
                    {
                        await file.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        file.Close();
                        TryDelete(partial);
                        Fail(WarmStandby.CouldNotKeepCopy);
                        return false;
                    }
                }
            }

            WarmStandby.Check check;
            using (var written = File.OpenRead(partial))
            {
                check = WarmStandby.Validate(written);
            }

            if (!check.Ok)
            {
                TryDelete(partial);
                Fail(check.Problem ?? "The copy was not usable.");
                return false;
            }

            // Taken over while the copy was coming in: dropped, not kept.
            if (WarmStandby.ReadTakenOver(_dataRoot) is not null)
            {
                TryDelete(partial);
                return false;
            }

            try
            {
                if (File.Exists(LatestPath))
                {
                    File.Copy(LatestPath, PreviousPath, overwrite: true);
                }

                File.Move(partial, LatestPath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The last good copy is still there; this one is dropped.
                TryDelete(partial);
                Fail(WarmStandby.CouldNotKeepCopy);
                return false;
            }

            // WHY (23 Nov 2026, bug hunt 24, F325): LastCopyUtc was the
            // timing PC's own stamp, on its clock. A timing PC whose clock is
            // behind this one's made every fresh copy read minutes or hours
            // old here (and Take Over asked about a copy that old). Now the
            // timing PC says how old the copy is by its own clock (the age
            // header) and that is taken off the moment it arrived here; a
            // timing PC on an older HeatCaller, with no age header, falls
            // back to its stamp, never later than arrival - see
            // WarmStandby.CopyTakenOnThisClock.
            DateTime? stampUtc = response.Headers.TryGetValues(WarmStandby.TakenAtHeader, out var stamps)
                                 && DateTime.TryParse(stamps.FirstOrDefault(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var stamp)
                ? stamp.ToUniversalTime()
                : null;

            var ageHeader = response.Headers.TryGetValues(WarmStandby.AgeHeader, out var ages) ? ages.FirstOrDefault() : null;
            var takenAt = WarmStandby.CopyTakenOnThisClock(receivedUtc, ageHeader, stampUtc);

            var primary = response.Headers.TryGetValues(WarmStandby.PrimaryNameHeader, out var names)
                ? names.FirstOrDefault()
                : null;

            _status = _status with
            {
                LastCopyUtc = takenAt,
                LastTriedUtc = DateTime.UtcNow,
                Files = check.Files,
                Primary = string.IsNullOrWhiteSpace(primary) ? target.Address.Host : primary,
                LastError = null,
            };

            if (hadError)
            {
                Logged?.Invoke($"{AppTime.LogStampNow()}  [standby] Copying from {_status.Primary} again.");
            }

            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            Fail(ex is OperationCanceledException
                ? "The timing PC didn't answer in time."
                : "Can't reach the timing PC. Check both are on the same network and its Local Screens server is running.");
            return false;
        }
        catch (Exception ex)
        {
            Fail($"Copying stopped: {ex.Message}");
            return false;
        }
        finally
        {
            Volatile.Write(ref _asking, 0);
        }
    }

    private void Fail(string why)
    {
        var first = _status.LastError is null;
        _status = _status with { LastError = why, LastTriedUtc = DateTime.UtcNow };

        if (first)
        {
            Logged?.Invoke($"{AppTime.LogStampNow()}  [standby] {why}");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // A leftover .partial is replaced by the next ask.
        }
    }

    public void Dispose()
    {
        Stop();
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }
}
