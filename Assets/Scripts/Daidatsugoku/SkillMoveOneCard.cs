using UnityEngine;

namespace Daidatsugoku
{
    public sealed class SkillMoveOneCard : SkillCardDefinition
    {
        public override string DisplayName => "1マス移動";
        public override bool CanPlay(GameManager game, int owner, TurnEvent trigger)
            => game != null && trigger == null && game.IsPlayerTurn && game.CurrentPlayer == owner
                && game.Phase == TurnPhase.PlayerInput && game.HasSkillMove(owner);
        public override void Resolve(GameManager game, int owner, TurnEvent activation)
            => game.ResolveSkillMove(activation);
    }
}
