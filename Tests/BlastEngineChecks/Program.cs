using SnapBlast.Game;
using SnapBlast.Models;

// Standalone regression checks, no MAUI workload or test packages needed.
// Synthetic pieces are injected into the real tray to make placements deterministic.
var tests = new (string Name, Action Run)[]
{
    ("Question first", () => CorrectOrder(BlastKind.Question)),
    ("Answer first", () => CorrectOrder(BlastKind.Answer)),
    ("Wrong answer", () => WrongOrder(BlastKind.Question)),
    ("Wrong question", () => WrongOrder(BlastKind.Answer)),
    ("Correct pair wins over unrelated neighbors", MixedContact),
    ("Correct pair wins in reverse placement", MixedReverse),
    ("Only one duplicate counterpart is cleared", DuplicateContact),
    ("Longest shared edge wins", SharedEdge),
    ("Diagonal, same kind and junk are neutral", NeutralContact),
    ("Invalid placement does not cost a heart", InvalidPlacement),
    ("One heart per placement and game ends at zero", Hearts),
    ("Wrong match plus line clear resets streak", WrongLine),
    ("Correct match plus line clear awards both", CorrectLine),
    ("No remaining fitting piece ends game", NoRoom),
    ("Original decoy shape rule is retained", DecoyShape),
    ("Restart resets game state", Restart),
    ("Missed question gets only its missing answer", RetryNextWave),
    ("Missed answer-first pair gets only its missing question", RetryMissingQuestion),
    ("Both live halves defer retry", RetryBothPresent),
    ("Two intervening waves before another retry offer", RetryCooldown),
    ("Normal wave and decoys avoid active identities", NormalUnique),
    ("Small quiz can generate a shorter tray", ShortTray),
    ("All identities on board ends without duplicate pieces", ExhaustedIdentities),
    ("Correct match cancels pending retry", RetryCancelled),
    ("Unanswered retry stays pending", RetryUnanswered),
};
var failures = 0;
foreach (var (name, run) in tests)
{
    try { run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failures++; Console.Error.WriteLine($"FAIL {name}: {ex.Message}"); }
}
Console.WriteLine($"{tests.Length - failures}/{tests.Length} checks passed.");
return failures == 0 ? 0 : 1;

static GameBlock[] Quiz(int count = 3) => Enumerable.Range(0, count)
    .Select(i => new GameBlock { Term = $"Q{i}", Definition = $"A{i}" }).ToArray();
static BlastEngine Fresh(int count = 3)
{
    var e = new BlastEngine(new Random(42));
    e.StartNewGame(Quiz(count));
    // Reserve two slots so synthetic moves don't generate new waves accidentally.
    var tray = (BlastPiece?[])e.Tray;
    tray[1] = Piece(BlastKind.Question, 0);
    tray[2] = Piece(BlastKind.Answer, 0);
    return e;
}
static BlastPiece Piece(BlastKind kind, int pair, params GridCell[] cells)
{
    if (cells.Length == 0) cells = [new GridCell(0, 0)];
    return new BlastPiece { Id = Guid.NewGuid().ToString(), Kind = kind, PairIndex = pair,
        Text = (kind == BlastKind.Question ? "Q" : "A") + pair,
        Shape = cells, Width = cells.Max(c => c.Column) + 1, Height = cells.Max(c => c.Row) + 1 };
}
static BlastKind Other(BlastKind kind) => kind == BlastKind.Question ? BlastKind.Answer : BlastKind.Question;
static BlastPlaceResult Drop(BlastEngine e, BlastPiece p, int r, int c)
{
    ((BlastPiece?[])e.Tray)[0] = p;
    var result = e.Place(p, r, c);
    Check(result.Success, $"Could not place {p.Text} at {r},{c}");
    return result;
}
static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
static void CorrectOrder(BlastKind first)
{
    var e = Fresh();
    var a = Piece(first, 0); var b = Piece(Other(first), 0);
    Drop(e, a, 3, 3); var result = Drop(e, b, 3, 4);
    Check(result.LinkedPieces.Count == 2 && e.MatchedPairs == 1 && e.Hearts == 3, "Correct pair was not resolved");
    Check(!a.IsPlaced && !b.IsPlaced && result.InteractionQuestion!.IsQuestion && !result.InteractionAnswer!.IsQuestion, "Pair metadata or removal incorrect");
}
static void WrongOrder(BlastKind first)
{
    var e = Fresh(); var a = Piece(first, 0); var b = Piece(Other(first), 1);
    Drop(e, a, 3, 3); var result = Drop(e, b, 3, 4);
    var questionIndex = first == BlastKind.Question ? 0 : 1;
    Check(result.WrongMatch && e.Hearts == 2 && e.WrongMatches == 1 && e.Streak == 0, "Wrong match penalty incorrect");
    Check(!a.IsJunk && b.IsJunk && e.MissedPairs.Single() == questionIndex, "Wrong piece or missed question recorded");
    Check(result.InteractionQuestion!.PairIndex == questionIndex && result.InteractionAnswer!.PairIndex != questionIndex, "Wrong interaction metadata");
}
static void MixedContact() => Mixed(BlastKind.Question);
static void MixedReverse() => Mixed(BlastKind.Answer);
static void Mixed(BlastKind oldKind)
{
    var e = Fresh(); var correct = Piece(oldKind, 0); var unrelated = Piece(oldKind, 1);
    Drop(e, correct, 3, 2); Drop(e, unrelated, 3, 4);
    var next = Piece(Other(oldKind), 0);
    Check(e.GetInteractionCandidates(next, 3, 3).Count == 2, "Neutral preview should include both candidates");
    var r = Drop(e, next, 3, 3);
    Check(r.LinkedPieces.Count == 2 && !r.WrongMatch && e.Hearts == 3 && unrelated.IsPlaced && !correct.IsPlaced, "Correct match should take priority");
}
static void DuplicateContact()
{
    var e = Fresh(); var left = Piece(BlastKind.Question, 0); var right = Piece(BlastKind.Question, 0);
    Drop(e, left, 3, 2); Drop(e, right, 3, 4); var r = Drop(e, Piece(BlastKind.Answer, 0), 3, 3);
    Check(r.LinkedPieces.Count == 2 && !left.IsPlaced && right.IsPlaced && e.MatchedPairs == 1, "One pair only; tie must choose leftmost");
}
static void SharedEdge()
{
    var e = Fresh(); var small = Piece(BlastKind.Question, 0); var big = Piece(BlastKind.Question, 0, new(0,0), new(1,0));
    Drop(e, small, 2, 2); Drop(e, big, 3, 4);
    var r = Drop(e, Piece(BlastKind.Answer, 0, new(0,0), new(1,0), new(2,0)), 2, 3);
    Check(r.LinkedPieces.Contains(big) && big.IsPlaced == false && small.IsPlaced, "Two shared edges must win over one");
}
static void NeutralContact()
{
    var e = Fresh(); Drop(e, Piece(BlastKind.Question, 0), 1, 1);
    var diagonal = Drop(e, Piece(BlastKind.Answer, 1), 2, 2);
    var same = Drop(e, Piece(BlastKind.Question, 2), 1, 0);
    var junk = Piece(BlastKind.Answer, 1); Drop(e, junk, 1, 2);
    var touchingJunk = Drop(e, Piece(BlastKind.Question, 1), 0, 2);
    Check(!diagonal.WrongMatch && diagonal.LinkedPieces.Count == 0 && !same.WrongMatch && !touchingJunk.WrongMatch && touchingJunk.LinkedPieces.Count == 0 && e.Hearts == 2, "Neutral placement evaluated as a match");
}
static void InvalidPlacement()
{
    var e = Fresh(); var p = Piece(BlastKind.Answer, 0); ((BlastPiece?[])e.Tray)[0] = p;
    Check(!e.Place(p, -1, 0).Success && e.Hearts == 3 && e.Score == 0 && e.Tray[0] == p, "Invalid drop altered state");
}
static void Hearts()
{
    var e = Fresh(); Drop(e, Piece(BlastKind.Question, 0), 1, 1); Drop(e, Piece(BlastKind.Question, 2), 1, 3);
    var first = Drop(e, Piece(BlastKind.Answer, 1), 1, 2);
    Check(first.WrongMatch && e.Hearts == 2 && e.WrongMatches == 1, "Two wrong contacts must cost exactly one heart");
    Drop(e, Piece(BlastKind.Answer, 1), 0, 1);
    var last = Drop(e, Piece(BlastKind.Answer, 1), 2, 1);
    Check(e.Hearts == 0 && e.WrongMatches == 3 && last.GameOver && e.IsGameOver, "Game did not end at zero hearts");
    var p = Piece(BlastKind.Question, 0); ((BlastPiece?[])e.Tray)[0] = p;
    Check(!e.Place(p, 7, 7).Success, "Accepted a move after game over");
}
static void WrongLine()
{
    var e = Fresh();
    for (int c = 0; c < 7; c++) Drop(e, Piece(BlastKind.Question, 0), 0, c);
    Drop(e, Piece(BlastKind.Question, 1), 4, 4); Drop(e, Piece(BlastKind.Answer, 1), 4, 5);
    Check(e.Streak == 1, "Setup match should create a streak");
    var r = Drop(e, Piece(BlastKind.Answer, 1), 0, 7);
    Check(r.WrongMatch && r.ClearedRows.Contains(0) && e.Streak == 0 && r.Multiplier == 1 && e.Hearts == 2 && r.Headline == "WRONG MATCH", "Wrong-line resolution or score multiplier incorrect");
}
static void CorrectLine()
{
    var e = Fresh();
    for (int c = 0; c < 7; c++) Drop(e, Piece(BlastKind.Question, c == 6 ? 0 : 1), 0, c);
    var r = Drop(e, Piece(BlastKind.Answer, 0), 0, 7);
    Check(r.LinkedPieces.Count == 2 && r.ClearedRows.Contains(0) && r.BlastedPieces.Count == 6 && e.LinesCleared == 1 && e.Hearts == 3 && r.PerfectClear, "Match and line should both count without double removal");
}
static void NoRoom()
{
    var e = Fresh(); var full = Enumerable.Range(0, 64).Select(i => new GridCell(i/8, i%8)).ToArray();
    var tray = (BlastPiece?[])e.Tray; tray[1] = Piece(BlastKind.Question, 0, full); tray[2] = null;
    var r = Drop(e, Piece(BlastKind.Question, 0), 3, 3);
    Check(r.GameOver && e.Hearts == 3, "No-fit game over should still work");
}
static void DecoyShape()
{
    var e = new BlastEngine(new Random(7)); e.StartNewGame(Quiz());
    var tray = e.Tray.OfType<BlastPiece>().ToList();
    var sameKind = tray.GroupBy(p => p.Kind).Single(g => g.Count() == 2).ToArray();
    Check(tray.Count == 3 && sameKind[0].Shape.SequenceEqual(sameKind[1].Shape) && sameKind[0].PairIndex != sameKind[1].PairIndex, "Decoy shape or pair incorrect");
}
static void Restart()
{
    var e = Fresh(); Drop(e, Piece(BlastKind.Question, 0), 3, 3); Drop(e, Piece(BlastKind.Answer, 1), 3, 4);
    e.StartNewGame(Quiz());
    Check(e.Hearts == 3 && e.BoardPieces.Count == 0 && e.MissedPairs.Count == 0 && e.Score == 0 && e.WrongMatches == 0 && e.Tray.Count(p => p != null) == 3, "Restart did not reset state");
}

// Deterministically consume a final tray slot to exercise the real wave generator.
// Synthetic fixtures bypass the generator, but every generated tray is checked.
static void AdvanceWave(BlastEngine e, BlastKind kind, int pair, int r, int c)
{
    var tray = (BlastPiece?[])e.Tray;
    Array.Clear(tray);
    Drop(e, Piece(kind, pair), r, c);
    UniqueTray(e);
}
static void FinishWave(BlastEngine e) => AdvanceWave(e, BlastKind.Question, 2, 7, 0);
static void UniqueTray(BlastEngine e)
{
    var live = e.BoardPieces.Where(p => !p.IsJunk).Select(p => (p.PairIndex, p.Kind)).ToHashSet();
    var offered = e.Tray.OfType<BlastPiece>().Select(p => (p.PairIndex, p.Kind)).ToArray();
    Check(offered.Distinct().Count() == offered.Length, "Duplicate identities inside generated tray");
    Check(offered.All(p => !live.Contains(p)), "Generated duplicate of a live board block");
}
static void RetryNextWave()
{
    var e = Fresh(); Drop(e, Piece(BlastKind.Question, 0), 2, 2);
    Drop(e, Piece(BlastKind.Answer, 1), 2, 3);
    Check(e.PendingRetries == 1, "Miss not queued");
    FinishWave(e);
    Check(e.Waves == 2 && !e.Tray.Any(p => p is { PairIndex: 0, Kind: BlastKind.Question }) && e.Tray.Any(p => p is { PairIndex: 0, Kind: BlastKind.Answer }), "Only missing answer should return next wave");
}
static void RetryMissingQuestion()
{
    var e = Fresh();
    Drop(e, Piece(BlastKind.Answer, 0), 2, 2);
    Drop(e, Piece(BlastKind.Answer, 1), 4, 4);
    var wrong = Drop(e, Piece(BlastKind.Question, 1), 2, 3);
    Check(wrong.WrongMatch && e.PendingRetries == 1, "Missed question should be queued");
    FinishWave(e);
    Check(e.Tray.Any(p => p is { PairIndex: 1, Kind: BlastKind.Question }) && !e.Tray.Any(p => p is { PairIndex: 1, Kind: BlastKind.Answer }), "Grey question should be replaceable; live answer should not repeat");
}
static void RetryBothPresent()
{
    var e = Fresh();
    Drop(e, Piece(BlastKind.Question, 0), 2, 2);
    Drop(e, Piece(BlastKind.Answer, 0), 4, 4);
    Drop(e, Piece(BlastKind.Answer, 1), 2, 3);
    FinishWave(e);
    Check(e.PendingRetries == 1 && !e.Tray.Any(p => p?.PairIndex == 0), "A retry with both live halves must be deferred");
}
static void RetryCooldown()
{
    var e = Fresh(8);
    Drop(e, Piece(BlastKind.Question, 0), 2, 2);
    Drop(e, Piece(BlastKind.Question, 2), 5, 5);
    Drop(e, Piece(BlastKind.Answer, 1), 2, 3);
    AdvanceWave(e, BlastKind.Question, 3, 7, 0);
    Check(e.Waves == 2 && e.Tray.Any(p => p is { PairIndex: 0, Kind: BlastKind.Answer }), "First retry missing");
    Drop(e, Piece(BlastKind.Answer, 0), 5, 6); // turns grey; its own question remains waiting
    AdvanceWave(e, BlastKind.Question, 4, 7, 2);
    Check(e.Waves == 3 && !e.Tray.Any(p => p?.PairIndex == 0), "Retry repeated during first cooldown wave");
    AdvanceWave(e, BlastKind.Question, 5, 7, 4);
    Check(e.Waves == 4 && !e.Tray.Any(p => p?.PairIndex == 0), "Retry repeated during second cooldown wave");
    AdvanceWave(e, BlastKind.Question, 6, 7, 6);
    Check(e.Waves == 5 && e.Tray.Any(p => p is { PairIndex: 0, Kind: BlastKind.Answer }), "Retry did not return after cooldown");
}
static void NormalUnique()
{
    var e = Fresh(5);
    Drop(e, Piece(BlastKind.Question, 0), 2, 2);
    Drop(e, Piece(BlastKind.Answer, 1), 4, 4);
    FinishWave(e);
    Check(e.Tray.OfType<BlastPiece>().Count() == 3 && e.PendingRetries == 0, "Expected normal three-piece wave");
}
static void ShortTray()
{
    var e = Fresh(2);
    Drop(e, Piece(BlastKind.Question, 0), 0, 0);
    Drop(e, Piece(BlastKind.Answer, 0), 3, 0);
    AdvanceWave(e, BlastKind.Question, 1, 0, 3);
    Check(e.Tray.OfType<BlastPiece>().Count() == 1 && e.Tray.Any(p => p is { PairIndex: 1, Kind: BlastKind.Answer }) && !e.IsGameOver, "Only available unique block should be offered");
}
static void ExhaustedIdentities()
{
    var e = Fresh(2);
    Drop(e, Piece(BlastKind.Question, 0), 0, 0);
    Drop(e, Piece(BlastKind.Answer, 0), 3, 0);
    Drop(e, Piece(BlastKind.Question, 1), 0, 3);
    AdvanceWave(e, BlastKind.Answer, 1, 3, 3);
    Check(e.NoUniqueBlocksAvailable && e.IsGameOver && e.Hearts == 3 && e.Tray.All(p => p is null), "Exhaustion must not flood board with repeats");
}
static void RetryCancelled()
{
    var e = Fresh(); Drop(e, Piece(BlastKind.Question, 0), 2, 2);
    Drop(e, Piece(BlastKind.Answer, 1), 2, 3);
    Drop(e, Piece(BlastKind.Answer, 0), 2, 1);
    Check(e.PendingRetries == 0, "Correct match did not cancel queued retry");
}
static void RetryUnanswered()
{
    var e = Fresh(); Drop(e, Piece(BlastKind.Question, 0), 2, 2);
    Drop(e, Piece(BlastKind.Answer, 1), 2, 3); FinishWave(e);
    Check(e.PendingRetries == 1, "Offered but unanswered retry should remain pending");
    e.StartNewGame(Quiz()); Check(e.PendingRetries == 0, "Restart must clear retries");
}
