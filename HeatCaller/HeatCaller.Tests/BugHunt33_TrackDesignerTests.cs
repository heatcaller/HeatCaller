using System.Reflection;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 33 (5 Dec 2026, Asher), the Track Designer. The board is driven
/// through its own mouse handling as BugHunt24_RcpTrackCanvasTests does (64
/// pixels a tile, the plan's corner 40 pixels in).
///   1. Ctrl+C then Ctrl+V with the pointer still on the block copied put the
///      copy over it and took a piece of the original off.
///   2. Rail the edge rounded every outside corner of hand rails, including
///      one the club had squared with the Corners tool.
///   3. Rail the edge counted rails as "rail tiles".
///   4. Rail the edge with nothing to rail, and Hide or Remove with no photo,
///      took an undo step that changed nothing and threw away Redo.
///   5. Hide said Hide while the photo was hidden.
/// </summary>
public sealed class BugHunt33_TrackDesignerTests
{
    private static Point CellCentre(int col, int row) => new(40 + 64 * col + 32, 40 + 64 * row + 32);

    private static void Mouse(RcpTrackCanvas canvas, string what, Point at, MouseButtons button = MouseButtons.Left)
    {
        typeof(RcpTrackCanvas)
            .GetMethod(what, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(canvas, new object[] { new MouseEventArgs(button, 1, at.X, at.Y, 0) });
    }

    private static T OnBoard<T>(Func<RcpTrackCanvas, T> test) =>
        StaThread.Run(() =>
        {
            using var canvas = new RcpTrackCanvas { Size = new Size(1200, 900) };
            return test(canvas);
        }, TimeSpan.FromSeconds(30), () => "bug hunt 33, the Track Designer's board");

    /// <summary>Plain floor, <paramref name="cols"/> by <paramref name="rows"/>, from (0,0).</summary>
    private static RcpTrackDesign Floor(int cols, int rows)
    {
        var design = new RcpTrackDesign();

        for (var row = 0; row < rows; row++)
        {
            for (var col = 0; col < cols; col++)
            {
                design.Tiles.Add(new RcpTile { Col = col, Row = row });
            }
        }

        return design;
    }

    // --- 1. Paste with the pointer still on what was copied ------------------

    [Fact]
    public void Copy_and_paste_with_the_pointer_still_on_the_block_leaves_the_block_whole()
    {
        var (tiles, eachOnce) = OnBoard(canvas =>
        {
            canvas.Design = Floor(4, 3);
            canvas.Tool = RcpTool.Select;

            // A box drawn round the block, let go inside its last tile.
            Mouse(canvas, "OnMouseDown", CellCentre(0, 0));
            Mouse(canvas, "OnMouseMove", CellCentre(3, 2));
            Mouse(canvas, "OnMouseUp", CellCentre(3, 2));

            canvas.CopySelection();
            canvas.PasteClipboard();

            var whole = Enumerable.Range(0, 4).All(col => Enumerable.Range(0, 3).All(row =>
                canvas.Design.Tiles.Count(t => t.Col == col && t.Row == row) == 1));

            return (canvas.Design.Tiles.Count, whole);
        });

        Assert.Equal(24, tiles);
        Assert.True(eachOnce, "every tile of the block copied is still there, once");
    }

    [Fact]
    public void A_paste_over_the_block_copied_goes_beside_it_as_a_duplicate_does()
    {
        var box = new Rectangle(0, 0, 4, 3);

        Assert.Equal(RcpTrackCanvas.Beside(box), RcpTrackCanvas.PasteAt(new Point(3, 2), box.Location, box.Size, wasCut: false));
        Assert.Equal(RcpTrackCanvas.Beside(box), RcpTrackCanvas.PasteAt(new Point(-2, -1), box.Location, box.Size, wasCut: false));
    }

    [Fact]
    public void A_paste_clear_of_the_block_copied_still_goes_where_the_pointer_is()
    {
        var box = new Rectangle(0, 0, 4, 3);

        Assert.Equal(new Point(10, 5), RcpTrackCanvas.PasteAt(new Point(10, 5), box.Location, box.Size, wasCut: false));

        // Only sharing an edge with it is not on top of it.
        Assert.Equal(new Point(4, 0), RcpTrackCanvas.PasteAt(new Point(4, 0), box.Location, box.Size, wasCut: false));
    }

    [Fact]
    public void A_cut_pastes_back_under_the_pointer_where_it_came_from()
    {
        var box = new Rectangle(0, 0, 4, 3);

        Assert.Equal(new Point(1, 1), RcpTrackCanvas.PasteAt(new Point(1, 1), box.Location, box.Size, wasCut: true));
    }

    [Fact]
    public void With_the_pointer_off_the_board_a_paste_goes_beside_the_block_copied()
    {
        var box = new Rectangle(2, 3, 4, 3);

        Assert.Equal(RcpTrackCanvas.Beside(box), RcpTrackCanvas.PasteAt(null, box.Location, box.Size, wasCut: false));
    }

    // --- 2 and 3. Rail the edge ---------------------------------------------

    [Fact]
    public void Rail_the_edge_leaves_a_corner_railed_square_by_hand_square()
    {
        var design = Floor(4, 3);

        // The top-left corner squared off by hand: two rails on one tile.
        var north = RcpPlan.EdgeLine(0, 0, RcpEdge.North);
        var west = RcpPlan.EdgeLine(0, 0, RcpEdge.West);
        var top = new RcpWall { Col = north.Col, Row = north.Row, Vertical = north.Vertical };
        var side = new RcpWall { Col = west.Col, Row = west.Row, Vertical = west.Vertical };
        design.Walls.Add(top);
        design.Walls.Add(side);

        var (railTiles, corners) = RcpPieces.RailTheEdge(design);

        Assert.Contains(top, design.Walls);
        Assert.Contains(side, design.Walls);
        Assert.Equal(3, corners);
        Assert.Equal(3, design.Curves.Count);
        Assert.Equal(6, railTiles);
    }

    [Fact]
    public void Rail_the_edge_still_rounds_the_corners_it_rails_itself()
    {
        var design = Floor(4, 3);

        var (railTiles, corners) = RcpPieces.RailTheEdge(design);

        // Twelve tiles round the edge: four corners, eight with one rail.
        Assert.Equal(4, corners);
        Assert.Equal(4, design.Curves.Count);
        Assert.Equal(6, railTiles);
    }

    [Fact]
    public void Rail_the_edge_counts_tiles_not_rails()
    {
        // A strip one tile deep: the middle tiles take two rails each, top
        // and bottom, and are still one rail tile each.
        var design = Floor(5, 1);

        var (railTiles, _) = RcpPieces.RailTheEdge(design);

        var railed = design.Tiles.Count(t => design.Walls.Any(w =>
            (w.Vertical ? (w.Col == t.Col || w.Col == t.Col + 1) && w.Row == t.Row
                        : (w.Row == t.Row || w.Row == t.Row + 1) && w.Col == t.Col)));

        Assert.Equal(railed, railTiles);
        Assert.True(railTiles < design.Walls.Count, "two rails on one tile are one tile");
    }

    [Fact]
    public void Rail_the_edge_says_tiles_and_corners()
    {
        Assert.Equal("The floor already has rails all round.", RcpTrackCanvas.RailTheEdgeSays(0, 0));
        Assert.Equal("1 rail tile round the edge of the floor.", RcpTrackCanvas.RailTheEdgeSays(1, 0));
        Assert.Equal("2 outer curve tiles at the corners of the floor.", RcpTrackCanvas.RailTheEdgeSays(0, 2));
        Assert.Equal("6 rail tiles round the edge of the floor, and 4 outer curve tiles at its corners.", RcpTrackCanvas.RailTheEdgeSays(6, 4));
    }

    // --- 4. Nothing to do takes no undo step ---------------------------------

    /// <summary>A plan with Redo to lose: the tile size changed, then undone.</summary>
    private static void WithRedo(RcpTrackCanvas canvas, RcpTrackDesign design)
    {
        canvas.Design = design;
        canvas.SetTileSize(300);
        canvas.Undo();

        Assert.True(canvas.CanRedo);
    }

    [Fact]
    public void Rail_the_edge_on_a_floor_railed_all_round_keeps_redo()
    {
        var (canRedo, walls) = OnBoard(canvas =>
        {
            var design = Floor(4, 3);
            RcpPieces.RailTheEdge(design);
            var railed = design.Walls.Count;

            WithRedo(canvas, design);
            canvas.WallThePerimeter();

            return (canvas.CanRedo, canvas.Design.Walls.Count == railed);
        });

        Assert.True(canRedo);
        Assert.True(walls);
    }

    [Fact]
    public void Hide_and_remove_with_no_photo_keep_redo_and_change_nothing()
    {
        var (canRedo, hidden) = OnBoard(canvas =>
        {
            WithRedo(canvas, Floor(2, 2));

            canvas.ToggleBackdrop();
            canvas.ClearBackdrop();

            return (canvas.CanRedo, canvas.Design.BackdropHidden);
        });

        Assert.True(canRedo);
        Assert.False(hidden);
    }

    // --- 5. Hide says Show while hidden --------------------------------------

    [Fact]
    public void The_photo_button_says_show_while_the_photo_is_hidden()
    {
        Assert.Equal("Hide", RcpTrackEditorForm.PhotoHideCaption(hidden: false));
        Assert.Equal("Show", RcpTrackEditorForm.PhotoHideCaption(hidden: true));
    }
}
