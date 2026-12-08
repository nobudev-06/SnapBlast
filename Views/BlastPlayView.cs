using Microsoft.Maui.Dispatching;
using SnapBlast.Game;
using SnapBlast.Models;

namespace SnapBlast.Views;

public sealed class BlastDropEventArgs(BlastPiece piece, int row, int column) : EventArgs
{
    public BlastPiece Piece { get; } = piece;
    public int Row { get; } = row;
    public int Column { get; } = column;
}

/// <summary>
/// Draws the 8x8 board, the tray of three pieces and all the effects, and handles dragging.
/// Full-length text is shown in the page's reading panel (see PieceInspected), because text inside
/// irregular block shapes can only ever be a short preview.
/// </summary>
public sealed class BlastPlayView : GraphicsView
{
    private const float TrayRowHeight = 58f;
    private const float TrayGap = 6f;
    private const float DyingDuration = 0.45f;
    private const float LineFlashDuration = 0.5f;

    private static readonly Color BoardBackground = Color.FromArgb("#E8DFF5");
    private static readonly Color EmptyCell = Color.FromArgb("#D8CDE8");
    private static readonly Color Ink = Color.FromArgb("#172033");
    private static readonly Color Gold = Color.FromArgb("#FFC93C");
    private static readonly Color Danger = Color.FromArgb("#E5484D");
    private static readonly Color QuestionStroke = Color.FromArgb("#8F74D0");
    private static readonly Color AnswerStroke = Color.FromArgb("#5AAE8F");
    private static readonly Color JunkFill = Color.FromArgb("#CFCFD8");
    private static readonly Color JunkStroke = Color.FromArgb("#8A8A98");
    private static readonly Color InvalidFill = Color.FromArgb("#F4B6B6");
    private static readonly Color InvalidStroke = Color.FromArgb("#D64545");

    private static readonly Color[] QuestionFills =
    {
        Color.FromArgb("#D9CDF7"), Color.FromArgb("#CDBFF3"), Color.FromArgb("#E4D9FB"), Color.FromArgb("#D3C5F6")
    };

    private static readonly Color[] AnswerFills =
    {
        Color.FromArgb("#C9EBDD"), Color.FromArgb("#BCE4D3"), Color.FromArgb("#D8F2E7"), Color.FromArgb("#C2E9D8")
    };

    private static readonly Color[] ConfettiColors =
    {
        Color.FromArgb("#FFC93C"), Color.FromArgb("#7654D6"), Color.FromArgb("#329B61"),
        Color.FromArgb("#FF7AA2"), Color.FromArgb("#4DA8DA")
    };

    private readonly Random rng = new();
    private readonly bool isTouchDevice;

    // Dragging
    private BlastPiece? dragging;
    private float dragX;
    private float dragY;
    private bool ghostActive;
    private bool ghostValid;
    private int ghostRow;
    private int ghostColumn;
    private readonly List<BlastPiece> ghostTouched = [];
    private BlastPiece? inspected;

    // Effects
    private readonly List<Particle> particles = [];
    private readonly List<Popup> popups = [];
    private readonly List<Dying> dying = [];
    private readonly List<LineFlash> lineFlashes = [];
    private readonly List<PieceFlash> pieceFlashes = [];
    private float shakeLeft;
    private float shakeTotal = 1f;
    private float shakePower;
    private IDispatcherTimer? timer;
    private DateTime lastTick;

    public static readonly BindableProperty EngineProperty = BindableProperty.Create(
        nameof(Engine), typeof(BlastEngine), typeof(BlastPlayView), propertyChanged: OnEngineChanged);

    public BlastPlayView()
    {
        isTouchDevice = DeviceInfo.Current.Platform == DevicePlatform.Android
                        || DeviceInfo.Current.Platform == DevicePlatform.iOS;
        Drawable = new BlastDrawable(this);
        BackgroundColor = Colors.Transparent;
        StartInteraction += OnStartInteraction;
        DragInteraction += OnDragInteraction;
        EndInteraction += OnEndInteraction;
        CancelInteraction += OnCancelInteraction;
    }

    public event EventHandler<BlastDropEventArgs>? PieceDropped;
    public event EventHandler? DropRejected;

    /// <summary>Raised when the player touches a tray piece or a piece on the board, so the page can show its full text.</summary>
    public event Action<BlastPiece>? PieceInspected;

    public BlastEngine? Engine
    {
        get => (BlastEngine?)GetValue(EngineProperty);
        set => SetValue(EngineProperty, value);
    }

    public void Refresh() => Invalidate();

    private static void OnEngineChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((BlastPlayView)bindable).Invalidate();

    // Fingers cover the piece, so on touch screens the piece floats above the fingertip.
    private float AimOffset => isTouchDevice ? 60f : 0f;

    // ---------- Layout ----------

    private (RectF Board, float Cell) GetBoard()
    {
        var width = (float)Width;
        var height = (float)Height;
        var trayHeight = BlastEngine.TraySize * (TrayRowHeight + TrayGap);
        var size = MathF.Min(MathF.Min(width - 16f, height - trayHeight - 34f), 440f);
        size = MathF.Max(size, 160f);
        var board = new RectF((width - size) / 2f, 8f, size, size);
        return (board, size / BlastEngine.BoardSize);
    }

    private RectF GetTrayRowRect(int slot)
    {
        var (board, _) = GetBoard();
        var top = board.Bottom + 30f;
        return new RectF(8f, top + slot * (TrayRowHeight + TrayGap), (float)Width - 16f, TrayRowHeight);
    }

    private bool TryGetBoardCell(PointF point, out int row, out int column)
    {
        var (board, cell) = GetBoard();
        column = (int)MathF.Floor((point.X - board.Left) / cell);
        row = (int)MathF.Floor((point.Y - board.Top) / cell);
        return board.Contains(point) && row is >= 0 and < BlastEngine.BoardSize && column is >= 0 and < BlastEngine.BoardSize;
    }

    // ---------- Input ----------

    private void OnStartInteraction(object? sender, TouchEventArgs e)
    {
        if (Engine is null || e.Touches.Length == 0)
        {
            return;
        }

        var point = e.Touches[0];

        for (var slot = 0; slot < BlastEngine.TraySize; slot++)
        {
            var piece = Engine.Tray[slot];
            if (piece is not null && GetTrayRowRect(slot).Contains(point))
            {
                dragging = piece;
                dragX = point.X;
                dragY = point.Y;
                inspected = null;
                PieceInspected?.Invoke(piece);
                UpdateGhost(point);
                return;
            }
        }

        if (TryGetBoardCell(point, out var row, out var column) && Engine.GetPieceAt(row, column) is { } placed)
        {
            inspected = placed;
            PieceInspected?.Invoke(placed);
            Invalidate();
        }
    }

    private void OnDragInteraction(object? sender, TouchEventArgs e)
    {
        if (dragging is null || e.Touches.Length == 0)
        {
            return;
        }

        var point = e.Touches[0];
        dragX = point.X;
        dragY = point.Y;
        UpdateGhost(point);
    }

    private void OnEndInteraction(object? sender, TouchEventArgs e)
    {
        if (dragging is null)
        {
            return;
        }

        var piece = dragging;
        var dropped = ghostActive && ghostValid;
        var rejected = ghostActive && !ghostValid;
        var row = ghostRow;
        var column = ghostColumn;

        dragging = null;
        ghostActive = false;
        ghostValid = false;
        ghostTouched.Clear();
        Invalidate();

        if (dropped)
        {
            PieceDropped?.Invoke(this, new BlastDropEventArgs(piece, row, column));
        }
        else if (rejected)
        {
            DropRejected?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnCancelInteraction(object? sender, EventArgs e)
    {
        dragging = null;
        ghostActive = false;
        ghostValid = false;
        ghostTouched.Clear();
        Invalidate();
    }

    private void UpdateGhost(PointF point)
    {
        ghostActive = false;
        ghostValid = false;
        ghostTouched.Clear();

        if (dragging is not null && Engine is not null)
        {
            var (board, cell) = GetBoard();
            var aimX = point.X;
            var aimY = point.Y - AimOffset;

            // Only snap to the board when the piece is over it.
            if (aimX > board.Left - cell && aimX < board.Right + cell && aimY > board.Top - cell && aimY < board.Bottom + cell)
            {
                ghostColumn = (int)MathF.Round((aimX - board.Left) / cell - dragging.Width / 2f);
                ghostRow = (int)MathF.Round((aimY - board.Top) / cell - dragging.Height / 2f);
                ghostActive = true;
                ghostValid = Engine.CanPlace(dragging, ghostRow, ghostColumn);
                if (ghostValid)
                {
                    ghostTouched.AddRange(Engine.GetInteractionCandidates(dragging, ghostRow, ghostColumn));
                }
            }
        }

        Invalidate();
    }

    // ---------- Effects ----------

    /// <summary>Plays the clear / match / wrong-match effects for a move the engine just resolved.</summary>
    public void PlayEffects(BlastPlaceResult result)
    {
        if (Width <= 0 || Height <= 0 || result.Placed is null)
        {
            return;
        }

        var (board, cell) = GetBoard();
        var lineCount = result.ClearedRows.Count + result.ClearedColumns.Count;

        foreach (var piece in result.LinkedPieces)
        {
            AddDying(piece, board, cell, Gold, 6);
        }

        foreach (var piece in result.BlastedPieces)
        {
            AddDying(piece, board, cell, Colors.White, 4);
        }

        foreach (var row in result.ClearedRows)
        {
            lineFlashes.Add(new LineFlash { IsRow = true, Index = row });
        }

        foreach (var column in result.ClearedColumns)
        {
            lineFlashes.Add(new LineFlash { IsRow = false, Index = column });
        }

        // Every placement gets a quick "pop" so the board feels responsive.
        if (result.Placed.IsPlaced)
        {
            pieceFlashes.Add(new PieceFlash
            {
                Piece = result.Placed,
                Color = result.WrongMatch ? Danger : Colors.White,
                Duration = result.WrongMatch ? 0.6f : 0.25f
            });
        }

        var centerX = board.Left + board.Width / 2f;
        var centerY = board.Top + board.Height * 0.42f;

        if (!string.IsNullOrEmpty(result.Headline))
        {
            popups.Add(new Popup
            {
                Text = result.Headline,
                X = centerX,
                Y = centerY,
                Duration = 1.1f,
                Size = result.WrongMatch ? 30f : 36f,
                Color = result.WrongMatch ? Danger : Gold
            });
        }

        if (result.Streak >= 2 && !result.WrongMatch)
        {
            popups.Add(new Popup
            {
                Text = $"COMBO ×{result.Streak}",
                X = centerX,
                Y = centerY + 42f,
                Duration = 1.2f,
                Size = 22f,
                Color = Color.FromArgb("#FF7AA2")
            });
        }

        if (result.WrongMatch)
        {
            popups.Add(new Popup { Text = "ONE HEART LOST", X = centerX, Y = centerY + 42f,
                Duration = 1.2f, Size = 20f, Color = Danger });
        }
        if (result.IsNewHighScore && !result.GameOver)
        {
            popups.Add(new Popup { Text = "NEW BEST!", X = centerX, Y = board.Top + 22f,
                Duration = 1.6f, Size = 23f, Color = Gold });
        }

        if (result.PointsGained != 0)
        {
            popups.Add(new Popup
            {
                Text = result.PointsGained > 0 ? $"+{result.PointsGained}" : result.PointsGained.ToString(),
                X = board.Left + (result.Placed.Column + result.Placed.Width / 2f) * cell,
                Y = board.Top + (result.Placed.Row + result.Placed.Height / 2f) * cell,
                Duration = 0.9f,
                Size = 20f,
                Color = result.PointsGained > 0 ? Colors.White : Danger
            });
        }

        if (result.PerfectClear && !result.WrongMatch)
        {
            SpawnConfetti(board);
            Shake(10f, 0.5f);
        }
        else if (result.WrongMatch)
        {
            Shake(9f, 0.35f);
        }
        else if (lineCount > 0)
        {
            Shake(3f + 3f * lineCount, 0.25f + 0.06f * lineCount);
        }
        else if (result.LinkedPieces.Count > 0)
        {
            Shake(3f, 0.2f);
        }

        EnsureTimer();
    }

    private void AddDying(BlastPiece piece, RectF board, float cell, Color flash, int burst)
    {
        dying.Add(new Dying { Piece = piece, Flash = flash });
        var (fill, _, _) = PaletteFor(piece);
        foreach (var gridCell in piece.Cells)
        {
            SpawnBurst(
                board.Left + (gridCell.Column + 0.5f) * cell,
                board.Top + (gridCell.Row + 0.5f) * cell,
                fill,
                burst,
                260f);
        }
    }

    private void SpawnBurst(float x, float y, Color color, int count, float speed)
    {
        for (var i = 0; i < count && particles.Count < 600; i++)
        {
            var angle = rng.NextSingle() * MathF.PI * 2f;
            var velocity = speed * (0.35f + rng.NextSingle() * 0.65f);
            var life = 0.45f + rng.NextSingle() * 0.5f;
            particles.Add(new Particle
            {
                X = x,
                Y = y,
                Vx = MathF.Cos(angle) * velocity,
                Vy = MathF.Sin(angle) * velocity - 80f,
                Life = life,
                MaxLife = life,
                Size = 3f + rng.NextSingle() * 5f,
                Color = rng.Next(4) == 0 ? Gold : color,
                Square = rng.Next(2) == 0
            });
        }
    }

    private void SpawnConfetti(RectF board)
    {
        for (var i = 0; i < 140 && particles.Count < 600; i++)
        {
            var life = 1.2f + rng.NextSingle() * 0.9f;
            particles.Add(new Particle
            {
                X = board.Left + rng.NextSingle() * board.Width,
                Y = board.Top + rng.NextSingle() * board.Height * 0.3f,
                Vx = (rng.NextSingle() - 0.5f) * 220f,
                Vy = rng.NextSingle() * 160f - 120f,
                Life = life,
                MaxLife = life,
                Size = 4f + rng.NextSingle() * 5f,
                Color = ConfettiColors[rng.Next(ConfettiColors.Length)],
                Square = true
            });
        }
    }

    private void Shake(float power, float duration)
    {
        if (power >= shakePower * (shakeLeft / shakeTotal))
        {
            shakePower = power;
            shakeLeft = duration;
            shakeTotal = duration;
        }
    }

    private void EnsureTimer()
    {
        if (Dispatcher is null)
        {
            return;
        }

        if (timer is null)
        {
            timer = Dispatcher.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(16);
            timer.Tick += OnTick;
        }

        if (!timer.IsRunning)
        {
            lastTick = DateTime.UtcNow;
            timer.Start();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        var dt = MathF.Min((float)(now - lastTick).TotalSeconds, 0.05f);
        lastTick = now;

        Step(dt);
        Invalidate();

        if (!HasActiveEffects)
        {
            timer?.Stop();
        }
    }

    private bool HasActiveEffects =>
        particles.Count + popups.Count + dying.Count + lineFlashes.Count + pieceFlashes.Count > 0 || shakeLeft > 0f;

    private void Step(float dt)
    {
        for (var i = particles.Count - 1; i >= 0; i--)
        {
            var particle = particles[i];
            particle.Life -= dt;
            if (particle.Life <= 0f)
            {
                particles.RemoveAt(i);
                continue;
            }

            particle.Vy += 900f * dt;
            particle.X += particle.Vx * dt;
            particle.Y += particle.Vy * dt;
        }

        for (var i = popups.Count - 1; i >= 0; i--)
        {
            popups[i].Age += dt;
            if (popups[i].Age >= popups[i].Duration)
            {
                popups.RemoveAt(i);
            }
        }

        for (var i = dying.Count - 1; i >= 0; i--)
        {
            dying[i].Age += dt;
            if (dying[i].Age >= DyingDuration)
            {
                dying.RemoveAt(i);
            }
        }

        for (var i = lineFlashes.Count - 1; i >= 0; i--)
        {
            lineFlashes[i].Age += dt;
            if (lineFlashes[i].Age >= LineFlashDuration)
            {
                lineFlashes.RemoveAt(i);
            }
        }

        for (var i = pieceFlashes.Count - 1; i >= 0; i--)
        {
            pieceFlashes[i].Age += dt;
            if (pieceFlashes[i].Age >= pieceFlashes[i].Duration)
            {
                pieceFlashes.RemoveAt(i);
            }
        }

        shakeLeft = MathF.Max(0f, shakeLeft - dt);
    }

    private void ApplyShake(ICanvas canvas)
    {
        if (shakeLeft <= 0f)
        {
            return;
        }

        var magnitude = shakePower * (shakeLeft / shakeTotal);
        canvas.Translate((rng.NextSingle() * 2f - 1f) * magnitude, (rng.NextSingle() * 2f - 1f) * magnitude);
    }

    private sealed class Particle
    {
        public float X, Y, Vx, Vy, Life, MaxLife, Size;
        public Color Color = Colors.White;
        public bool Square;
    }

    private sealed class Popup
    {
        public string Text = string.Empty;
        public float X, Y, Age, Duration, Size;
        public Color Color = Colors.White;
    }

    private sealed class Dying
    {
        public BlastPiece Piece = null!;
        public float Age;
        public Color Flash = Colors.White;
    }

    private sealed class LineFlash
    {
        public bool IsRow;
        public int Index;
        public float Age;
    }

    private sealed class PieceFlash
    {
        public BlastPiece Piece = null!;
        public Color Color = Colors.White;
        public float Age;
        public float Duration;
    }

    // ---------- Drawing helpers ----------

    private static (Color Fill, Color Stroke, Color Text) PaletteFor(BlastPiece piece)
    {
        if (piece.IsJunk)
        {
            return (JunkFill, JunkStroke, Ink);
        }

        return piece.IsQuestion
            ? (QuestionFills[piece.Shade % QuestionFills.Length], QuestionStroke, Ink)
            : (AnswerFills[piece.Shade % AnswerFills.Length], AnswerStroke, Ink);
    }

    private static Color Mix(Color a, Color b, float t) =>
        new(a.Red + (b.Red - a.Red) * t,
            a.Green + (b.Green - a.Green) * t,
            a.Blue + (b.Blue - a.Blue) * t,
            a.Alpha + (b.Alpha - a.Alpha) * t);

    /// <summary>Fills a piece as ONE connected shape (no seams) with an outline around its outer edge only.</summary>
    private static void DrawShape(ICanvas canvas, BlastPiece piece, float x, float y, float cell, Color fill, Color stroke, float scale = 1f)
    {
        var size = cell * scale;
        var left = x + piece.Width * cell / 2f - piece.Width * size / 2f;
        var top = y + piece.Height * cell / 2f - piece.Height * size / 2f;

        canvas.FillColor = fill;
        foreach (var c in piece.Shape)
        {
            canvas.FillRectangle(left + c.Column * size, top + c.Row * size, size + 0.6f, size + 0.6f);
        }

        DrawEdges(canvas, piece, left, top, size, stroke, MathF.Max(1.5f, size / 12f));
    }

    private static void DrawEdges(ICanvas canvas, BlastPiece piece, float left, float top, float size, Color color, float strokeSize)
    {
        canvas.StrokeColor = color;
        canvas.StrokeSize = strokeSize;
        foreach (var c in piece.Shape)
        {
            var x = left + c.Column * size;
            var y = top + c.Row * size;
            if (!piece.HasCell(c.Row - 1, c.Column)) canvas.DrawLine(x, y, x + size, y);
            if (!piece.HasCell(c.Row + 1, c.Column)) canvas.DrawLine(x, y + size, x + size, y + size);
            if (!piece.HasCell(c.Row, c.Column - 1)) canvas.DrawLine(x, y, x, y + size);
            if (!piece.HasCell(c.Row, c.Column + 1)) canvas.DrawLine(x + size, y, x + size, y + size);
        }
    }

    private static int EstimateLines(string text, int charsPerLine)
    {
        var lines = 1;
        var current = 0;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current == 0)
            {
                current = word.Length;
            }
            else if (current + 1 + word.Length <= charsPerLine)
            {
                current += 1 + word.Length;
            }
            else
            {
                lines++;
                current = word.Length;
            }

            while (current > charsPerLine)
            {
                lines++;
                current -= charsPerLine;
            }
        }

        return lines;
    }

    /// <summary>Picks the largest font that fits the box; if even the smallest does not, shortens the text with an ellipsis.</summary>
    private static void DrawFittedText(ICanvas canvas, string text, float x, float y, float width, float height, Color color, float maxFont, float minFont)
    {
        var size = maxFont;
        var shown = text;

        while (true)
        {
            var charsPerLine = Math.Max(1, (int)(width / (size * 0.52f)));
            var lines = (int)(height / (size * 1.25f));

            if (lines >= 1 && EstimateLines(text, charsPerLine) <= lines)
            {
                break;
            }

            if (size <= minFont)
            {
                var limit = charsPerLine * Math.Max(1, lines);
                shown = text.Length <= limit ? text : text[..Math.Max(1, limit - 1)].TrimEnd() + "…";
                break;
            }

            size -= 0.5f;
        }

        canvas.FontColor = color;
        canvas.FontSize = size;
        canvas.DrawString(shown, x, y, width, height, HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    // ---------- Drawable ----------

    private sealed class BlastDrawable(BlastPlayView owner) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            if (owner.Width <= 0 || owner.Height <= 0)
            {
                return;
            }

            var (board, cell) = owner.GetBoard();

            canvas.SaveState();
            owner.ApplyShake(canvas);
            DrawBoardBase(canvas, board, cell);
            DrawPlacedPieces(canvas, board, cell);
            DrawPieceFlashes(canvas, board, cell);
            DrawLineFlashes(canvas, board, cell);
            DrawDyingPieces(canvas, board, cell);
            DrawGhost(canvas, board, cell);
            canvas.RestoreState();

            DrawTray(canvas, board);
            DrawFloatingPiece(canvas, cell);
            DrawParticles(canvas);
            DrawPopups(canvas);
        }

        private void DrawBoardBase(ICanvas canvas, RectF board, float cell)
        {
            canvas.FillColor = Application.Current?.RequestedTheme == AppTheme.Dark ? Color.FromArgb("#332B45") : BoardBackground;
            canvas.FillRoundedRectangle(board.Left - 4f, board.Top - 4f, board.Width + 8f, board.Height + 8f, 16f);

            canvas.FillColor = Application.Current?.RequestedTheme == AppTheme.Dark ? Color.FromArgb("#443857") : EmptyCell;
            for (var row = 0; row < BlastEngine.BoardSize; row++)
            {
                for (var column = 0; column < BlastEngine.BoardSize; column++)
                {
                    canvas.FillRoundedRectangle(
                        board.Left + column * cell + 1.5f,
                        board.Top + row * cell + 1.5f,
                        cell - 3f,
                        cell - 3f,
                        4f);
                }
            }
        }

        private void DrawPlacedPieces(ICanvas canvas, RectF board, float cell)
        {
            if (owner.Engine is null)
            {
                return;
            }

            foreach (var piece in owner.Engine.BoardPieces)
            {
                var (fill, stroke, textColor) = PaletteFor(piece);
                var x = board.Left + piece.Column * cell;
                var y = board.Top + piece.Row * cell;
                DrawShape(canvas, piece, x, y, cell, fill, stroke);

                // Short preview of the text in the largest rectangle of the shape. The full text is in the reading panel.
                var region = piece.TextRegion;
                DrawFittedText(
                    canvas,
                    piece.IsJunk ? "✗" : piece.Text,
                    board.Left + (piece.Column + region.Column) * cell + 3f,
                    board.Top + (piece.Row + region.Row) * cell + 2f,
                    region.Width * cell - 6f,
                    region.Height * cell - 4f,
                    textColor,
                    piece.IsJunk ? 22f : 13f,
                    7f);

                if (ReferenceEquals(piece, owner.inspected))
                {
                    DrawEdges(canvas, piece, x, y, cell, Gold, 4f);
                }
            }
        }

        private void DrawPieceFlashes(ICanvas canvas, RectF board, float cell)
        {
            foreach (var flash in owner.pieceFlashes)
            {
                var remaining = Math.Clamp(1f - flash.Age / flash.Duration, 0f, 1f);
                var alpha = 0.7f * remaining;
                if (flash.Piece.IsJunk && flash.Piece.IsPlaced)
                {
                    // Fade the original hue into the grey board piece, then finish with a red flash.
                    var original = flash.Piece.IsQuestion
                        ? QuestionFills[flash.Piece.Shade % QuestionFills.Length]
                        : AnswerFills[flash.Piece.Shade % AnswerFills.Length];
                    var x = board.Left + flash.Piece.Column * cell;
                    var y = board.Top + flash.Piece.Row * cell;
                    canvas.Alpha = remaining * 0.85f;
                    DrawEdges(canvas, flash.Piece, x, y, cell, original, 4f);
                    canvas.Alpha = 1f;
                }
                canvas.FillColor = flash.Color.WithAlpha(alpha);
                foreach (var gridCell in flash.Piece.Cells)
                {
                    canvas.FillRectangle(board.Left + gridCell.Column * cell, board.Top + gridCell.Row * cell, cell, cell);
                }
            }
        }

        private void DrawLineFlashes(ICanvas canvas, RectF board, float cell)
        {
            foreach (var flash in owner.lineFlashes)
            {
                var t = flash.Age / LineFlashDuration;
                var alpha = 0.85f * (1f - t);
                var grow = 1f + t * 0.6f;
                var thickness = cell * grow;

                canvas.FillColor = Gold.WithAlpha(alpha);
                if (flash.IsRow)
                {
                    var centerY = board.Top + (flash.Index + 0.5f) * cell;
                    canvas.FillRectangle(board.Left, centerY - thickness / 2f, board.Width, thickness);
                }
                else
                {
                    var centerX = board.Left + (flash.Index + 0.5f) * cell;
                    canvas.FillRectangle(centerX - thickness / 2f, board.Top, thickness, board.Height);
                }
            }
        }

        private void DrawDyingPieces(ICanvas canvas, RectF board, float cell)
        {
            foreach (var item in owner.dying)
            {
                var t = item.Age / DyingDuration;
                float scale;
                float alpha;
                if (t < 0.2f)
                {
                    scale = 1f + 0.15f * (t / 0.2f); // swell
                    alpha = 1f;
                }
                else
                {
                    var shrink = (t - 0.2f) / 0.8f;
                    scale = 1.15f * (1f - shrink * shrink); // then collapse
                    alpha = 1f - shrink;
                }

                var (fill, _, _) = PaletteFor(item.Piece);
                var color = Mix(fill, item.Flash, 0.85f);
                canvas.Alpha = alpha;
                DrawShape(
                    canvas,
                    item.Piece,
                    board.Left + item.Piece.Column * cell,
                    board.Top + item.Piece.Row * cell,
                    cell,
                    color,
                    Colors.White,
                    MathF.Max(0.01f, scale));
                canvas.Alpha = 1f;
            }
        }

        private void DrawGhost(ICanvas canvas, RectF board, float cell)
        {
            if (owner.dragging is not { } piece || !owner.ghostActive || owner.Engine is null)
            {
                return;
            }

            if (owner.ghostValid)
            {
                // Block Blast's signature hint: rows and columns this drop would complete glow.
                var (rows, columns) = owner.Engine.PreviewLines(piece, owner.ghostRow, owner.ghostColumn);
                canvas.FillColor = Gold.WithAlpha(0.4f);
                foreach (var row in rows)
                {
                    canvas.FillRoundedRectangle(board.Left, board.Top + row * cell, board.Width, cell, 6f);
                }

                foreach (var column in columns)
                {
                    canvas.FillRoundedRectangle(board.Left + column * cell, board.Top, cell, board.Height, 6f);
                }

                // Outline only active opposite-kind neighbors. Every candidate looks identical; never reveal correctness.
                foreach (var touched in owner.ghostTouched)
                {
                    DrawEdges(canvas, touched, board.Left + touched.Column * cell, board.Top + touched.Row * cell, cell, Color.FromArgb("#FF9F1C"), 4f);
                }
            }

            var (fill, stroke, _) = owner.ghostValid ? PaletteFor(piece) : (InvalidFill, InvalidStroke, Ink);
            canvas.Alpha = 0.65f;
            DrawShape(canvas, piece, board.Left + owner.ghostColumn * cell, board.Top + owner.ghostRow * cell, cell, fill, stroke);
            canvas.Alpha = 1f;
        }

        private void DrawTray(ICanvas canvas, RectF board)
        {
            canvas.FontColor = Color.FromArgb("#554A5B");
            canvas.FontSize = 12f;
            canvas.DrawString(
                "Drag to match. Orange outlines show contact, not correctness.",
                8f,
                board.Bottom + 8f,
                (float)owner.Width - 16f,
                18f,
                HorizontalAlignment.Center,
                VerticalAlignment.Center);

            for (var slot = 0; slot < BlastEngine.TraySize; slot++)
            {
                var rect = owner.GetTrayRowRect(slot);
                var piece = owner.Engine?.Tray[slot];

                if (piece is null)
                {
                    canvas.FillColor = Colors.White.WithAlpha(0.35f);
                    canvas.FillRoundedRectangle(rect.Left, rect.Top, rect.Width, rect.Height, 12f);
                    continue;
                }

                var (fill, stroke, textColor) = PaletteFor(piece);
                var beingDragged = ReferenceEquals(piece, owner.dragging);
                canvas.Alpha = beingDragged ? 0.4f : 1f;

                canvas.FillColor = Mix(fill, Colors.White, 0.55f);
                canvas.FillRoundedRectangle(rect.Left, rect.Top, rect.Width, rect.Height, 12f);
                canvas.StrokeColor = stroke;
                canvas.StrokeSize = 2f;
                canvas.DrawRoundedRectangle(rect.Left, rect.Top, rect.Width, rect.Height, 12f);

                // Shape preview on the left.
                var boxWidth = 64f;
                var boxHeight = rect.Height - 12f;
                var previewCell = MathF.Min(MathF.Min(boxWidth / piece.Width, boxHeight / piece.Height), 18f);
                var previewX = rect.Left + 8f + (boxWidth - piece.Width * previewCell) / 2f;
                var previewY = rect.Top + 6f + (boxHeight - piece.Height * previewCell) / 2f;
                DrawShape(canvas, piece, previewX, previewY, previewCell, fill, stroke);

                // Kind label and as much of the text as fits. Tap the row to read all of it.
                canvas.FontColor = stroke;
                canvas.FontSize = 9f;
                canvas.DrawString(
                    piece.IsQuestion ? "QUESTION" : "ANSWER",
                    rect.Left + 80f,
                    rect.Top + 3f,
                    rect.Width - 88f,
                    12f,
                    HorizontalAlignment.Left,
                    VerticalAlignment.Center);

                DrawFittedText(
                    canvas,
                    piece.Text,
                    rect.Left + 80f,
                    rect.Top + 15f,
                    rect.Width - 88f,
                    rect.Height - 18f,
                    textColor,
                    14f,
                    8f);

                canvas.Alpha = 1f;
            }
        }

        private void DrawFloatingPiece(ICanvas canvas, float cell)
        {
            if (owner.dragging is not { } piece)
            {
                return;
            }

            var (fill, stroke, _) = PaletteFor(piece);
            var x = owner.dragX - piece.Width * cell / 2f;
            var y = owner.dragY - owner.AimOffset - piece.Height * cell / 2f;
            canvas.Alpha = owner.ghostActive ? 0.55f : 0.9f;
            DrawShape(canvas, piece, x, y, cell, fill, stroke);
            canvas.Alpha = 1f;
        }

        private void DrawParticles(ICanvas canvas)
        {
            foreach (var particle in owner.particles)
            {
                var alpha = Math.Clamp(particle.Life / particle.MaxLife, 0f, 1f);
                canvas.FillColor = particle.Color.WithAlpha(alpha);
                if (particle.Square)
                {
                    canvas.FillRectangle(particle.X - particle.Size / 2f, particle.Y - particle.Size / 2f, particle.Size, particle.Size);
                }
                else
                {
                    canvas.FillCircle(particle.X, particle.Y, particle.Size / 2f);
                }
            }
        }

        private void DrawPopups(ICanvas canvas)
        {
            canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
            foreach (var popup in owner.popups)
            {
                var t = popup.Age / popup.Duration;
                var alpha = t < 0.12f ? t / 0.12f : t > 0.65f ? 1f - (t - 0.65f) / 0.35f : 1f;
                alpha = Math.Clamp(alpha, 0f, 1f);
                var pop = t < 0.2f ? 0.7f + 1.5f * t : 1f;
                var size = popup.Size * pop;
                var y = popup.Y - 46f * t;

                canvas.FontSize = size;
                canvas.FontColor = Colors.Black.WithAlpha(0.35f * alpha);
                canvas.DrawString(popup.Text, popup.X - 160f + 2f, y - size + 2f, 320f, size * 2f, HorizontalAlignment.Center, VerticalAlignment.Center);
                canvas.FontColor = popup.Color.WithAlpha(alpha);
                canvas.DrawString(popup.Text, popup.X - 160f, y - size, 320f, size * 2f, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            canvas.Font = Microsoft.Maui.Graphics.Font.Default;
        }
    }
}

