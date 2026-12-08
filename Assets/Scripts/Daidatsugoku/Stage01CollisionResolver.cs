using System.Collections.Generic;
using UnityEngine;

namespace Daidatsugoku
{
    /// <summary>SYS-PRISONER-001 push resolution for the Stage 01 roster.</summary>
    internal sealed class Stage01CollisionResolver : IPrisonerCollisionResolver
    {
        public bool TryResolve(GameManager game, Prisoner incoming, Prisoner stationary, Vector2Int destination, out string reason)
        {
            reason = null;
            if (incoming == null || stationary == null || incoming == stationary || !incoming.IsOnBoard ||
                !stationary.IsOnBoard || stationary.Cell != destination)
            {
                reason = "喧嘩の対象を確認できません。"; return false;
            }
            var occupied = new Dictionary<Vector2Int, Prisoner>();
            foreach (var piece in game.Prisoners)
                if (piece.IsOnBoard && piece != incoming) occupied.Add(piece.Cell, piece);

            var random = game.CollisionRandomIndex ?? (upper => Random.Range(0, upper));
            var pairs = new HashSet<(Prisoner, Prisoner)>();
            Prisoner returning = null, escaping = null, removed = null;
            var cursor = destination;
            var mover = incoming;
            while (game.Grid.IsInside(cursor))
            {
                if (!occupied.TryGetValue(cursor, out var defender))
                {
                    occupied.Add(cursor, mover);
                    break;
                }
                if (pairs.Contains((defender, mover)) || !pairs.Add((mover, defender)))
                {
                    removed = mover;
                    break;
                }

                if (random(100) >= 70)
                {
                    occupied[cursor] = mover;
                    mover = defender;
                }
                cursor.x += random(100) < 90 ? -1 : 1;
                if (cursor.x < game.Grid.GetRowStart(cursor.y)) returning = mover;
                else if (cursor.x > game.Grid.GetRowEnd(cursor.y)) escaping = mover;
            }

            // A defensive survivor cannot share the last clash cell with its occupant.
            // Roll back the still-uncommitted positional chain in that exceptional case.
            if (removed != null && removed.TryUsePerfectDefense()) return true;
            foreach (var item in occupied) item.Value.PlaceAfterCollision(item.Key);
            if (returning != null) returning.ReturnToReserve();
            if (removed != null) removed.Capture();
            if (escaping != null) game.ConfirmEscape(escaping);
            return true;
        }
    }
}
