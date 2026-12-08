using System;
using System.Collections.Generic;
using UnityEngine;

namespace Daidatsugoku
{
    public sealed partial class GameManager
    {
        private static readonly PrisonerKind[] TypedRoster =
        {
            PrisonerKind.Great, PrisonerKind.Fast, PrisonerKind.Eccentric,
            PrisonerKind.Talented, PrisonerKind.Perfect, PrisonerKind.Brutal
        };
        private static readonly Vector2Int[] StraightDirection = { Vector2Int.right };
        private static readonly Vector2Int[] DiagonalDirections = { new(1, 1), new(1, -1) };
        private readonly int[] escapePoints = new int[4];
        private bool typedPrisonersRequested = true;
        private Prisoner abilitySource;
        private readonly List<Prisoner> pendingAbilityTargets = new();
        private readonly List<Prisoner> orderedAbilityTargets = new();

        public bool UsesTypedPrisoners => typedPrisonersRequested && StarterSkillRules;
        public Prisoner SelectedReservePrisoner { get; private set; }
        public Prisoner SelectedPrisoner => selected;
        public int Points(int owner) => owner >= 0 && owner < PlayerCount ?
            (UsesTypedPrisoners ? escapePoints[owner] : escaped[owner]) : 0;
        public bool IsEliminated(int owner) => UsesTypedPrisoners && owner >= 0 && owner < PlayerCount &&
            Points(owner) < 3 && ReserveCount(owner) == 0 && OnBoardCount(owner) == 0;
        public Func<int, int> CollisionRandomIndex { get; set; }
        public event Action<PatrolCard> GuardCardRevealed;

        private void CreateMatchRoster()
        {
            Array.Clear(escapePoints, 0, escapePoints.Length);
            for (int owner = 0; owner < PlayerCount; owner++)
            {
                var origin = new Vector2Int(0, owner);
                if (UsesTypedPrisoners)
                    foreach (var kind in TypedRoster)
                        prisoners.Add(Grid.CreatePrisoner(owner, origin, Colors[owner], kind));
                else
                    for (int i = 0; i < 3; i++)
                        prisoners.Add(Grid.CreatePrisoner(owner, origin, Colors[owner]));
            }
        }

        public bool SelectReservePrisoner(Prisoner piece)
        {
            if (HistoryInputBlocked || !CanOperate || piece == null || piece.Owner != CurrentPlayer ||
                !piece.IsInReserve || !prisoners.Contains(piece) || !CanPerform(PlayerAction.PlacePrisoner)) return false;
            ClearSelection(); Action = PlayerAction.PlacePrisoner; SelectedReservePrisoner = piece;
            Say(piece.DisplayName + "：空いているスタートマスを選んでください。");
            return true;
        }

        public bool CanTargetCell(Vector2Int cell)
        {
            if (HistoryInputBlocked || Grid == null || !Grid.IsInside(cell)) return false;
            if (IsSelectingPrisonerAbility) return pendingAbilityTargets.Contains(Grid.OccupantAt(cell));
            if (IsSelectingSkillTarget)
            {
                var target = Grid.OccupantAt(cell);
                if (pendingSkill is SkillGuardRescueCard) return IsRescuable(guardEvent, target);
                if (selected != null && CanResolveCardMove(selected, cell)) return true;
                return target != null && target.Owner == skillOwner && HasMoveDestination(target);
            }
            if (!CanOperate) return false;
            if (Action == PlayerAction.PlacePrisoner)
                return (!UsesTypedPrisoners || SelectedReservePrisoner != null) && CanDeploy(cell);
            if (Action == PlayerAction.Move)
            {
                if (selected != null && CanMove(selected, cell)) return true;
                var piece = Grid.OccupantAt(cell);
                return piece != null && piece.Owner == CurrentPlayer &&
                    (!UsesTypedPrisoners || HasTypedNormalMove(piece));
            }
            return CanFence(Grid.BoundaryOf(cell, CellEdge.North), Action == PlayerAction.PlaceFence);
        }

        private readonly struct TypedMove
        {
            public readonly Vector2Int Terminal;
            public readonly Vector2Int LastOnBoard;
            public readonly bool Escape;
            public readonly Prisoner Collision;
            public TypedMove(Vector2Int terminal, Vector2Int last, bool escape, Prisoner collision)
            { Terminal = terminal; LastOnBoard = last; Escape = escape; Collision = collision; }
        }

        private IEnumerable<Vector2Int> NormalDirections(Prisoner piece)
            => piece.Kind == PrisonerKind.Eccentric ? DiagonalDirections : StraightDirection;

        private bool TryTraceNormal(Prisoner piece, Vector2Int step, out TypedMove result)
        {
            result = default;
            if (piece == null || !piece.IsOnBoard) return false;
            var last = piece.Cell;
            for (int i = 0, distance = piece.Kind == PrisonerKind.Fast ? 2 : 1; i < distance; i++)
            {
                var next = last + step;
                if (Grid.IsExitCell(last) && step.x == 1 && next.y >= 0 && next.y < Grid.RowCount)
                { result = new TypedMove(next, last, true, null); return true; }
                if (!Grid.IsInside(next)) return false;
                var occupant = Grid.OccupantAt(next, piece);
                if (occupant != null)
                {
                    if (ActiveCollisionResolver == null) return false;
                    result = new TypedMove(next, last, false, occupant); return true;
                }
                last = next;
            }
            result = new TypedMove(last, last, false, null); return true;
        }

        private bool HasTypedNormalMove(Prisoner piece)
        {
            if (piece == null) return false;
            foreach (var direction in NormalDirections(piece)) if (TryTraceNormal(piece, direction, out _)) return true;
            return false;
        }

        private bool TryFindNormalTarget(Prisoner piece, Vector2Int target, out Vector2Int direction)
        {
            direction = default;
            if (piece == null || piece.Owner != CurrentPlayer) return false;
            foreach (var step in NormalDirections(piece))
                if (TryTraceNormal(piece, step, out var move) && !move.Escape && move.Terminal == target)
                { direction = step; return true; }
            return false;
        }

        private bool TryFindNormalEscape(Prisoner piece, out Vector2Int direction)
        {
            direction = default;
            if (piece == null || piece.Owner != CurrentPlayer) return false;
            foreach (var step in NormalDirections(piece))
                if (TryTraceNormal(piece, step, out var move) && move.Escape)
                { direction = step; return true; }
            return false;
        }

        public bool CanConfirmNormalEscape => UsesTypedPrisoners && CanOperate && Action == PlayerAction.Move &&
            TryFindNormalEscape(selected, out _);

        private void DeclareTypedMove(Prisoner piece, Vector2Int direction)
        {
            if (!TryTraceNormal(piece, direction, out var planned)) return;
            var trigger = new TurnEvent(TurnEventKind.NormalAction, CurrentPlayer, action: PlayerAction.Move,
                prisoner: piece, destination: planned.Terminal);
            Declare(trigger, () =>
            {
                if (!TryTraceNormal(piece, direction, out var actual)) return;
                if (actual.Escape) { ConfirmEscape(piece); return; }
                if (actual.Collision == null) { piece.MoveTo(actual.Terminal); return; }
                // A fast piece traverses the unoccupied first cell before fighting on the second.
                if (piece.Cell != actual.LastOnBoard) piece.MoveTo(actual.LastOnBoard);
                if (!ActiveCollisionResolver.TryResolve(this, piece, actual.Collision, actual.Terminal, out string reason))
                    WaitForSpecification(string.IsNullOrEmpty(reason) ? "喧嘩の処理に失敗しました。" : reason, null);
            });
        }

        private bool HasTalentedPrisoner(int owner)
        {
            foreach (var piece in prisoners)
                if (piece.Owner == owner && piece.Kind == PrisonerKind.Talented && piece.IsOnBoard) return true;
            return false;
        }

        private int NextLivingTurnIndex(int first)
        {
            for (int i = first; i < order.Count; i++) if (!IsEliminated(order[i])) return i;
            return order.Count;
        }

        private void FinishTypedMatch(int winner)
        {
            if (State == GameState.Result) return;
            Winner = winner; State = GameState.Result; Phase = TurnPhase.Finished;
            ClearAbilitySelection(); ClearSkillSelection(); SelectedReservePrisoner = null; StopAllCoroutines();
            ResultMessage = winner < 0 ? "全員脱落：勝者なし" : $"P{winner + 1} の勝利！\n脱獄ポイント：{Points(winner)}";
            if (winner >= 0) WinnerConfirmed?.Invoke(winner);
            Notify();
        }

        public bool IsSelectingPrisonerAbility => abilitySource != null;
        public IReadOnlyList<Prisoner> PendingAbilityTargets => pendingAbilityTargets.AsReadOnly();
        public bool CanConfirmPrisonerAbility => IsSelectingPrisonerAbility && pendingAbilityTargets.Count == 0;
        public bool CanUsePrisonerAbility(Prisoner piece) => UsesTypedPrisoners && !HistoryInputBlocked &&
            !IsSelectingSkillTarget && !IsSelectingPrisonerAbility && IsPlayerTurn && Phase == TurnPhase.PlayerInput &&
            operation == null && OverflowPlayer < 0 && piece != null && piece.IsOnBoard && piece.Owner == CurrentPlayer &&
            piece.Kind == PrisonerKind.Brutal && !piece.AbilityUsed && prisoners.Contains(piece);

        public bool BeginPrisonerAbility(Prisoner piece)
        {
            if (!CanUsePrisonerAbility(piece)) return false;
            ClearSelection(); SelectedReservePrisoner = null; abilitySource = piece;
            foreach (var target in prisoners)
                if (IsAbilityNeighbor(piece, target)) pendingAbilityTargets.Add(target);
            Say(pendingAbilityTargets.Count == 0 ? "周囲に対象がいません。能力を使いますか？" : "粗暴な囚人：対象を処理したい順番で選んでください。");
            return true;
        }

        private static bool IsAbilityNeighbor(Prisoner source, Prisoner target)
        {
            if (source == null || target == null || source == target || !source.IsOnBoard || !target.IsOnBoard) return false;
            var delta = target.Cell - source.Cell;
            return Mathf.Abs(delta.x) <= 1 && Mathf.Abs(delta.y) <= 1 && delta != Vector2Int.zero;
        }

        public bool ChooseAbilityTarget(Prisoner target)
        {
            if (HistoryInputBlocked || !IsSelectingPrisonerAbility || !pendingAbilityTargets.Remove(target)) return false;
            orderedAbilityTargets.Add(target);
            Say(CanConfirmPrisonerAbility ? "粗暴な囚人：この順番で能力を使いますか？" : "粗暴な囚人：次に処理する対象を選んでください。");
            return true;
        }

        public void CancelPrisonerAbility()
        {
            if (HistoryInputBlocked || !IsSelectingPrisonerAbility) return;
            ClearAbilitySelection(); UpdatePlayerInput();
        }

        public void ConfirmPrisonerAbility()
        {
            if (HistoryInputBlocked || !CanConfirmPrisonerAbility) return;
            var source = abilitySource;
            var targets = orderedAbilityTargets.ToArray();
            ClearAbilitySelection();
            if (!CanUsePrisonerAbility(source)) { UpdatePlayerInput(); return; }
            source.MarkAbilityUsed();
            foreach (var target in targets)
            {
                if (!source.IsOnBoard || State == GameState.Result) break;
                if (IsAbilityNeighbor(source, target)) target.FailEscape();
            }
            Grid.RefreshPiecePositions(prisoners);
            if (!CheckVictory()) UpdatePlayerInput();
        }

        private void ClearAbilitySelection() { abilitySource = null; pendingAbilityTargets.Clear(); orderedAbilityTargets.Clear(); }

        private sealed class GuardDefenseService : IGuardPrisonerBatchService
        {
            private readonly IGuardPrisonerService inner;
            public GuardDefenseService(IGuardPrisonerService inner) { this.inner = inner; }
            public void FailEscape(Prisoner piece) { if (!piece.TryUsePerfectDefense()) inner.FailEscape(piece); }
            public void FailEscape(IReadOnlyList<Prisoner> targets)
            {
                var unprotected = new List<Prisoner>();
                foreach (var piece in targets) if (!piece.TryUsePerfectDefense()) unprotected.Add(piece);
                if (unprotected.Count == 0) return;
                if (inner is IGuardPrisonerBatchService batch) batch.FailEscape(unprotected);
                else foreach (var piece in unprotected) inner.FailEscape(piece);
            }
        }

        private void ApplyGuardFailure(IReadOnlyList<Prisoner> targets)
        {
            if (!UsesTypedPrisoners) { Guard.ApplyMonitoringFailure(targets); return; }
            var old = Guard.PrisonerService;
            Guard.PrisonerService = new GuardDefenseService(old);
            try { Guard.ApplyMonitoringFailure(targets); }
            finally { Guard.PrisonerService = old; }
        }
    }
}
