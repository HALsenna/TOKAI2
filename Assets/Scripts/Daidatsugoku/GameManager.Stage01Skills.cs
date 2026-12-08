using System.Collections.Generic;
using UnityEngine;

namespace Daidatsugoku
{
    public sealed partial class GameManager
    {
        private int skillOwner = -1, skillIndex = -1;
        private SkillCardDefinition pendingSkill;
        private readonly IPrisonerCollisionResolver starterCollisionResolver = new Stage01CollisionResolver();
        private IPrisonerCollisionResolver ActiveCollisionResolver =>
            CollisionResolver ?? (StarterSkillRules ? starterCollisionResolver : null);
        private readonly HashSet<Prisoner> rescuedByCard = new();
        private List<Prisoner> starterGuardSnapshot;
        private bool StarterSkillRules => flowPolicy is Stage01SkillFlowPolicy;
        public bool IsSelectingSkillTarget => pendingSkill != null;
        public SkillCardDefinition PendingSkillCard => pendingSkill;
        public event System.Action<SkillCardDefinition> SkillCardPresented;
        public bool CanConfirmSkillEscape => pendingSkill is SkillMoveOneCard && TryGetSkillEscape(out _);

        internal bool HasSkillMove(int owner)
        {
            foreach (var piece in prisoners)
                if (piece.Owner == owner && HasMoveDestination(piece)) return true;
            return false;
        }

        private IEnumerable<Vector2Int> OneStepDestinations(Prisoner piece)
        {
            if (piece.UsesDiagonalCardMovement)
            {
                yield return piece.Cell + new Vector2Int(1, 1);
                yield return piece.Cell + new Vector2Int(1, -1);
            }
            else yield return piece.Cell + Vector2Int.right;
        }

        private bool IsCardEscape(Prisoner piece, Vector2Int cell)
            => Grid.IsExitCell(piece.Cell) && cell.x == piece.Cell.x + 1 && cell.y >= 0 && cell.y < Grid.RowCount;

        private bool CanResolveCardMove(Prisoner piece, Vector2Int cell)
        {
            if (piece == null || !piece.IsOnBoard) return false;
            bool direction = false;
            foreach (var option in OneStepDestinations(piece)) if (option == cell) direction = true;
            if (!direction) return false;
            if (IsCardEscape(piece, cell)) return true;
            return Grid.IsInside(cell) && (Grid.OccupantAt(cell, piece) == null || ActiveCollisionResolver != null);
        }

        private bool HasMoveDestination(Prisoner piece)
        {
            if (!piece.IsOnBoard) return false;
            foreach (var cell in OneStepDestinations(piece)) if (CanResolveCardMove(piece, cell)) return true;
            return false;
        }

        private bool TryGetSkillEscape(out Vector2Int cell)
        {
            cell = default;
            if (selected == null || !selected.IsOnBoard) return false;
            foreach (var option in OneStepDestinations(selected))
                if (IsCardEscape(selected, option)) { cell = option; return true; }
            return false;
        }

        internal bool HasSkillRescue(TurnEvent trigger)
        {
            if (trigger?.CaptureTargets == null) return false;
            foreach (var piece in trigger.CaptureTargets)
                if (IsRescuable(trigger, piece)) return true;
            return false;
        }

        private bool IsRescuable(TurnEvent trigger, Prisoner piece) =>
            trigger?.CaptureTargets != null && piece != null && piece.IsOnBoard &&
            piece.Owner == trigger.Target && !rescuedByCard.Contains(piece) &&
            ContainsCaptureTarget(trigger.CaptureTargets, piece);

        private static bool ContainsCaptureTarget(IReadOnlyList<Prisoner> targets, Prisoner piece)
        {
            foreach (var target in targets) if (target == piece) return true;
            return false;
        }

        private bool BeginSkillSelection(int owner, int index, SkillCardDefinition card)
        {
            ClearSelection();
            skillOwner = owner; skillIndex = index; pendingSkill = card;
            Say(card is SkillGuardRescueCard ? "監視無効：救う自分の囚人を選んでください。"
                : "1マス移動：動かす自分の囚人を選んでください。");
            return true;
        }

        private void ClearSkillSelection()
        {
            pendingSkill = null; skillOwner = skillIndex = -1; ClearSelection();
        }
        public void CancelSkillSelection()
        {
            if (HistoryInputBlocked || !IsSelectingSkillTarget) return;
            ClearSkillSelection();
            Say(IsGuardResponse ? "対応カードまたはパスを選択してください。" : "カードの対象選択を取り消しました。");
        }

        private void SelectSkillPrisoner(Prisoner piece)
        {
            if (piece == null || !piece.IsOnBoard || !prisoners.Contains(piece)) return;
            if (pendingSkill is SkillGuardRescueCard)
            {
                if (IsRescuable(guardEvent, piece)) CommitTargetedSkill(piece, null);
                return;
            }
            if (selected != null && selected != piece && CanResolveCardMove(selected, piece.Cell))
            {
                CommitTargetedSkill(selected, piece.Cell); return;
            }
            if (piece.Owner != skillOwner || !HasMoveDestination(piece)) return;
            ClearSelection(); selected = piece; selected.SetSelected(true);
            Say(CanConfirmSkillEscape ? "1マス移動：「カードで脱獄」を選べます。" : "1マス移動：移動先のマスを選んでください。");
        }

        private void SelectSkillCell(Vector2Int cell)
        {
            if (!Grid.IsInside(cell)) return;
            if (pendingSkill is SkillMoveOneCard && selected != null && CanResolveCardMove(selected, cell))
            {
                CommitTargetedSkill(selected, cell); return;
            }
            var piece = Grid.OccupantAt(cell);
            if (piece != null) SelectSkillPrisoner(piece);
        }
        public void ConfirmSkillEscape()
        {
            if (!HistoryInputBlocked && pendingSkill is SkillMoveOneCard && TryGetSkillEscape(out var cell))
                CommitTargetedSkill(selected, cell);
        }

        private void CommitTargetedSkill(Prisoner piece, Vector2Int? destination)
        {
            int owner = skillOwner, index = skillIndex;
            var card = pendingSkill;
            var parent = guardEvent;
            if (owner < 0 || owner >= PlayerCount || index < 0 || index >= hands[owner].Count ||
                !ReferenceEquals(hands[owner][index], card) || !card.CanPlay(this, owner, parent)) return;
            var trigger = new TurnEvent(TurnEventKind.SkillActivation, owner, prisoner: piece, destination: destination,
                card: card, parent: parent);
            ClearSkillSelection();
            hands[owner].RemoveAt(index);
            StartOperation(trigger, new CardActivation(card, owner, trigger), parent != null ? () => OpenGuardResponse(parent) : UpdatePlayerInput, false);
        }

        internal void ResolveSkillMove(TurnEvent activation)
        {
            var piece = activation.Prisoner;
            if (piece == null || piece.Owner != activation.Actor || !activation.Destination.HasValue) return;
            var cell = activation.Destination.Value;
            if (!CanResolveCardMove(piece, cell)) return;
            if (IsCardEscape(piece, cell)) ConfirmEscape(piece);
            else
            {
                var occupant = Grid.OccupantAt(cell, piece);
                if (occupant == null) piece.MoveTo(cell);
                else if (ActiveCollisionResolver == null || !ActiveCollisionResolver.TryResolve(this, piece, occupant, cell, out _))
                    throw new System.InvalidOperationException("カード移動の喧嘩処理を解決できませんでした。");
            }
        }

        internal void ResolveSkillRescue(TurnEvent activation)
        {
            if (IsRescuable(activation.Parent, activation.Prisoner) &&
                activation.Actor == activation.Parent.Target)
                rescuedByCard.Add(activation.Prisoner);
        }

        private void OpenStarterGuardResponses(List<Prisoner> targets)
        {
            starterGuardSnapshot = targets;
            rescuedByCard.Clear(); guardTargets.Clear(); guardOwners.Clear();
            foreach (var target in targets)
            {
                if (!guardTargets.TryGetValue(target.Owner, out var list))
                    guardTargets.Add(target.Owner, list = new List<Prisoner>());
                list.Add(target);
            }
            foreach (var owner in order) if (guardTargets.ContainsKey(owner)) guardOwners.Enqueue(owner);
            NextGuardOwner();
        }

        private void ApplyStarterGuardSnapshot()
        {
            var remaining = starterGuardSnapshot.FindAll(piece => !rescuedByCard.Contains(piece));
            starterGuardSnapshot = null;
            try { ApplyGuardFailure(remaining); }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
                WaitForSpecification("囚人発見の通知・状態更新に失敗しました。対局を再開始してください。", null); return;
            }
            Grid.RefreshPiecePositions(prisoners);
            FinishGuardTurn();
        }
    }
}
