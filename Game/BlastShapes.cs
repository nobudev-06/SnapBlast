using SnapBlast.Models;

namespace SnapBlast.Game;

public sealed record BlastShape(IReadOnlyList<GridCell> Cells, int Width, int Height, int Weight);

/// <summary>
/// The library of block shapes. Every base shape is expanded into all of its distinct rotations,
/// which gives around 50 different orientations.
/// </summary>
public static class BlastShapes
{
    // 'X' = filled, '.' = empty, '/' = next row. Weight = how often it shows up (small shapes are more common).
    private static readonly (string Pattern, int Weight)[] BaseShapes =
    {
        ("XXX", 10), ("XXXX", 7), ("XXXXX", 3),
        ("X./XX", 10), ("XX/XX", 9), ("XXX/XXX", 4), ("XXX/XXX/XXX", 2),
        ("X./X./XX", 8), (".X/.X/XX", 8), ("XXX/.X.", 8),
        (".XX/XX.", 7), ("XX./.XX", 7),
        ("X../X../XXX", 5), ("XX/XX/X.", 4), ("X.X/XXX", 4),
        (".X./XXX/.X.", 3), ("XXX/.X./.X.", 3), ("X../XX./.XX", 3)
    };

    public static IReadOnlyList<BlastShape> All { get; } = Build();

    /// <summary>Picks a random shape (weighted). maxCells lets the engine ask for smaller shapes when the board is crowded.</summary>
    public static BlastShape Pick(Random random, int maxCells = int.MaxValue)
    {
        var pool = All.Where(shape => shape.Cells.Count <= maxCells).ToList();
        var roll = random.Next(pool.Sum(shape => shape.Weight));
        foreach (var shape in pool)
        {
            roll -= shape.Weight;
            if (roll < 0)
            {
                return shape;
            }
        }

        return pool[^1];
    }

    private static List<BlastShape> Build()
    {
        var result = new List<BlastShape>();
        var seen = new HashSet<string>();

        foreach (var (pattern, weight) in BaseShapes)
        {
            var cells = Parse(pattern);
            for (var turn = 0; turn < 4; turn++)
            {
                cells = Normalize(Rotate(cells));
                var key = string.Join(";", cells
                    .OrderBy(cell => cell.Row)
                    .ThenBy(cell => cell.Column)
                    .Select(cell => $"{cell.Row},{cell.Column}"));
                if (!seen.Add(key))
                {
                    continue;
                }

                result.Add(new BlastShape(
                    cells,
                    cells.Max(cell => cell.Column) + 1,
                    cells.Max(cell => cell.Row) + 1,
                    weight));
            }
        }

        return result;
    }

    private static List<GridCell> Parse(string pattern)
    {
        var cells = new List<GridCell>();
        var rows = pattern.Split('/');
        for (var row = 0; row < rows.Length; row++)
        {
            for (var column = 0; column < rows[row].Length; column++)
            {
                if (rows[row][column] == 'X')
                {
                    cells.Add(new GridCell(row, column));
                }
            }
        }

        return cells;
    }

    private static List<GridCell> Rotate(List<GridCell> cells) =>
        cells.Select(cell => new GridCell(cell.Column, -cell.Row)).ToList();

    private static List<GridCell> Normalize(List<GridCell> cells)
    {
        var minRow = cells.Min(cell => cell.Row);
        var minColumn = cells.Min(cell => cell.Column);
        return cells.Select(cell => new GridCell(cell.Row - minRow, cell.Column - minColumn)).ToList();
    }
}
