using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Daidatsugoku;
using UnityEngine;
using Object = UnityEngine.Object;

public static class Stage01SkillChecks
{
    private const BindingFlags PrivateFields = BindingFlags.Instance | BindingFlags.NonPublic;

    // These deterministic effects supplement, not replace, the normal-scene wiring check.
    public static IEnumerator Run(GameManager game, Action<bool, string> require)
    {
        var field = typeof(GameManager).GetField("skillCards", PrivateFields);
        var deck = new List<SkillCardDefinition>((IEnumerable<SkillCardDefinition>)field.GetValue(game));
        int originalCount = (int)typeof(GameManager).GetField("playerCount", PrivateFields).GetValue(game);
        var originalStage = game.SelectedStage;
        var originalPolicy = game.FlowPolicy;
        var originalRules = game.Rules;
        var originalSource = game.Guard.MonitoringSource;
        var originalCollision = game.CollisionResolver;
        var timer = typeof(GameManager).GetField("guardRevealSeconds", PrivateFields);
        var originalTimer = timer.GetValue(game);
        var watching = ScriptableObject.CreateInstance<TurnCheckMonitoring>();
        watching.Card = PatrolCard.WatchAllCells;
        var move = deck.First(c => c is SkillMoveOneCard);
        var rescue = deck.First(c => c is SkillGuardRescueCard);
        try
        {
            game.ConfigureStage(game.Stages.Single(x => x.StageId == "01"));
            game.Configure(3, Array.Empty<SkillCardDefinition>(), null, originalPolicy);
            require(!game.CanStartStage(game.SelectedStage, out var reason) && reason.Contains("設定エラー"),
                "Starter deck must report a missing production configuration before play.");

            game.Configure(3, deck, null, originalPolicy);
            game.CollisionResolver = null;
            game.InitializeGame();
            game.Cards.Reset(new[] { move, move, move }, upper => upper - 1);
            game.StartFirstTurn();
            int owner = game.CurrentPlayer;
            var piece = game.Prisoners.First(x => x.Owner == owner);
            require(!game.CanUseCard(owner, 0), "Movement must require a piece on the board.");
            piece.Deploy(new Vector2Int(0, 0));
            game.Grid.RefreshPiecePositions(game.Prisoners);
            require(game.UseCard(owner, 0) && game.IsSelectingSkillTarget, "Movement opens target selection.");
            require(!game.CanOperate && !game.CanEndTurn, "Target selection cannot leak normal actions.");
            game.OnPrisonerClicked(piece);
            game.OnCellClicked(new Vector2Int(0, 1));
            require(piece.Cell == new Vector2Int(0, 0) && game.Hand(owner).Count == 1, "An illegal direction does not spend the card.");
            game.CancelSkillSelection();
            require(!game.IsSelectingSkillTarget && game.Hand(owner).Count == 1, "Cancel returns the card to its original slot without spending it.");
            require(game.UseCard(owner, 0), "Movement is available before the normal action.");
            game.OnPrisonerClicked(piece);
            game.OnCellClicked(new Vector2Int(1, 0));
            require(piece.Cell == new Vector2Int(1, 0) && !game.ActionConsumed && game.Cards.Used.Count == 1,
                "Move exactly one step; spend the card but not the normal action.");

            game.SelectPlacePrisoner();
            game.OnCellClicked(new Vector2Int(0, 1));
            require(game.ActionConsumed && game.DrawSkillCard(owner), "Normal action remains usable after a card.");
            var defender = game.Prisoners.First(x => x.Owner != owner);
            defender.Deploy(new Vector2Int(2, 0));
            require(game.UseCard(owner, 0), "Movement is available after the normal action.");
            game.OnPrisonerClicked(piece);
            game.OnPrisonerClicked(defender);
            require(game.Phase == TurnPhase.PlayerInput && game.ActionConsumed && game.Cards.Used.Count == 2 &&
                game.Prisoners.Where(x => x.IsOnBoard).Select(x => x.Cell).Distinct().Count() == game.Prisoners.Count(x => x.IsOnBoard),
                "Occupied destination resolves a fight without stacking pieces, changing action consumption or stalling.");

            game.Cards.Reset(Array.Empty<SkillCardDefinition>(), upper => upper - 1);
            require(!game.DrawSkillCard(owner) && game.Phase == TurnPhase.PlayerInput, "Empty draw/used piles safely give zero cards.");
            game.EndTurn(); game.ConfirmHandoff();
            require(game.Phase == TurnPhase.PlayerInput, "An empty pile at turn start must not stall the next player.");

            game.Guard.MonitoringSource = watching;
            timer.SetValue(game, 0f);
            game.InitializeGame();
            game.Cards.Reset(Enumerable.Repeat(rescue, 7), upper => upper - 1);
            game.StartFirstTurn();
            int first = game.CurrentPlayer, next = game.TurnOrder[1];
            var mine = game.Prisoners.Where(x => x.Owner == first).ToArray();
            var theirs = game.Prisoners.First(x => x.Owner == next);
            mine[0].Deploy(new Vector2Int(3, 1)); mine[1].Deploy(new Vector2Int(3, 2));
            mine[2].Deploy(new Vector2Int(3, 3)); theirs.Deploy(new Vector2Int(3, 4));
            game.DrawSkillCard(first); game.DrawSkillCard(first);
            require(!game.CanUseCard(first, 0), "The rescue card cannot be played in a normal turn.");

            for (int i = 0; i < 3; i++)
            {
                if (i > 0) game.ConfirmHandoff();
                game.SelectRemoveFence();
                var cell = game.Grid.Field.InitialFences.Select(x => new Vector2Int(x.X, x.Y)).First(x => game.Grid.HasFence(x));
                game.OnBoundaryClicked(game.Grid.BoundaryOf(cell, CellEdge.North));
                require(game.CanEndTurn, "A valid normal action is needed to reach monitoring.");
                game.EndTurn();
            }
            foreach (var cell in game.Grid.Field.InitialFences) game.Grid.RemoveFence(new Vector2Int(cell.X, cell.Y));
            game.Grid.RefreshPiecePositions(game.Prisoners);
            float until = Time.realtimeSinceStartup + 5f;
            while (game.Phase == TurnPhase.GuardReveal && Time.realtimeSinceStartup < until) yield return null;
            require(game.IsGuardResponse && game.Responder == first && game.Guard.PublicHistory.Count == 1,
                "Monitoring opens response for the first eligible owner after publication.");
            require(game.UseCard(first, 0), "Monitoring rescue must open target selection.");
            game.OnPrisonerClicked(theirs);
            require(game.IsSelectingSkillTarget && game.Hand(first).Count == 3, "Another owner's piece cannot be rescued.");
            game.OnPrisonerClicked(mine[0]);
            require(game.IsGuardResponse && game.Responder == first && game.Hand(first).Count == 2,
                "One card spends exactly once and keeps the same owner's response window.");
            require(game.UseCard(first, 0), "Another card can rescue another own target.");
            game.OnPrisonerClicked(mine[0]);
            require(game.IsSelectingSkillTarget && game.Hand(first).Count == 2, "An already-rescued target does not spend another card.");
            game.OnPrisonerClicked(mine[1]);
            game.PassResponse();
            require(game.IsGuardResponse && game.Responder == next, "Pass advances in original turn order.");
            require(mine.All(x => x.IsOnBoard) && theirs.IsOnBoard, "Capture waits until all owner responses finish.");
            game.PassResponse();
            require(mine[0].IsOnBoard && mine[1].IsOnBoard && mine[2].Captured && theirs.Captured &&
                game.Round == 2 && game.Guard.PublicHistory.Count == 1,
                "Only selected own pieces survive; the recorded monitoring draw is not altered.");
        }
        finally
        {
            timer.SetValue(game, originalTimer);
            game.Guard.MonitoringSource = originalSource;
            game.CollisionResolver = originalCollision;
            game.ConfigureStage(originalStage);
            game.Configure(originalCount, deck, originalRules, originalPolicy);
            if (originalStage != null) game.InitializeGame(); else game.ShowStageSelection();
            Object.DestroyImmediate(watching);
        }
    }
}
