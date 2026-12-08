using UnityEngine;
using UnityEngine.EventSystems;

namespace Daidatsugoku
{
    public sealed class Prisoner : MonoBehaviour, IPointerClickHandler
    {
        public int Owner { get; private set; }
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

        public void Initialize(GameManager manager, int owner, Vector2Int cell, Color tint, bool usesDiagonalCardMovement = false)
        {
            game = manager; Owner = owner; Cell = cell; color = tint; UsesDiagonalCardMovement = usesDiagonalCardMovement;
            body = GetComponent<Renderer>();
            body.sharedMaterial = manager.Grid.GetMaterial(tint);
            name = $"P{owner + 1}_Prisoner";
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
        internal void ReturnToReserve() { IsInReserve = true; gameObject.SetActive(false); }
        public void SetSelected(bool value) => body.sharedMaterial = game.Grid.GetMaterial(value ? Color.white : color);
        public void Capture() { Captured = true; gameObject.SetActive(false); }
        public void Escape() { Escaped = true; gameObject.SetActive(false); }
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) game.OnPrisonerClicked(this);
        }
    }
}
