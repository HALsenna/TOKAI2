using UnityEngine;
using UnityEngine.EventSystems;

namespace Daidatsugoku
{
    public enum PrisonerKind { Generic, Great, Fast, Eccentric, Talented, Perfect, Brutal }

    public sealed class Prisoner : MonoBehaviour, IPointerClickHandler
    {
        public int Owner { get; private set; }
        public PrisonerKind Kind { get; private set; }
        public bool AbilityUsed { get; private set; }
        public string DisplayName => Kind switch
        {
            PrisonerKind.Great => "偉大な囚人",
            PrisonerKind.Fast => "俊足の囚人",
            PrisonerKind.Eccentric => "偏屈な囚人",
            PrisonerKind.Talented => "有能な囚人",
            PrisonerKind.Perfect => "完璧な囚人",
            PrisonerKind.Brutal => "粗暴な囚人",
            _ => "囚人"
        };
        // Will be set by the individual prisoner roster. Generic pieces move right.
        public bool UsesDiagonalCardMovement { get; private set; }
        public Vector2Int Cell { get; private set; }
        public bool Captured { get; private set; }
        public bool Escaped { get; private set; }
        public bool IsInReserve { get; private set; } = true;
        public bool IsOnBoard => !IsInReserve && !Captured && !Escaped;
        private GameManager game;
        private Renderer body;
        private Color color;

        public void Initialize(GameManager manager, int owner, Vector2Int cell, Color tint, bool usesDiagonalCardMovement = false, PrisonerKind kind = PrisonerKind.Generic)
        {
            game = manager; Owner = owner; Cell = cell; color = tint; Kind = kind; AbilityUsed = false; UsesDiagonalCardMovement = usesDiagonalCardMovement || Kind == PrisonerKind.Eccentric;
            body = GetComponent<Renderer>();
            body.sharedMaterial = manager.Grid.GetMaterial(tint);
            name = Kind == PrisonerKind.Generic ? $"P{owner + 1}_Prisoner" : $"P{owner + 1}_{Kind}";
            gameObject.SetActive(false);
        }

        public void Deploy(Vector2Int cell)
        {
            if (!IsInReserve || !game.Grid.IsInside(cell) || game.Grid.OccupantAt(cell, this) != null) return;
            Cell = cell; IsInReserve = false; gameObject.SetActive(true);
        }
        public void MoveTo(Vector2Int cell)
        {
            if (IsOnBoard && game.Grid.IsInside(cell) && game.Grid.OccupantAt(cell, this) == null) Cell = cell;
        }
        internal void PlaceAfterCollision(Vector2Int cell) => Cell = cell;
        internal void ReturnToReserve() { TryUsePerfectDefense(); IsInReserve = true; gameObject.SetActive(false); }
        internal void MarkAbilityUsed() => AbilityUsed = true;
        internal bool TryUsePerfectDefense()
        {
            if (Kind != PrisonerKind.Perfect || AbilityUsed || !IsOnBoard) return false;
            MarkAbilityUsed(); return true;
        }
        internal void FailEscape() { if (!TryUsePerfectDefense()) Capture(); }
        public void SetSelected(bool value) => body.sharedMaterial = game.Grid.GetMaterial(value ? Color.white : color);
        public void Capture() { Captured = true; gameObject.SetActive(false); }
        public void Escape() { Escaped = true; gameObject.SetActive(false); }
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) game.OnPrisonerClicked(this);
        }
    }
}
