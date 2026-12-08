namespace Daidatsugoku
{
    public sealed class SkillGuardRescueCard : SkillCardDefinition
    {
        public override string DisplayName => "監視無効";
        public override bool CanInvalidateGuardMonitoring => true;
        public override bool CanPlay(GameManager game, int owner, TurnEvent trigger)
            => game != null && game.IsGuardResponse && trigger?.Kind == TurnEventKind.GuardCapture
                && trigger.Target == owner && game.HasSkillRescue(trigger);
        public override void Resolve(GameManager game, int owner, TurnEvent activation)
            => game.ResolveSkillRescue(activation);
    }
}
