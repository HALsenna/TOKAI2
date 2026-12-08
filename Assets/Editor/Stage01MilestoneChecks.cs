using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Daidatsugoku;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Milestone acceptance against the real Stage 01 scene. No production state is saved.</summary>
[InitializeOnLoad]
public static class Stage01MilestoneChecks
{
    private const string SessionKey = "TOKAI2.Stage01MilestoneChecks";
    private const string ResultPath = "stage01-milestone-result.txt";
    private static IEnumerator checks;
    private static GameManager game;
    private static int assertions;
    private static double deadline;
    private static readonly List<string> report = new();

    static Stage01MilestoneChecks()
    {
        if (SessionState.GetBool(SessionKey, false)) EditorApplication.update += Tick;
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene(DaidatsugokuSceneBuilder.ScenePath);
        SessionState.SetBool(SessionKey, true);
        SessionState.SetString(SessionKey + ".started", DateTime.UtcNow.ToString("O"));
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        try
        {
            if (DateTime.TryParse(SessionState.GetString(SessionKey + ".started", ""), null,
                System.Globalization.DateTimeStyles.RoundtripKind, out var started) &&
                DateTime.UtcNow - started > TimeSpan.FromMinutes(4))
                throw new TimeoutException("The milestone check did not reach completion.");
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            if (checks == null)
            {
                game = Object.FindFirstObjectByType<GameManager>();
                if (game == null || !game.IsSelectingStage) return;
                assertions = 0;
                report.Clear();
                checks = CheckMilestone();
            }
            if (!checks.MoveNext()) Finish(0, $"PASS: {assertions} Stage 01 milestone assertions.");
        }
        catch (Exception exception) { Finish(1, $"FAIL after {assertions} assertions: {exception}"); }
    }

    private static IEnumerator CheckMilestone()
    {
        // Reproducible shuffle and turn order; the actual configured card assets and
        // monitoring source are untouched throughout the normal-scene match.
        UnityEngine.Random.InitState(91827);
        Click(NamedButton("Stage-01"));
        yield return null;
        Click(NamedButton("StartSelectedStage"));
        yield return null;
        CheckFreshMatch("Initial launch");
        Require(game.Guard.MonitoringSource == null, "Normal scene should use the standard monitoring deck.");
        int normalRounds = 0, moves = 0, placements = 0, handoffs = 0, normalCards = 0;
        deadline = EditorApplication.timeSinceStartup + 150;
        int steps = 0;
        while (game.State != GameState.Result && game.Round <= 28 && steps++ < 900)
        {
            Require(EditorApplication.timeSinceStartup < deadline, "Normal-scene scripted match hit its time limit.");
            Require(game.Phase != TurnPhase.WaitingForSpecification, "Normal match stalled: " + game.Message);
            if (game.State == GameState.Handoff)
            {
                int next = game.PendingPlayer;
                Require(!game.IsEliminated(next), "Handoff must skip eliminated players.");
                Require(!Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Any(c => c.GetComponentsInChildren<RectTransform>().Any(t => t.name == "HandPanel")),
                    "The outgoing hand must not be visible during handoff.");
                Click(VisibleButton("次のプレイヤー開始", "手番を始める", "手番開始"));
                handoffs++;
            }
            else if (game.Phase == TurnPhase.ChooseDiscard)
            {
                Require(game.DiscardOverflow(game.OverflowPlayer, 0), "A valid discard must resume the game.");
            }
            else if (game.IsGuardResponse || game.IsChainOpen)
                game.PassResponse();
            else if (game.IsPlayerTurn && game.Phase == TurnPhase.PlayerInput)
            {
                if (game.CanEndTurn) game.EndTurn();
                else if (game.CanOperate)
                {
                    int owner = game.CurrentPlayer;
                    Require(!game.IsEliminated(owner), "Eliminated player entered normal input.");
                    if (TryMove()) moves++;
                    else if (TryPlace(placements == 0)) placements++;
                    else if (TryCardMove()) normalCards++;
                    else Require(TryFence(), "No legal scripted action in live match: " + game.Message);
                }
            }
            normalRounds = Math.Max(normalRounds, game.Round);
            if (game.Phase == TurnPhase.GuardReveal)
            {
                // Avoid a frame-count timeout merely because a real reveal waits.
                while (game.Phase == TurnPhase.GuardReveal && EditorApplication.timeSinceStartup < deadline)
                    yield return null;
            }
            yield return null;
        }
        Require(placements >= 3 && moves > 0 && handoffs >= 2 && game.Guard.PublicHistory.Count > 0 && normalRounds >= 2,
            "Did not exercise real placements, movement, handoff and a guard round.");
        Require(game.State == GameState.Result, "Actual-scene scripted match didn't end within 28 rounds.");
        CheckTerminalResult();
        report.Add($"Normal scene (standard decks, seed 91827): finished in round {game.Round}, winner={game.Winner}; {placements} placements, {moves} moves, {normalCards} movement cards, {handoffs} handoffs.");
        CheckInputLocked();
        yield return null;
        Click(ReplayButton());
        yield return null;
        CheckFreshMatch("Replay from normal match");

        // Win fixture: safe artificial board placement, real normal escape command and
        // points/finish code. This is not an end-to-end unmodified match.
        int winner = game.CurrentPlayer;
        var great = game.Prisoners.Single(p => p.Owner == winner && p.Kind == PrisonerKind.Great);
        var normal = game.Prisoners.First(p => p.Owner == winner && p.Kind == PrisonerKind.Talented);
        var exits = Exits().Take(2).ToArray();
        great.Deploy(exits[0]); normal.Deploy(exits[1]);
        game.Grid.RefreshPiecePositions(game.Prisoners);
        game.ConfirmEscape(great); // Act as the earlier successful escape.
        Require(great.Escaped && game.Points(winner) == 2 && game.State != GameState.Result,
            "Great prisoner must award two points and not win yet.");
        game.SelectMove();
        game.OnPrisonerClicked(normal);
        Require(game.CanConfirmNormalEscape, "Exit action must be available for the selected prisoner.");
        game.MoveRightOrEscape();
        Require(normal.Escaped && game.Points(winner) == 3 && game.Winner == winner, "Three points must immediately win.");
        CheckTerminalResult();
        CheckInputLocked();
        Click(ReplayButton());
        yield return null;
        CheckFreshMatch("Replay after three-point win");
        report.Add("Win fixture: Great +2, normal escape +1, immediate P winner and uGUI replay reset.");

        CheckTypedRules();

        // No-winner fixture: the final Perfect prisoner survives the first real watch.
        // The second real watch captures it. The configured skill deck is kept.
        var originalSource = game.Guard.MonitoringSource;
        var watch = ScriptableObject.CreateInstance<TurnCheckMonitoring>();
        watch.Card = PatrolCard.WatchAllCells;
        try
        {
            game.Guard.MonitoringSource = watch;
            game.RestartGame();
            int owner = game.CurrentPlayer;
            var last = game.Prisoners.Single(p => p.Owner == owner && p.Kind == PrisonerKind.Perfect);
            var firstCell = game.Grid.Field.Cells.First();
            var fixtureCell = new Vector2Int(firstCell.X, firstCell.Y);
            foreach (var p in game.Prisoners.Where(p => p != last))
            {
                p.Deploy(fixtureCell);
                p.Capture();
            }
            foreach (var fence in game.Grid.Field.InitialFences)
                game.Grid.RemoveFence(new Vector2Int(fence.X, fence.Y));
            // The right-step destination is on the guard's own column.
            int col = game.Grid.Field.GuardColumn;
            var target = game.Grid.Field.Cells.Select(c => new Vector2Int(c.X, c.Y))
                .First(c => c.x == col && game.Grid.IsInside(c + Vector2Int.left));
            last.Deploy(target + Vector2Int.left);
            game.Grid.RefreshPiecePositions(game.Prisoners);
            game.SelectMove(); game.OnPrisonerClicked(last); game.OnCellClicked(target);
            Require(last.Cell == target && game.CanEndTurn, "Last prisoner needs a valid normal action.");
            Require(game.Guard.FindTargets(PatrolCard.WatchAllCells, game.Grid, game.Prisoners).Contains(last),
                "Fixture's last piece should be visible to the actual guard vision implementation.");
            game.EndTurn();
            deadline = EditorApplication.timeSinceStartup + 10;
            while (game.State != GameState.Handoff && game.State != GameState.Result && EditorApplication.timeSinceStartup < deadline)
            {
                if (game.IsGuardResponse || game.IsChainOpen) game.PassResponse();
                yield return null;
            }
            Require(last.IsOnBoard && last.AbilityUsed && game.Round == 2 && game.Guard.PublicHistory.Count == 1,
                "The full guard snapshot must consume Perfect protection without capturing its prisoner on first watch.");
            Require(game.State == GameState.Handoff && game.PendingPlayer == owner, "First watch must hand off only to the survivor.");
            game.ConfirmHandoff();
            game.SelectPlaceFence();
            var legalFence = game.Grid.Field.Cells.Select(c => new Vector2Int(c.X, c.Y))
                .First(c => c.x != col && game.CanTargetCell(c));
            game.OnCellClicked(legalFence);
            Require(game.CanEndTurn && game.Guard.FindTargets(PatrolCard.WatchAllCells, game.Grid, game.Prisoners).Contains(last),
                "Second watch must still see the now-unprotected prisoner.");
            game.EndTurn();
            deadline = EditorApplication.timeSinceStartup + 10;
            while (game.State != GameState.Result && EditorApplication.timeSinceStartup < deadline)
            {
                if (game.IsGuardResponse || game.IsChainOpen) game.PassResponse();
                Require(game.State != GameState.Handoff, "Eliminated seats should not receive a handoff.");
                yield return null;
            }
            Require(last.Captured && game.State == GameState.Result && game.Winner == -1,
                "Final capture must end with no winner; phase=" + game.Phase);
            Require(Enumerable.Range(0, game.PlayerCount).All(game.IsEliminated), "No-winner result must eliminate all three players.");
            CheckTerminalResult();
            CheckInputLocked();
            game.Guard.MonitoringSource = originalSource;
            Click(ReplayButton());
            yield return null;
            CheckFreshMatch("Replay after no-winner result");
            Require(game.Guard.MonitoringSource == originalSource, "Replay after no winner no longer uses the fixture deck.");
            report.Add("No-winner fixture: actual watch first consumes Perfect defense, second captures the last prisoner; replay reset.");
        }
        finally
        {
            if (game != null) game.Guard.MonitoringSource = originalSource;
            Object.DestroyImmediate(watch);
        }
        var editorial = CheckEditorialCard();
        while (editorial.MoveNext()) yield return editorial.Current;
    }

    private static IEnumerator CheckEditorialCard()
    {
        Require(TryPlace(false), "Editorial test needs a placed prisoner.");
        int owner = game.CurrentPlayer;
        var piece = game.Prisoners.First(x => x.Owner == owner && x.IsOnBoard);
        var move = AssetDatabase.LoadAssetAtPath<SkillMoveOneCard>("Assets/Settings/StarterSkillCards/MoveOne.asset");
        Require(move != null, "Production card artwork test needs the real movement card.");
        game.Cards.Reset(new SkillCardDefinition[] { move }, n => n - 1);
        Require(game.DrawSkillCard(owner), "Draw starter card for visual check.");
        Click(VisibleButton("手札"));
        Click(VisibleButton("1マス移動"));
        yield return null;
        var shown = game.GetComponentsInChildren<RectTransform>(true).Single(x => x.name == "FeaturedSkillCard");
        Require(game.IsSelectingSkillTarget && shown.gameObject.activeInHierarchy &&
            shown.GetComponentsInChildren<Text>().Any(text => text.text == "1マス移動"),
            "The selected card should be visible in the pink-frame presentation.");
        Require(shown.GetComponentsInChildren<Graphic>().All(g => !g.raycastTarget),
            "The featured card is presentation only; it must not intercept input.");
        var cam=Camera.main;
        Physics.SyncTransforms();
        Canvas.ForceUpdateCanvases();
        var p=cam.WorldToScreenPoint(piece.transform.position);
        var data=new PointerEventData(EventSystem.current) { button=PointerEventData.InputButton.Left, position=p };
        var hits=new List<RaycastResult>();
        EventSystem.current.RaycastAll(data,hits);
        Require(hits.Count>0 && hits[0].gameObject.GetComponent<Prisoner>()==piece,
            "Editorial HUD must leave the selected prisoner pointer-accessible.");
        ExecuteEvents.Execute(hits[0].gameObject,data,ExecuteEvents.pointerClickHandler);
        int count=game.Hand(owner).Count;
        Click(VisibleButton("選択を取消"));
        yield return null;
        Require(!game.IsSelectingSkillTarget && !shown.gameObject.activeInHierarchy && game.Hand(owner).Count==count,
            "Cancel dismisses public preview without spending the private hand's card.");
        Click(NamedButton("GuardHistoryButton"));
        Require(game.GetComponentInChildren<GuardHistoryOverlay>(true).IsOpen,
            "The moved history control must remain actionable.");
        Click(NamedButton("GuardHistoryCloseButton"));
        report.Add("Editorial HUD: pink card appears only during targeting, does not intercept prisoner input, cancels without spending, and history still opens.");
    }

    private static void CheckTypedRules()
    {
        // Use ordinary typed runtime commands with deliberate board/card placement.
        game.RestartGame();
        int owner = game.CurrentPlayer;
        var fast = game.Prisoners.Single(p => p.Owner == owner && p.Kind == PrisonerKind.Fast);
        var moveCard = AssetDatabase.LoadAssetAtPath<SkillMoveOneCard>("Assets/Settings/StarterSkillCards/MoveOne.asset");
        Require(moveCard != null, "The production movement asset must be available.");
        fast.Deploy(new Vector2Int(0, 0));
        game.Grid.RefreshPiecePositions(game.Prisoners);
        game.SelectMove(); game.OnPrisonerClicked(fast); game.OnCellClicked(new Vector2Int(1, 0));
        Require(fast.Cell == new Vector2Int(0, 0) && !game.ActionConsumed, "Fast may not stop after an unobstructed one-cell normal move.");
        game.OnCellClicked(new Vector2Int(2, 0));
        Require(fast.Cell == new Vector2Int(2, 0) && game.ActionConsumed, "Fast moves two cells normally.");
        game.Cards.Reset(new SkillCardDefinition[] { moveCard }, upper => upper - 1);
        Require(game.DrawSkillCard(owner), "Movement card fixture should draw.");
        int index = game.Hand(owner).Count - 1;
        Require(game.UseCard(owner, index), "Fast may use movement card after normal action.");
        game.OnPrisonerClicked(fast); game.OnCellClicked(new Vector2Int(3, 0));
        Require(fast.Cell == new Vector2Int(3, 0) && game.ActionConsumed,
            "Fast must move exactly one cell by card and preserve prior action consumption.");

        game.RestartGame();
        owner = game.CurrentPlayer;
        var eccentric = game.Prisoners.Single(p => p.Owner == owner && p.Kind == PrisonerKind.Eccentric);
        eccentric.Deploy(new Vector2Int(0, 0));
        game.Grid.RefreshPiecePositions(game.Prisoners);
        game.SelectMove(); game.OnPrisonerClicked(eccentric); game.OnCellClicked(new Vector2Int(1, 0));
        Require(eccentric.Cell == new Vector2Int(0, 0) && !game.ActionConsumed, "Eccentric must reject a straight step.");
        game.OnCellClicked(new Vector2Int(1, 1));
        Require(eccentric.Cell == new Vector2Int(1, 1) && game.ActionConsumed, "Eccentric must accept a legal right diagonal.");
        game.Cards.Reset(new SkillCardDefinition[] { moveCard }, upper => upper - 1);
        Require(game.DrawSkillCard(owner) && game.UseCard(owner, game.Hand(owner).Count - 1), "Eccentric must have a playable movement card.");
        game.OnPrisonerClicked(eccentric); game.OnCellClicked(new Vector2Int(2, 1));
        Require(game.IsSelectingSkillTarget && eccentric.Cell == new Vector2Int(1, 1), "Eccentric still rejects straight card movement.");
        game.OnCellClicked(new Vector2Int(2, 2));
        Require(!game.IsSelectingSkillTarget && eccentric.Cell == new Vector2Int(2, 2), "Eccentric can move one diagonal by card.");

        game.RestartGame();
        owner = game.CurrentPlayer;
        fast = game.Prisoners.Single(p => p.Owner == owner && p.Kind == PrisonerKind.Fast);
        var blocker = game.Prisoners.First(p => p.Owner != owner && p.Kind == PrisonerKind.Talented);
        fast.Deploy(new Vector2Int(0, 0)); blocker.Deploy(new Vector2Int(1, 0));
        game.Grid.RefreshPiecePositions(game.Prisoners);
        var oldRandom = game.CollisionRandomIndex;
        try
        {
            int roll = 0;
            game.CollisionRandomIndex = maximum => roll++ == 0 ? maximum - 1 : 0;
            game.SelectMove(); game.OnPrisonerClicked(fast); game.OnCellClicked(new Vector2Int(1, 0));
            Require(fast.Cell == new Vector2Int(1, 0) && blocker.Cell == new Vector2Int(0, 0) && game.ActionConsumed,
                "Fast's first-cell fight must cancel the remaining movement.");
        }
        finally { game.CollisionRandomIndex = oldRandom; }

        game.InitializeGame();
        owner = game.CurrentPlayer;
        var talented = game.Prisoners.Single(p => p.Owner == owner && p.Kind == PrisonerKind.Talented);
        talented.Deploy(new Vector2Int(0, 0));
        game.Grid.RefreshPiecePositions(game.Prisoners);
        game.StartFirstTurn();
        Require(game.Hand(owner).Count == 2 && game.Cards.DrawCount == 28,
            "Talented on the board must add exactly one draw to the existing turn-start draw.");

        game.RestartGame();
        owner = game.CurrentPlayer;
        var brutal = game.Prisoners.Single(p => p.Owner == owner && p.Kind == PrisonerKind.Brutal);
        var perfect = game.Prisoners.First(p => p.Owner != owner && p.Kind == PrisonerKind.Perfect);
        blocker = game.Prisoners.First(p => p.Owner != owner && p.Kind == PrisonerKind.Talented);
        brutal.Deploy(new Vector2Int(1, 0));
        game.Grid.RefreshPiecePositions(game.Prisoners);
        Require(game.BeginPrisonerAbility(brutal) && game.CanConfirmPrisonerAbility, "Brutal must open an empty confirmation path.");
        game.CancelPrisonerAbility();
        Require(!brutal.AbilityUsed && !game.IsSelectingPrisonerAbility && !game.ActionConsumed, "Cancel leaves Brutal's ability unused.");
        perfect.Deploy(new Vector2Int(2, 0)); blocker.Deploy(new Vector2Int(1, 1));
        game.Grid.RefreshPiecePositions(game.Prisoners);
        Require(game.BeginPrisonerAbility(brutal) && !game.CanConfirmPrisonerAbility, "Brutal asks to order adjacent targets.");
        Require(game.ChooseAbilityTarget(blocker) && game.ChooseAbilityTarget(perfect) && game.CanConfirmPrisonerAbility,
            "Brutal can choose both adjacent targets in a specific order.");
        game.ConfirmPrisonerAbility();
        Require(blocker.Captured && perfect.IsOnBoard && perfect.AbilityUsed && brutal.AbilityUsed && !game.ActionConsumed,
            "Brutal removes an ordinary target; Perfect ignores its first failure; no normal action spent.");
        Require(!game.CanUsePrisonerAbility(brutal), "Brutal cannot use its one-time ability again.");
        report.Add("Typed rules fixtures: Fast two steps/first-cell fight and card override, Eccentric diagonal and card direction, Talented extra draw, Brutal order/cancel/one-shot, Perfect first defense.");
    }

    private static IEnumerable<Vector2Int> Exits() =>
        game.Grid.Field.ExitCells.Select(x => new Vector2Int(x.X, x.Y));

    private static bool TryPlace(bool pointer)
    {
        if (!game.CanPerform(PlayerAction.PlacePrisoner)) return false;
        var starts = game.Grid.Field.StartCells.Select(c => new Vector2Int(c.X, c.Y))
            .Where(game.Grid.CanPlacePrisoner)
            .OrderBy(c => game.Grid.GetRowEnd(c.y) - c.x).ThenByDescending(c => c.y).ToArray();
        if (starts.Length == 0) return false;
        int owner = game.CurrentPlayer;
        var place = game.Prisoners.Where(p => p.Owner == owner && p.IsInReserve)
            .OrderBy(p => p.Kind == PrisonerKind.Great ? 0 : p.Kind == PrisonerKind.Fast ? 1 : 2).FirstOrDefault();
        if (place == null) return false;
        game.SelectPlacePrisoner();
        if (pointer)
        {
            Click(NamedButton("SelectReservePrisoner"));
            var choice = Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(b => b.name.StartsWith("ReservePrisonerChoice-", StringComparison.Ordinal)
                    && (b.GetComponentInChildren<Text>()?.text ?? "").Contains(place.DisplayName));
            Require(choice != null, "The intended prisoner should be available via the reserve picker.");
            Click(choice);
        }
        else game.SelectReservePrisoner(place);
        Require(game.SelectedReservePrisoner == place, "Reserve selector must choose the requested typed prisoner.");
        if (pointer) ClickCell(starts[0]);
        else game.OnCellClicked(starts[0]);
        Require(place.IsOnBoard && place.Cell == starts[0], "Typed placement must use the selected prisoner.");
        return true;
    }

    private static bool TryMove()
    {
        if (!game.CanPerform(PlayerAction.Move)) return false;
        game.SelectMove();
        foreach (var p in game.Prisoners.Where(p => p.Owner == game.CurrentPlayer && p.IsOnBoard)
                     .OrderByDescending(p => p.Cell.x).ToArray())
        {
            if (!game.CanOperate) return true;
            // Clear a legal destination selected implicitly by clicking a different piece.
            if (game.SelectedPrisoner != null && game.SelectedPrisoner != p)
            {
                game.SelectMove();
                if (!game.CanOperate) return true;
            }
            game.OnPrisonerClicked(p);
            if (game.CanConfirmNormalEscape) { game.MoveRightOrEscape(); return true; }
            var cells = game.Grid.Field.Cells.Select(c => new Vector2Int(c.X, c.Y))
                .Where(c => c != p.Cell && c.x > p.Cell.x && game.CanTargetCell(c))
                .OrderBy(c => game.Grid.OccupantAt(c) != null).ThenByDescending(c => c.x).ToArray();
            if (cells.Length == 0) continue;
            game.OnCellClicked(cells[0]);
            if (game.ActionDeclared || game.ActionConsumed || game.State == GameState.Result) return true;
        }
        return false;
    }

    private static bool TryCardMove()
    {
        int owner = game.CurrentPlayer;
        var pair = game.Prisoners.Where(p => p.Owner == owner && p.IsOnBoard)
            .Select(p => (piece: p, target: p.Cell + Vector2Int.right))
            .FirstOrDefault(x => game.Grid.IsInside(x.target) && game.Grid.OccupantAt(x.target) == null &&
                 x.piece.Kind != PrisonerKind.Eccentric);
        if (pair.piece == null) return false;
        int index = Enumerable.Range(0, game.Hand(owner).Count)
            .Where(i => game.Hand(owner)[i] is SkillMoveOneCard && game.CanUseCard(owner, i)).DefaultIfEmpty(-1).First();
        if (index < 0 || !game.UseCard(owner, index)) return false;
        game.OnPrisonerClicked(pair.piece); game.OnCellClicked(pair.target);
        if (game.IsSelectingSkillTarget) { game.CancelSkillSelection(); return false; }
        Require(pair.piece.Cell == pair.target, "Resolved card must move the selected prisoner one cell.");
        return true;
    }

    private static bool TryFence()
    {
        if (game.CanPerform(PlayerAction.PlaceFence))
        {
            game.SelectPlaceFence();
            foreach (var cell in game.Grid.Field.Cells)
            {
                var c = new Vector2Int(cell.X, cell.Y);
                if (!game.CanTargetCell(c)) continue;
                game.OnCellClicked(c);
                if (game.ActionDeclared || game.ActionConsumed) return true;
            }
        }
        if (!game.CanPerform(PlayerAction.RemoveFence)) return false;
        game.SelectRemoveFence();
        foreach (var cell in game.Grid.Field.Cells)
        {
            var c = new Vector2Int(cell.X, cell.Y);
            if (!game.CanTargetCell(c)) continue;
            game.OnCellClicked(c);
            if (game.ActionDeclared || game.ActionConsumed) return true;
        }
        return false;
    }

    private static void CheckFreshMatch(string label)
    {
        Require(game.UsesTypedPrisoners && game.PlayerCount == 3 && game.Round == 1, label + ": typed 3-player round one.");
        Require(game.Grid.Field.StageId == "01" && game.Grid.FenceCount == 5, label + ": Stage 01 board/fences reset.");
        Require(game.Phase == TurnPhase.PlayerInput && game.Winner == -1 && game.Guard.PublicHistory.Count == 0,
            label + ": result and history reset.");
        Require(game.Cards.DrawCount == 29 && game.Cards.Used.Count == 0, label + ": one initial draw and fresh skill deck.");
        for (int owner = 0; owner < game.PlayerCount; owner++)
        {
            var pieces = game.Prisoners.Where(p => p.Owner == owner).ToArray();
            Require(pieces.Length == 6 && pieces.Select(p => p.Kind).Distinct().Count() == 6 &&
                pieces.All(p => p.IsInReserve && !p.Captured && !p.Escaped),
                label + ": each player starts with six distinct reserve prisoners.");
            Require(game.Points(owner) == 0 && !game.IsEliminated(owner) && game.OnBoardCount(owner) == 0
                && game.Hand(owner).Count == (owner == game.CurrentPlayer ? 1 : 0),
                label + ": points, elimination, board and hands reset.");
        }
    }

    private static void CheckTerminalResult()
    {
        Require(game.State == GameState.Result && game.Phase == TurnPhase.Finished && !string.IsNullOrWhiteSpace(game.ResultMessage),
            "Terminal result must have visible outcome text.");
        if (game.Winner >= 0) Require(game.Points(game.Winner) >= 3, "Winner must have at least three points.");
        else Require(Enumerable.Range(0, game.PlayerCount).All(game.IsEliminated), "No winner requires all players eliminated.");
    }

    private static void CheckInputLocked()
    {
        int round = game.Round, winner = game.Winner;
        game.EndTurn();
        game.OnCellClicked(new Vector2Int(0, 0));
        Require(!game.CanOperate && !game.CanEndTurn && game.State == GameState.Result && game.Round == round && game.Winner == winner,
            "Gameplay inputs must not alter a finished match.");
    }

    private static Button ReplayButton() => Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
        .FirstOrDefault(b => b.name == "ReplayStage01") ?? VisibleButton("再戦", "もう一度");

    private static Button NamedButton(string name)
    {
        var button = Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(b => b.name == name);
        if (button == null) throw new InvalidOperationException("Expected visible uGUI button: " + name);
        return button;
    }

    private static Button VisibleButton(params string[] labels)
    {
        var buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (string label in labels)
        {
            var button = buttons.FirstOrDefault(b => (b.GetComponentInChildren<Text>()?.text ?? b.name).Contains(label));
            if (button != null) return button;
        }
        throw new InvalidOperationException("Missing visible uGUI button: " + string.Join(" / ", labels));
    }

    private static void Click(Button button)
    {
        Require(button != null && button.isActiveAndEnabled && button.IsInteractable(),
            "The button must be actionable: " + (button != null ? button.name : "<null>"));
        Require(EventSystem.current != null, "Scene must have an EventSystem.");
        ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current)
        { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
    }

    private static void ClickCell(Vector2Int cell)
    {
        var cam = Camera.main;
        Require(cam != null && EventSystem.current != null, "Camera and event system must exist for real pointer routing.");
        Physics.SyncTransforms();
        Canvas.ForceUpdateCanvases();
        var point = cam.WorldToScreenPoint(game.Grid.WorldPosition(cell) + Vector3.up * .076f);
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = point };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(data, hits);
        Require(hits.Count > 0 && hits[0].gameObject.TryGetComponent<GridCell>(out _)
            && hits[0].gameObject.name == game.Grid.CellName(cell), "Live HUD or board blocked click at " + cell +
            "; first hit=" + (hits.Count == 0 ? "<none>" : hits[0].gameObject.name));
        data.pointerCurrentRaycast = hits[0];
        ExecuteEvents.Execute(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
    }

    private static void Require(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Finish(int code, string summary)
    {
        SessionState.EraseBool(SessionKey);
        SessionState.EraseString(SessionKey + ".started");
        EditorApplication.update -= Tick;
        (checks as IDisposable)?.Dispose();
        checks = null;
        var output = summary + Environment.NewLine + string.Join(Environment.NewLine, report);
        File.WriteAllText(ResultPath, output);
        if (code == 0) Debug.Log(output); else Debug.LogError(output);
        EditorApplication.Exit(code);
    }
}
