using SnapBlast.Models;

namespace SnapBlast.Game;

/// <summary>
/// Endless Block Blast with quiz pieces.
///
/// Rules:
///  1. Waves offer up to 3 unique usable question/answer blocks. Never offer a half
///     already active on the board. Prefer a fresh pair and a same-kind, same-shape decoy.
///  2. Place either kind first. An edge-adjacent correct counterpart wins over unrelated contacts.
///     Clear one pair per placement; prefer the largest shared edge, then the top-left counterpart.
///  3. If only incorrect opposite-kind contacts exist, the new piece becomes junk and costs one heart.
///  4. Fill a whole row or column to blast it. Every piece touching that line is removed completely,
///     so no half pieces are ever left behind.
///  5. Missed questions are retried using only missing halves, with two intervening
///     waves after an offer when other questions are available.
///  6. The game ends at zero hearts, when no tray piece fits, or when every usable
///     question and answer is already on the board and there is no unique piece to offer.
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
    private readonly Queue<int> retryQueue = new();
    public const int RetryGapWaves = 2;
    private readonly Dictionary<int, int> retryNotBeforeWave = new();
    public int PendingRetries => retryQueue.Count;
    public bool NoUniqueBlocksAvailable { get; private set; }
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
        retryQueue.Clear();
        retryNotBeforeWave.Clear();
        NoUniqueBlocksAvailable = false;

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

    /// <summary>Active opposite-kind neighbors that could interact, without exposing correctness.</summary>
    public List<BlastPiece> GetInteractionCandidates(BlastPiece piece, int row, int column) =>
        GetTouchedPieces(piece, row, column)
            .Where(neighbor => !neighbor.IsJunk && neighbor.Kind != piece.Kind)
            .ToList();

    private int SharedEdgeCount(BlastPiece piece, BlastPiece neighbor) =>
        piece.Cells.Sum(cell => Directions.Count(direction =>
            ReferenceEquals(GetPieceAt(cell.Row + direction.Row, cell.Column + direction.Column), neighbor)));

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

        // 1. Both placement orders work. A correct neighbor always takes priority.
        //    Count shared cell edges, not bounding-box contact. Only one pair can resolve per move.
        var candidates = GetInteractionCandidates(piece, row, column)
            .OrderByDescending(neighbor => SharedEdgeCount(piece, neighbor))
            .ThenBy(neighbor => neighbor.Row)
            .ThenBy(neighbor => neighbor.Column)
            .ThenBy(neighbor => neighbor.Id, StringComparer.Ordinal)
            .ToList();
        var match = candidates.FirstOrDefault(neighbor => neighbor.PairIndex == piece.PairIndex);
        var wrong = match is null && candidates.Count > 0;
        var counterpart = match ?? candidates.FirstOrDefault();
        if (counterpart is not null)
        {
            result.InteractionQuestion = piece.IsQuestion ? piece : counterpart;
            result.InteractionAnswer = piece.IsQuestion ? counterpart : piece;
        }

        if (match is not null)
        {
            removed.Add(piece);
            removed.Add(match);
            result.LinkedPieces.AddRange(removed);
            MatchedPairs++;
            // A correct match made before or during a scheduled retry satisfies it.
            retryNotBeforeWave.Remove(piece.PairIndex);
            if (retryQueue.Contains(piece.PairIndex))
            {
                var remaining = retryQueue.Where(index => index != piece.PairIndex).ToArray();
                retryQueue.Clear();
                foreach (var index in remaining) retryQueue.Enqueue(index);
            }
        }
        else if (wrong)
        {
            piece.IsJunk = true;
            result.WrongMatch = true;
            WrongMatches++;
            Hearts = Math.Max(0, Hearts - 1);
            var missed = result.InteractionQuestion!.PairIndex;
            missedPairs.Add(missed);
            if (!retryQueue.Contains(missed))
            {
                retryQueue.Enqueue(missed);
                retryNotBeforeWave[missed] = Waves + 1;
            }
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
        var cleared = match is not null || lineCount > 0;
        Streak = cleared && !wrong ? Streak + 1 : 0;
        var multiplier = cleared && !wrong ? Math.Min(4.0, 1.0 + 0.5 * (Streak - 1)) : 1.0;

        var points = piece.Shape.Count; // 1 point per cell placed
        if (cleared)
        {
            var linkedCells = result.LinkedPieces.Sum(linked => linked.Shape.Count);
            var blastedCells = result.BlastedPieces.Sum(blasted => blasted.Shape.Count);
            var clearPoints = 0;
            if (match is not null)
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
        result.Headline = BuildHeadline(match is not null, lineCount, wrong, result.PerfectClear);

        // 4. New pieces once the tray is empty, then check whether anything still fits.
        if (Hearts > 0 && tray.All(trayPiece => trayPiece is null))
        {
            GenerateWave();
            result.NewWave = !NoUniqueBlocksAvailable;
        }

        CheckGameOver();
        result.GameOver = IsGameOver;
        return result;
    }

    private static string BuildHeadline(bool linked, int lineCount, bool wrong, bool perfect)
    {
        if (wrong)
        {
            return "WRONG MATCH";
        }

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

        return string.Empty;
    }

    private void CheckGameOver() =>
        IsGameOver = Hearts == 0 || !tray.Any(trayPiece => trayPiece is not null && HasAnyPlacement(trayPiece));

    // ---------- Waves ----------

    private void GenerateWave()
    {
        var nextWave = Waves + 1;
        // Junk still occupies cells but is not a usable question or answer.
        var active = boardPieces.Where(piece => !piece.IsJunk)
            .Select(piece => (piece.PairIndex, piece.Kind)).ToHashSet();
        var selected = new List<(int PairIndex, BlastKind Kind)>();
        var pending = retryQueue.ToHashSet();
        var allPairs = Enumerable.Range(0, blocks.Count).ToArray();

        bool Available(int pair, BlastKind kind) =>
            !active.Contains((pair, kind)) && !selected.Contains((pair, kind));
        bool HasMissing(int pair) => Available(pair, BlastKind.Question) || Available(pair, BlastKind.Answer);
        bool BothMissing(int pair) => Available(pair, BlastKind.Question) && Available(pair, BlastKind.Answer);
        bool HasBoardHalf(int pair) => active.Contains((pair, BlastKind.Question)) || active.Contains((pair, BlastKind.Answer));
        bool Ready(int pair) => !retryNotBeforeWave.TryGetValue(pair, out var due) || nextWave >= due;
        bool Ordinary(int pair) => !pending.Contains(pair);

        void Add(int pair, BlastKind kind)
        {
            if (selected.Count < TraySize && Available(pair, kind)) selected.Add((pair, kind));
        }
        void AddMissing(int pair)
        {
            Add(pair, BlastKind.Question);
            Add(pair, BlastKind.Answer);
        }

        // Oldest eligible retry first. A retry with both halves on the board is deferred.
        // Do not remove a retry until the player actually matches the pair.
        int? retry = null;
        foreach (var pair in retryQueue)
        {
            if (Ready(pair) && HasMissing(pair)) { retry = pair; break; }
        }
        if (retry is int retryPair) AddMissing(retryPair);

        // Keep the familiar fresh pair + decoy whenever space in the tray allows it.
        // A single missing retry half can be followed by a whole fresh pair.
        if (TraySize - selected.Count >= 2)
        {
            var fresh = DrawPair(pair => Ordinary(pair) && BothMissing(pair));
            if (fresh is int freshPair) AddMissing(freshPair);
        }

        // Fill with unique halves only. Prefer a waiting counterpart sometimes, just
        // like the original helpful decoy, or choose another eligible quiz item.
        while (selected.Count < TraySize)
        {
            var candidates = allPairs.Where(pair => Ordinary(pair) && HasMissing(pair)).ToArray();
            if (candidates.Length == 0) break;
            var waiting = candidates.Where(HasBoardHalf).ToArray();
            var pair = waiting.Length > 0 && random.NextDouble() < 0.5
                ? waiting[random.Next(waiting.Length)]
                : candidates[random.Next(candidates.Length)];
            var kinds = new[] { BlastKind.Question, BlastKind.Answer }
                .Where(kind => Available(pair, kind)).ToArray();
            Add(pair, kinds[random.Next(kinds.Length)]);
        }

        // Tiny quizzes may run out of ordinary identities during a cooldown.
        // Prefer a short tray to flooding it with retry pairs. Only relax the
        // cooldown when otherwise there would be no new pieces at all.
        if (selected.Count == 0)
        {
            foreach (var pair in retryQueue)
            {
                if (!HasMissing(pair)) continue;
                AddMissing(pair);
                break;
            }
        }

        // Rotate every actually offered retry and apply its cooldown. Never let a
        // normal draw or a decoy bypass that cooldown and introduce duplicates.
        var offered = selected.Select(item => item.PairIndex).Distinct()
            .Where(pending.Contains).ToArray();
        if (offered.Length > 0)
        {
            var remaining = retryQueue.Where(pair => !offered.Contains(pair)).ToArray();
            retryQueue.Clear();
            foreach (var pair in remaining) retryQueue.Enqueue(pair);
            foreach (var pair in offered)
            {
                retryQueue.Enqueue(pair);
                retryNotBeforeWave[pair] = nextWave + RetryGapWaves + 1;
            }
        }

        Array.Clear(tray);
        NoUniqueBlocksAvailable = selected.Count == 0;
        if (NoUniqueBlocksAvailable) return;

        BlastPiece[]? best = null;
        var bestFit = -1;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var maxCells = attempt < 15 ? int.MaxValue : attempt < 28 ? 5 : 4;
            var questionShape = BlastShapes.Pick(random, maxCells);
            var answerShape = BlastShapes.Pick(random, maxCells);
            // All same-kind pieces in a wave share a shape, retaining the
            // original decoy rule without leaking the correct answer via shape.
            var wave = selected.Select(item => CreatePiece(item.PairIndex, item.Kind,
                item.Kind == BlastKind.Question ? questionShape : answerShape)).ToArray();
            var fit = wave.Count(HasAnyPlacement);
            if (fit > bestFit)
            {
                best = wave;
                bestFit = fit;
            }
            if (fit == wave.Length) break;
        }

        var order = best!.OrderBy(_ => random.Next()).ToArray();
        for (var slot = 0; slot < order.Length; slot++) tray[slot] = order[slot];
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

    /// <summary>Draw an eligible pair from the shuffled deck, keeping skipped items for later.</summary>
    private int? DrawPair(Func<int, bool> eligible)
    {
        if (!Enumerable.Range(0, blocks.Count).Any(eligible)) return null;
        // Start a new cycle only if the remaining deck cannot supply an eligible pair.
        if (!deck.Any(eligible))
        {
            deck.Clear();
            foreach (var index in Enumerable.Range(0, blocks.Count).OrderBy(_ => random.Next()))
                deck.Enqueue(index);
        }
        var count = deck.Count;
        for (var attempt = 0; attempt < count; attempt++)
        {
            var candidate = deck.Dequeue();
            if (eligible(candidate)) return candidate;
            deck.Enqueue(candidate);
        }
        return null;
    }
}
