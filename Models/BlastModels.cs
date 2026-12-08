namespace SnapBlast.Models;

public enum BlastKind
{
    Question,
    Answer
}

public readonly record struct CellRegion(int Row, int Column, int Height, int Width);

/// <summary>
/// One block-shaped piece carrying a question or an answer.
/// Shape cells are normalised so the top-left of the bounding box is (0, 0).
/// </summary>
public sealed class BlastPiece
{
    private HashSet<GridCell>? shapeSet;
    private CellRegion? textRegion;

    public required string Id { get; init; }
    public required int PairIndex { get; init; }
    public required BlastKind Kind { get; init; }
    public required string Text { get; init; }
    public required IReadOnlyList<GridCell> Shape { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }

    /// <summary>Random 0-3 so neighbouring pieces of the same kind look different. Carries no hint about matches.</summary>
    public int Shade { get; init; }

    // Position of the bounding box on the board. Kept after the piece is removed so effects can animate it.
    public int Row { get; set; } = -1;
    public int Column { get; set; } = -1;
    public bool IsPlaced { get; set; }

    /// <summary>A wrongly placed question or answer. It stays on the board, grey, until a line clears it.</summary>
    public bool IsJunk { get; set; }

    public bool IsQuestion => Kind == BlastKind.Question;

    public IEnumerable<GridCell> Cells => CellsAt(Row, Column);

    public IEnumerable<GridCell> CellsAt(int row, int column) =>
        Shape.Select(cell => new GridCell(row + cell.Row, column + cell.Column));

    public bool HasCell(int row, int column)
    {
        shapeSet ??= new HashSet<GridCell>(Shape);
        return shapeSet.Contains(new GridCell(row, column));
    }

    /// <summary>The largest rectangle of cells inside the shape: the best place to draw the piece's text.</summary>
    public CellRegion TextRegion => textRegion ??= ComputeTextRegion();

    private CellRegion ComputeTextRegion()
    {
        var best = new CellRegion(0, 0, 1, 1);
        var bestScore = -1.0;

        for (var row = 0; row < Height; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                for (var height = 1; row + height <= Height; height++)
                {
                    for (var width = 1; column + width <= Width; width++)
                    {
                        if (!RectangleInside(row, column, height, width))
                        {
                            continue;
                        }

                        // Prefer big rectangles, and wide ones on ties (text reads better wide).
                        var score = height * width + width * 0.1;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = new CellRegion(row, column, height, width);
                        }
                    }
                }
            }
        }

        return best;
    }

    private bool RectangleInside(int row, int column, int height, int width)
    {
        for (var r = row; r < row + height; r++)
        {
            for (var c = column; c < column + width; c++)
            {
                if (!HasCell(r, c))
                {
                    return false;
                }
            }
        }

        return true;
    }
}

/// <summary>Everything that happened because of one piece being placed. The view uses it for effects.</summary>
public sealed class BlastPlaceResult
{
    public static BlastPlaceResult Invalid { get; } = new();

    public bool Success { get; init; }
    public BlastPiece? Placed { get; init; }

    /// <summary>Exactly one question and one answer, removed because they matched.</summary>
    public List<BlastPiece> LinkedPieces { get; } = [];

    /// <summary>Other pieces removed because they touched a completed row or column.</summary>
    public List<BlastPiece> BlastedPieces { get; } = [];

    public List<int> ClearedRows { get; } = [];
    public List<int> ClearedColumns { get; } = [];

    // The evaluated pair, even if one of the pieces was removed or turned into junk.
    public BlastPiece? InteractionQuestion { get; set; }
    public BlastPiece? InteractionAnswer { get; set; }
    public bool IsNewHighScore { get; set; }

    public bool WrongMatch { get; set; }
    public bool PerfectClear { get; set; }
    public bool NewWave { get; set; }
    public bool GameOver { get; set; }

    public int PointsGained { get; set; }
    public int Score { get; set; }
    public int Streak { get; set; }
    public double Multiplier { get; set; } = 1.0;
    public string Headline { get; set; } = string.Empty;
}
