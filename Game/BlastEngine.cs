using SnapBlast.Models;

namespace SnapBlast.Game;

/// <summary>
/// Endless Block Blast with quiz pieces.
///
/// Rules:
///  1. Every wave gives 3 pieces: a question, its answer, and a decoy with the SAME SHAPE as one of them
///     (a wrong answer for the question, or a wrong question for the answer).
///  2. Place a question first. Then drop its answer so it touches ONLY that question: both vanish (a match).
///  3. An answer that touches any other question is a wrong match: it turns into grey junk, costs points, and consumes one heart.
///  4. Fill a whole row or column to blast it. Every piece touching that line is removed completely,
///     so no half pieces are ever left behind.
///  5. The quiz cycles forever. The game ends when hearts reach zero or none of the pieces in the tray fit on the board.
/// </summary>
public sealed class BlastEngine
{
    public const int BoardSize = 8;
    public const int TraySize = 3;
    public const int MaxHearts = 3;

    private static readonly (int Row, int Column)[] Directions = new (int Row, int Column)[]
    {
        (-1, 0), (1, 0), (0, -1), (0, 1)
    };

    private readonly Random random;
    private readonly BlastPiece?[,] grid = new BlastPiece?[BoardSize, BoardSize];
    private readonly List<BlastPiece> boardPieces = [];
    private readonly BlastPiece?[] tray = new BlastPiece?[TraySize];
    private readonly Queue<int> deck = new();
    private readonly HashSet<int> missedPairs = [];
    private IReadOnlyList<GameBlock> blocks = [];
    private int nextPieceId;

    public BlastEngine(Random? random = null)
    {
        this.random = random ?? new Random();
    }

    public IReadOnlyList<BlastPiece?> Tray => tray;
    public IReadOnlyList<BlastPiece> BoardPieces => boardPieces;
    public IReadOnlyList<GameBlock> Blocks => blocks;
    public IReadOnlyCollection<int> MissedPairs => missedPairs;

    public int Score { get; private set; }
    public int Streak { get; private set; }
    public int BestStreak { get; private set; }
    public int MatchedPairs { get; private set; }
    public int WrongMatches { get; private set; }
    public int Hearts { get; private set; } = MaxHearts;
    public int LinesCleared { get; private set; }
    public int Waves { get; private set; }
    public bool IsGameOver { get; private set; }

    public BlastPiece? GetPieceAt(int row, int column) =>
        row is >= 0 and < BoardSize && column is >= 0 and < BoardSize ? grid[row, column] : null;

    public bool IsOccupied(int row, int column) => GetPieceAt(row, column) is not null;

    public void StartNewGame(IReadOnlyList<GameBlock> quizBlocks)
    {
        if (quizBlocks.Count < 2)
        {
            throw new ArgumentException("Block Blast needs at least two quiz pairs.", nameof(quizBlocks));
        }

        blocks = quizBlocks;
        Array.Clear(grid);
        Array.Clear(tray);
        boardPieces.Clear();
        deck.Clear();
        missedPairs.Clear();

        Score = 0;
        Streak = 0;
        BestStreak = 0;
        MatchedPairs = 0;
        WrongMatches = 0;
        Hearts = MaxHearts;
        LinesCleared = 0;
        Waves = 0;
        IsGameOver = false;

        GenerateWave();
        CheckGameOver();
    }

    // ---------- Placement ----------

    public bool CanPlace(BlastPiece piece, int row, int column)
    {
        foreach (var cell in piece.Shape)
        {
            var r = row + cell.Row;
            var c = column + cell.Column;
            if (r < 0 || r >= BoardSize || c < 0 || c >= BoardSize || grid[r, c] is not null)
            {
                return false;
            }
        }

        return true;
    }

    public bool HasAnyPlacement(BlastPiece piece)
    {
        for (var row = 0; row <= BoardSize - piece.Height; row++)
        {
            for (var column = 0; column <= BoardSize - piece.Width; column++)
            {
                if (CanPlace(piece, row, column))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Pieces that would be edge-adjacent to this piece if it sat at (row, column). Used for the drag preview.</summary>
    public List<BlastPiece> GetTouchedPieces(BlastPiece piece, int row, int column)
    {
        var touched = new List<BlastPiece>();
        foreach (var cell in piece.CellsAt(row, column))
        {
            foreach (var (dr, dc) in Directions)
            {
                var neighbor = GetPieceAt(cell.Row + dr, cell.Column + dc);
                if (neighbor is not null && !ReferenceEquals(neighbor, piece) && !touched.Contains(neighbor))
                {
                    touched.Add(neighbor);
                }
            }
        }

        return touched;
    }

    /// <summary>Rows and columns that would be complete if the piece sat at (row, column).</summary>
    public (List<int> Rows, List<int> Columns) PreviewLines(BlastPiece piece, int row, int column)
    {
        var added = new HashSet<GridCell>(piece.CellsAt(row, column));
        bool Filled(int r, int c) => grid[r, c] is not null || added.Contains(new GridCell(r, c));

        var rows = Enumerable.Range(0, BoardSize)
            .Where(r => Enumerable.Range(0, BoardSize).All(c => Filled(r, c)))
            .ToList();
        var columns = Enumerable.Range(0, BoardSize)
            .Where(c => Enumerable.Range(0, BoardSize).All(r => Filled(r, c)))
            .ToList();
        return (rows, columns);
    }

    public BlastPlaceResult Place(BlastPiece piece, int row, int column)
    {
        var slot = Array.IndexOf(tray, piece);
        if (IsGameOver || slot < 0 || !CanPlace(piece, row, column))
        {
            return BlastPlaceResult.Invalid;
        }

        tray[slot] = null;
        piece.Row = row;
        piece.Column = column;
        piece.IsPlaced = true;
        foreach (var cell in piece.Cells)
        {
            grid[cell.Row, cell.Column] = piece;
        }

        boardPieces.Add(piece);

        var result = new BlastPlaceResult { Success = true, Placed = piece };
        var removed = new List<BlastPiece>();

        // 1. Answer check. Only placing an ANSWER can match or fail, so question-last tricks don't work.
        var linkedQuestions = new List<BlastPiece>();
        var wrong = false;
        if (piece.Kind == BlastKind.Answer)
        {
            var touchedQuestions = GetTouchedPieces(piece, row, column)
                .Where(neighbor => neighbor.IsQuestion && !neighbor.IsJunk)
                .ToList();

            if (touchedQuestions.Count > 0)
            {
                if (touchedQuestions.All(question => question.PairIndex == piece.PairIndex))
                {
                    linkedQuestions.AddRange(touchedQuestions);
                }
                else
                {
                    wrong = true;
                }
            }
        }

        if (linkedQuestions.Count > 0)
        {
            removed.Add(piece);
            removed.AddRange(linkedQuestions);
            result.LinkedPieces.AddRange(removed);
            MatchedPairs++;
        }
        else if (wrong)
        {
            piece.IsJunk = true;
            result.WrongMatch = true;
            WrongMatches++;
            Hearts = Math.Max(0, Hearts - 1);
            missedPairs.Add(piece.PairIndex);
        }

        // 2. Lines. Checked with the new piece on the board and before anything is removed,
        //    so a piece that completes a line still counts even if it also matches.
        var fullRows = Enumerable.Range(0, BoardSize)
            .Where(r => Enumerable.Range(0, BoardSize).All(c => grid[r, c] is not null))
            .ToList();
        var fullColumns = Enumerable.Range(0, BoardSize)
            .Where(c => Enumerable.Range(0, BoardSize).All(r => grid[r, c] is not null))
            .ToList();

        var onLines = new HashSet<BlastPiece>();
        foreach (var r in fullRows)
        {
            for (var c = 0; c < BoardSize; c++)
            {
                onLines.Add(grid[r, c]!);
            }
        }

        foreach (var c in fullColumns)
        {
            for (var r = 0; r < BoardSize; r++)
            {
                onLines.Add(grid[r, c]!);
            }
        }

        // Whole pieces vanish, never slices.
        foreach (var blasted in onLines)
        {
            if (!removed.Contains(blasted))
            {
                removed.Add(blasted);
                result.BlastedPieces.Add(blasted);
            }
        }

        foreach (var gone in removed)
        {
            foreach (var cell in gone.Cells)
            {
                grid[cell.Row, cell.Column] = null;
            }

            gone.IsPlaced = false;
            boardPieces.Remove(gone);
        }

        result.ClearedRows.AddRange(fullRows);
        result.ClearedColumns.AddRange(fullColumns);
        var lineCount = fullRows.Count + fullColumns.Count;
        LinesCleared += lineCount;

        // 3. Scoring.
        var cleared = linkedQuestions.Count > 0 || lineCount > 0;
        Streak = cleared ? Streak + 1 : 0;
        var multiplier = cleared ? Math.Min(4.0, 1.0 + 0.5 * (Streak - 1)) : 1.0;

        var points = piece.Shape.Count; // 1 point per cell placed
        if (cleared)
        {
            var linkedCells = result.LinkedPieces.Sum(linked => linked.Shape.Count);
            var blastedCells = result.BlastedPieces.Sum(blasted => blasted.Shape.Count);
            var clearPoints = 0;
            if (linkedQuestions.Count > 0)
            {
                clearPoints += 60 + 5 * linkedCells;
            }

            if (lineCount > 0)
            {
                clearPoints += 100 * lineCount * lineCount + 3 * blastedCells;
            }

            points += (int)Math.Round(clearPoints * multiplier);

            if (boardPieces.Count == 0)
            {
                result.PerfectClear = true;
                points += 500;
            }
        }

        if (wrong)
        {
            points -= 25;
            Streak = 0;
        }

        BestStreak = Math.Max(BestStreak, Streak);
        var before = Score;
        Score = Math.Max(0, Score + points);

        result.PointsGained = Score - before;
        result.Score = Score;
        result.Streak = Streak;
        result.Multiplier = multiplier;
        result.Headline = BuildHeadline(linkedQuestions.Count > 0, lineCount, wrong, result.PerfectClear);

        // 4. New pieces once the tray is empty, then check whether anything still fits.
        if (Hearts > 0 && tray.All(trayPiece => trayPiece is null))
        {
            GenerateWave();
            result.NewWave = true;
        }

        CheckGameOver();
        result.GameOver = IsGameOver;
        return result;
    }

    private static string BuildHeadline(bool linked, int lineCount, bool wrong, bool perfect)
    {
        if (perfect)
        {
            return "PERFECT CLEAR!";
        }

        if (linked && lineCount > 0)
        {
            return lineCount == 1 ? "MATCH + BLAST!" : $"MATCH + {lineCount}× BLAST!";
        }

        if (linked)
        {
            return "MATCH!";
        }

        if (lineCount > 0)
        {
            return lineCount == 1 ? "LINE BLAST!" : $"{lineCount}× BLAST!";
        }

        return wrong ? "WRONG MATCH" : string.Empty;
    }

    private void CheckGameOver() =>
        IsGameOver = Hearts == 0 || !tray.Any(trayPiece => trayPiece is not null && HasAnyPlacement(trayPiece));

    // ---------- Waves ----------

    private void GenerateWave()
    {
        var pair = DrawPair();
        var decoyIsAnswer = random.NextDouble() < 0.6;
        var decoyPair = PickDecoyPair(pair, decoyIsAnswer);

        BlastPiece[]? best = null;
        var bestFit = -1;

        // Try a few shape combinations so the wave fits on the board. Later attempts use smaller shapes.
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var maxCells = attempt < 15 ? int.MaxValue : attempt < 28 ? 5 : 4;
            var questionShape = BlastShapes.Pick(random, maxCells);
            var answerShape = BlastShapes.Pick(random, maxCells);

            // The decoy shares its shape with the piece it imitates, so shape never gives the answer away.
            var wave = new[]
            {
                CreatePiece(pair, BlastKind.Question, questionShape),
                CreatePiece(pair, BlastKind.Answer, answerShape),
                decoyIsAnswer
                    ? CreatePiece(decoyPair, BlastKind.Answer, answerShape)
                    : CreatePiece(decoyPair, BlastKind.Question, questionShape)
            };

            var fit = wave.Count(HasAnyPlacement);
            if (fit > bestFit)
            {
                best = wave;
                bestFit = fit;
            }

            if (fit == wave.Length)
            {
                break;
            }
        }

        var order = best!.OrderBy(_ => random.Next()).ToArray();
        for (var slot = 0; slot < TraySize; slot++)
        {
            tray[slot] = order[slot];
        }

        Waves++;
    }

    private BlastPiece CreatePiece(int pairIndex, BlastKind kind, BlastShape shape)
    {
        var block = blocks[pairIndex];
        return new BlastPiece
        {
            Id = $"piece-{nextPieceId++}",
            PairIndex = pairIndex,
            Kind = kind,
            Text = kind == BlastKind.Question ? block.Term : block.Definition,
            Shape = shape.Cells,
            Width = shape.Width,
            Height = shape.Height,
            Shade = random.Next(4)
        };
    }

    /// <summary>Next quiz pair from a shuffled deck, so every pair comes round before any repeats.</summary>
    private int DrawPair()
    {
        var active = boardPieces.Where(piece => !piece.IsJunk).Select(piece => piece.PairIndex).ToHashSet();

        for (var attempt = 0; attempt < blocks.Count; attempt++)
        {
            if (deck.Count == 0)
            {
                RefillDeck();
            }

            var candidate = deck.Dequeue();
            if (!active.Contains(candidate))
            {
                return candidate;
            }

            deck.Enqueue(candidate); // already waiting on the board, try again later
        }

        if (deck.Count == 0)
        {
            RefillDeck();
        }

        return deck.Dequeue();
    }

    private void RefillDeck()
    {
        foreach (var index in Enumerable.Range(0, blocks.Count).OrderBy(_ => random.Next()))
        {
            deck.Enqueue(index);
        }
    }

    private int PickDecoyPair(int mainPair, bool decoyIsAnswer)
    {
        if (decoyIsAnswer && random.NextDouble() < 0.5)
        {
            // Twist: sometimes the "decoy" answer really belongs to a question already waiting on the board.
            var waiting = boardPieces
                .Where(piece => piece.IsQuestion && !piece.IsJunk && piece.PairIndex != mainPair)
                .Select(piece => piece.PairIndex)
                .Distinct()
                .ToList();
            if (waiting.Count > 0)
            {
                return waiting[random.Next(waiting.Count)];
            }
        }

        var choice = random.Next(blocks.Count - 1);
        return choice >= mainPair ? choice + 1 : choice;
    }
}

