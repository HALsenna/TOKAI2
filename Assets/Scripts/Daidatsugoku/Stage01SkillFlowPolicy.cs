using System.Collections.Generic;
using UnityEngine;

namespace Daidatsugoku
{
    public sealed class Stage01SkillFlowPolicy : TurnFlowPolicy
    {
        public const int MoveCount = 24, RescueCount = 6;
        internal static bool HasExpectedDeck(IReadOnlyList<SkillCardDefinition> cards)
        {
            if (cards == null || cards.Count != MoveCount + RescueCount) return false;
            int move = 0, rescue = 0;
            foreach (var card in cards)
            {
                if (card is SkillMoveOneCard) move++;
                else if (card is SkillGuardRescueCard) rescue++;
            }
            return move == MoveCount && rescue == RescueCount;
        }

        public override bool TryPlanResponses(GameManager game, TurnEvent trigger, IReadOnlyList<int> eligibleOwners,
            out ResponsePlan plan, out string reason)
        {
            plan = ResponsePlan.WithoutResponses;
            bool supported = trigger?.Kind == TurnEventKind.NormalAction ||
                (trigger?.Kind == TurnEventKind.SkillActivation &&
                 ((trigger.Card is SkillMoveOneCard && trigger.Parent == null) ||
                  (trigger.Card is SkillGuardRescueCard && trigger.Parent?.Kind == TurnEventKind.GuardCapture)));
            reason = supported && eligibleOwners?.Count == 0 ? null : "初回カードセットに未定義の割り込みが発生しました。";
            return reason == null;
        }
    }
}
