using System.Reflection;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026): the Studio inside the Stream page. A preset's
/// first change makes the club's copy, and the Stream page has to be told so
/// it can put the copy on the stream (#4); and the live picture has a start
/// of its own, because in the page the Studio's window is never shown (#5).
/// </summary>
public sealed class BugHunt25_OverlayEditorFormTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static string NewPath() => Path.Combine(Path.GetTempPath(), "hc-hunt25-overlays-" + Guid.NewGuid().ToString("N")[..8] + ".json");

    private static void Edit(OverlayEditorForm form, Action<OverlayLayout> change) =>
        typeof(OverlayEditorForm).GetMethod("Edit", Private)!.Invoke(form, new object[] { change });

    private static void Undo(OverlayEditorForm form) => typeof(OverlayEditorForm).GetMethod("UndoLast", Private)!.Invoke(form, null);

    private static string Notice(OverlayEditorForm form) =>
        ((Label)typeof(OverlayEditorForm).GetField("_lblNotice", Private)!.GetValue(form)!).Text;

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // A test machine's temp folder.
        }
    }

    [Fact]
    public void Hunt25_4_A_presets_first_change_tells_the_stream_page_about_the_copy_and_undo_tells_it_back()
    {
        var path = NewPath();

        try
        {
            var store = OverlayStore.Load(path);
            using var owner = new Form();
            using var form = new OverlayEditorForm(store, id => "http://localhost:8080/overlay/" + id, OverlayLayouts.AutoId, dialogOwner: owner);
            var swaps = new List<(string From, string To)>();
            form.LookSwapped = (from, to) =>
            {
                swaps.Add((from, to));
                return true;
            };

            Edit(form, l => l.Glass = 0.6);

            var copy = Assert.Single(store.Layouts);
            Assert.Equal((OverlayLayouts.AutoId, copy.Id), Assert.Single(swaps));

            // On the stream there is no address to paste: the page put the copy on itself.
            Assert.Contains("The stream shows your copy now.", Notice(form));
            Assert.DoesNotContain("copy it for OBS", Notice(form));

            // A second change is to the copy: nothing swapped.
            Edit(form, l => l.Glass = 0.5);
            Assert.Single(swaps);

            // Undo the changes, then the copy itself: back to the preset.
            Undo(form);
            Undo(form);
            Assert.Single(swaps);
            Undo(form);
            Assert.Empty(store.Layouts);
            Assert.Equal(2, swaps.Count);
            Assert.Equal((copy.Id, OverlayLayouts.AutoId), swaps[1]);
        }
        finally
        {
            Delete(path);
        }
    }

    [Fact]
    public void Hunt25_4_Away_from_the_stream_page_the_notice_still_says_to_copy_the_new_address()
    {
        var path = NewPath();

        try
        {
            var store = OverlayStore.Load(path);
            using var form = new OverlayEditorForm(store, id => "http://localhost:8080/overlay/" + id, OverlayLayouts.AutoId);

            Edit(form, l => l.Glass = 0.6);
            Assert.Contains("copy it for OBS", Notice(form));

            // And when the stream is on another look, the page says no and the words stay.
            using var owner = new Form();
            using var inPage = new OverlayEditorForm(store, id => "http://localhost:8080/overlay/" + id, OverlayLayouts.AutoId, dialogOwner: owner)
            {
                LookSwapped = (_, _) => false,
            };

            Edit(inPage, l => l.Glass = 0.4);
            Assert.Contains("copy it for OBS", Notice(inPage));
        }
        finally
        {
            Delete(path);
        }
    }

    [Fact]
    public void Hunt25_5_The_live_picture_has_a_start_the_stream_page_can_call_and_the_window_uses_the_same_one()
    {
        var start = typeof(OverlayEditorForm).GetMethod("StartPicture", Private);
        Assert.NotNull(start);
        Assert.True(start!.IsAssembly, "StartPicture must be callable from the Stream page (MainForm.OpenStudio).");

        var source = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "OverlayEditorForm.cs"));
        var shown = source.IndexOf("protected override void OnShown(", StringComparison.Ordinal);
        Assert.True(shown >= 0, "OnShown is not in OverlayEditorForm.cs any more - this test needs updating.");
        var body = source[shown..source.IndexOf("internal void StartPicture()", shown, StringComparison.Ordinal)];
        Assert.Contains("StartPicture();", body);

        // The start itself: the address, then the engine.
        var at = source.IndexOf("internal void StartPicture()", StringComparison.Ordinal);
        var method = source[at..source.IndexOf("LookSwapped", at, StringComparison.Ordinal)];
        Assert.Contains("ShowPicture();", method);
        Assert.Contains("_preview.Start();", method);

        // Never while building: a test or the layout check that builds the window must not start the browser engine.
        var ctor = source[source.IndexOf("public OverlayEditorForm(", StringComparison.Ordinal)..shown];
        Assert.DoesNotContain("StartPicture()", ctor);
        Assert.DoesNotContain("_preview.Start()", ctor);
    }

    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder is not null)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }

                folder = folder.Parent;
            }

            throw new DirectoryNotFoundException("No folder with check.cmd in it above " + AppContext.BaseDirectory);
        }
    }
}
