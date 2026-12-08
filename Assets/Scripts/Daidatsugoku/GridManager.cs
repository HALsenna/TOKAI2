using System;
using System.Collections.Generic;
using UnityEngine;

namespace Daidatsugoku
{
    public sealed class GridManager : MonoBehaviour
    {
        [SerializeField] private Shader boardShader;
        internal const float Spacing = 1.6f;
        private const float CardPieceHeight = .13f, SpherePieceHeight = .4f;
        private readonly Dictionary<FenceBoundary, GameObject> fences = new();
        private readonly Dictionary<Color, Material> materials = new();
        private Transform generated;
        private Transform guardPost;
        private TextMesh guardPostLabel;
        private GameManager game;
        private Font boardFont;
        [SerializeField] private Camera boardCamera;
        private Vector2Int fittedOutput;

        public FieldStage Field { get; private set; }
        public int Width => Field?.Width ?? 0;
        public int RowCount => Field?.Height ?? 0;

        public void SetStage(FieldStage stage) => Field = stage ?? throw new ArgumentNullException(nameof(stage));
        public int GetRowLength(int y) => Field != null && Field.TryGetRow(y, out FieldRow row) ? row.EndX - row.StartX + 1 : 0;
        public int GetRowStart(int y) => Field != null && Field.TryGetRow(y, out FieldRow row) ? row.StartX : -1;
        public int GetRowEnd(int y) => Field != null && Field.TryGetRow(y, out FieldRow row) ? row.EndX : -1;
        public bool IsInside(Vector2Int c) => Field != null && Field.IsInside(new FieldCell(c.x, c.y));
        public bool IsStartCell(Vector2Int c) => Field != null && Field.IsStart(new FieldCell(c.x, c.y));
        public bool IsExitCell(Vector2Int c) => Field != null && Field.IsExit(new FieldCell(c.x, c.y));
        // Prisoner and field coordinates are now the same bottom-left global XY.
        public int GlobalColumn(Vector2Int c) => c.x;
        public VisionCell ToVisionCell(Vector2Int c) => new(RowCount - 1 - c.y, c.x);
        public bool TryGetVisionCell(int column, int topRow, out Vector2Int cell) => TryGetCell(column, RowCount - 1 - topRow, out cell);

        public Prisoner OccupantAt(Vector2Int cell, Prisoner excluding = null)
        {
            if (game == null || !IsInside(cell)) return null;
            foreach (Prisoner prisoner in game.Prisoners)
                if (prisoner != excluding && prisoner.IsOnBoard && prisoner.Cell == cell) return prisoner;
            return null;
        }
        public bool CanPlacePrisoner(Vector2Int cell) => IsStartCell(cell) && OccupantAt(cell) == null;
        public bool CanMove(Vector2Int from, Vector2Int to)
        {
            if (!IsInside(from) || !IsInside(to)) return false;
            if (from.y == to.y) return to.x == from.x + 1;
            return Mathf.Abs(to.y - from.y) == 1 && from.x == to.x;
        }
        public string CellName(Vector2Int c) => $"({c.x},{c.y})";
        public Vector3 WorldPosition(Vector2Int c) => transform.position + new Vector3((c.x - (Width - 1) * .5f) * Spacing, 0, c.y * Spacing);
        public FenceBoundary BoundaryOf(Vector2Int cell, CellEdge edge)
        {
            return edge switch
            {
                CellEdge.North => new FenceBoundary(cell.x, cell.y),
                CellEdge.South => new FenceBoundary(cell.x, cell.y - 1),
                CellEdge.West => new FenceBoundary(cell.x, cell.y, true),
                _ => new FenceBoundary(cell.x + 1, cell.y, true)
            };
        }
        public bool TryGetCell(int column, int y, out Vector2Int cell)
        {
            cell = new Vector2Int(column, y);
            return IsInside(cell);
        }
        // A live fence key identifies its cell's upper edge, never a side edge.
        public bool IsValidBoundary(FenceBoundary b) => !b.Vertical && IsInside(new Vector2Int(b.Column, b.Line));
        public bool IsFenceForbidden(Vector2Int cell) => Field != null && Contains(Field.FenceForbiddenCells, new FieldCell(cell.x, cell.y));
        public bool HasFence(FenceBoundary b) => fences.ContainsKey(b);
        // Convenience overload: the north boundary of a cell (not cell occupancy).
        public bool HasFence(Vector2Int cell) => IsInside(cell) && HasFence(BoundaryOf(cell, CellEdge.North));
        public bool IsProtected(Vector2Int cell)
        {
            if (!IsInside(cell)) return false;
            // Compatibility-only TOP shielding query. Actual discovery uses
            // SYS-VISION's cone-first calculation with ToVisionCell coordinates.
            for (int y = cell.y; y < RowCount; y++)
                if (HasFence(new FenceBoundary(cell.x, y))) return true;
            return false;
        }
        public FenceBoundary BoundaryAtPoint(Vector2Int cell, Vector3 point)
        {
            // The field specification binds a fence to the clicked cell's top.
            return BoundaryOf(cell, CellEdge.North);
        }
        public int FenceCount => fences.Count;

        // Vision's rows count down from TOP; stage coordinates count up from Y=0.
        public IReadOnlyCollection<VisionCell> GetVisionFrontFences()
        {
            var result = new List<VisionCell>();
            foreach (FenceBoundary boundary in fences.Keys)
                if (!boundary.Vertical && TryGetCell(boundary.Column, boundary.Line, out _))
                    result.Add(new VisionCell(RowCount - 1 - boundary.Line, boundary.Column));
            return result.AsReadOnly();
        }

        public Vector3 GuardWorldPosition(int column, GuardSide side)
        {
            if (column < 0 || column >= Width) throw new System.ArgumentOutOfRangeException(nameof(column));
            if (side != GuardSide.Top && side != GuardSide.Bottom) throw new System.ArgumentOutOfRangeException(nameof(side));
            return transform.position + new Vector3((column - (Width - 1) * .5f) * Spacing, 0, side == GuardSide.Top ? RowCount * Spacing : -Spacing);
        }

        public void UpdateGuardPosition(int column, GuardSide side)
        {
            if (guardPost == null || guardPostLabel == null) return;
            Vector3 position = GuardWorldPosition(column, side);
            guardPost.position = position;
            guardPostLabel.transform.position = position + Vector3.up * .09f;
            guardPostLabel.text = $"看守 {side.ToString().ToUpperInvariant()}\n列 {column}";
            guardPost.gameObject.SetActive(true); guardPostLabel.gameObject.SetActive(true);
        }

        public void HideGuardPosition()
        {
            if (guardPost != null) guardPost.gameObject.SetActive(false);
            if (guardPostLabel != null) guardPostLabel.gameObject.SetActive(false);
        }

        public Material GetMaterial(Color color)
        {
            if (!materials.TryGetValue(color, out Material material))
            {
                Shader shader = boardShader != null ? boardShader : Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                material = new Material(shader) { color = color };
                materials.Add(color, material);
            }
            return material;
        }

        public void Build(GameManager manager)
        {
            if (manager == null) throw new ArgumentNullException(nameof(manager));
            if (!FieldStageValidator.TryValidateForPlay(Field, out string reason))
                throw new InvalidOperationException(reason);
            game = manager;
            if (generated != null) { generated.gameObject.SetActive(false); Destroy(generated.gameObject); }
            guardPost = null; guardPostLabel = null;
            fences.Clear();
            generated = new GameObject("GeneratedBoard").transform;
            generated.SetParent(transform, false);
            bool printed = manager.UsesTypedPrisoners;
            DesignATable.Build(this, generated, printed);
            if (printed)
            {
                var corner = WorldPosition(new Vector2Int(0, RowCount - 1)) + new Vector3(-.25f,-.063f,.32f);
                var title = Label("大脱獄", corner);
                title.fontStyle = FontStyle.Bold;
                title.characterSize = .33f;
                title.color = new Color(.99f,.91f,.73f);
                var edition = Label("STAGE 01", corner + Vector3.back * .75f);
                edition.fontStyle = FontStyle.Bold;
                edition.characterSize = .118f;
                edition.color = new Color(.94f,.61f,.60f);
            }
            foreach (FieldCell fieldCell in Field.Cells)
            {
                Vector2Int cell = new(fieldCell.X, fieldCell.Y);
                Color color = IsStartCell(cell) ? new Color(.18f, .44f, .28f) : new Color(.34f, .36f, .38f);
                if (printed)
                    color = IsStartCell(cell) ? new Color(.77f,.84f,.63f)
                        : (cell.x + cell.y) % 2 == 0 ? new Color(.93f,.90f,.80f) : new Color(.88f,.86f,.76f);
                GameObject tile = Primitive(PrimitiveType.Cube, CellName(cell), WorldPosition(cell), new Vector3(1.45f, .15f, 1.45f), color);
                tile.AddComponent<GridCell>().Initialize(game, cell);
                if (printed)
                {
                    // The top face is the click surface; the printed strokes stay out of the input path.
                    if (IsStartCell(cell))
                    {
                        var start = Label($"{(char)('A' + RowCount - 1 - cell.y)}  START",
                            WorldPosition(cell) + new Vector3(0, .082f, -.24f));
                        start.fontStyle = FontStyle.Bold;
                        start.characterSize = .078f;
                        start.color = new Color(.12f,.19f,.27f);
                    }
                }
                else
                {
                    DrawCellFrame(cell);
                    Label(CellName(cell), WorldPosition(cell) + new Vector3(-.5f, .09f, -.5f));
                    if (IsStartCell(cell)) Label("START", WorldPosition(cell) + new Vector3(0, .09f, .15f));
                }
            }
            foreach (FieldCell exit in Field.ExitCells)
            {
                Vector3 edge = WorldPosition(new Vector2Int(exit.X, exit.Y)) + new Vector3(.8f, .1f, 0);
                if (printed)
                {
                    var arrow = Label("→", edge + new Vector3(.29f, .0f, 0));
                    arrow.color = new Color(.13f,.23f,.37f);
                    arrow.characterSize = .23f;
                    arrow.fontStyle = FontStyle.Bold;
                    continue;
                }
                GameObject goal = Primitive(PrimitiveType.Cube, $"EscapeGoal_{exit.Y}", edge, new Vector3(.1f, .1f, 1.45f), new Color(.35f, .66f, .49f));
                goal.GetComponent<Collider>().enabled = false;
            }
            guardPost = Primitive(PrimitiveType.Cube, "GuardPost", transform.position, new Vector3(1.45f, .15f, 1.45f), printed ? new Color(.84f,.69f,.43f) : new Color(.17f,.2f,.27f)).transform;
            guardPost.GetComponent<Collider>().enabled = false;
            guardPostLabel = Label("看守", transform.position);
            if (printed) guardPostLabel.color = new Color(.13f,.19f,.28f);
            // Do not show an invented initial position while field data is absent.
            guardPost.gameObject.SetActive(false); guardPostLabel.gameObject.SetActive(false);
            foreach (FieldCell cell in Field.InitialFences)
                if (!PlaceFence(new Vector2Int(cell.X, cell.Y)))
                    throw new InvalidOperationException($"検証済みの初期柵を配置できませんでした：({cell.X},{cell.Y})");
            if (boardCamera == null) boardCamera = Camera.main;
            FitCamera();
        }

        public Prisoner CreatePrisoner(int owner, Vector2Int cell, Color color, PrisonerKind kind = PrisonerKind.Generic)
        {
            bool paper = game.UsesTypedPrisoners;
            Vector3 position = WorldPosition(cell) + Vector3.up * (paper ? CardPieceHeight : SpherePieceHeight);
            GameObject piece = paper
                ? Primitive(PrimitiveType.Cube, "Prisoner", position, new Vector3(.73f,.085f,.93f), color)
                : Primitive(PrimitiveType.Sphere, "Prisoner", position, Vector3.one * .35f, color);
            if (paper)
            {
                // The art moves with the same piece root and keeps its single input collider.
                AddPiecePrint(piece.transform, "Ivory card stock", position + Vector3.up * .045f,
                    new Vector3(.63f,.012f,.82f), new Color(.98f,.94f,.82f));
                AddPiecePrint(piece.transform, "Owner color header", position + new Vector3(0,.054f,.313f),
                    new Vector3(.60f,.012f,.16f), color);
                var player = Label($"P{owner + 1}", position + new Vector3(0,.063f,.313f));
                player.characterSize = .064f;
                player.fontStyle = FontStyle.Bold;
                player.color = new Color(.11f,.16f,.23f);
                player.transform.SetParent(piece.transform, true);
            }
            Prisoner prisoner = piece.AddComponent<Prisoner>();
            if (kind != PrisonerKind.Generic)
            {
                string glyph = kind switch
                {
                    PrisonerKind.Great => "偉",
                    PrisonerKind.Fast => "俊",
                    PrisonerKind.Eccentric => "偏",
                    PrisonerKind.Talented => "有",
                    PrisonerKind.Perfect => "完",
                    _ => "粗"
                };
                var mark = Label(glyph, piece.transform.position + Vector3.up * (paper ? .062f : .191f));
                mark.fontStyle = FontStyle.Bold;
                mark.characterSize = paper ? .165f : .21f;
                mark.color = new Color(.06f, .075f, .1f);
                mark.transform.SetParent(piece.transform, true);
                mark.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            }
            prisoner.Initialize(game, owner, cell, color, kind: kind);
            return prisoner;
        }

        private void AddPiecePrint(Transform parent, string title, Vector3 position, Vector3 size, Color color)
        {
            var print = Primitive(PrimitiveType.Cube, title, position, size, color);
            print.GetComponent<Collider>().enabled = false;
            Destroy(print.GetComponent<Collider>());
            print.transform.SetParent(parent, true);
        }

        public bool PlaceFence(Vector2Int cell) => IsInside(cell) && PlaceFence(BoundaryOf(cell, CellEdge.North));
        public bool PlaceFence(FenceBoundary boundary)
        {
            Vector2Int cell = new(boundary.Column, boundary.Line);
            if (!IsValidBoundary(boundary) || IsFenceForbidden(cell) || HasFence(boundary)) return false;
            Vector3 position = WorldPosition(cell) + new Vector3(0, .3f, Spacing / 2);
            GameObject fence = Primitive(PrimitiveType.Cube, $"Fence_{boundary}", position, new Vector3(1.45f, .45f, .12f), game.UsesTypedPrisoners ? new Color(.81f,.34f,.33f) : new Color(.58f,.33f,.14f));
            fence.AddComponent<FenceClick>().Initialize(game, boundary);
            fences.Add(boundary, fence);
            return true;
        }

        public bool RemoveFence(Vector2Int cell) => IsInside(cell) && RemoveFence(BoundaryOf(cell, CellEdge.North));
        public bool RemoveFence(FenceBoundary boundary)
        {
            if (!fences.TryGetValue(boundary, out GameObject fence)) return false;
            fences.Remove(boundary); fence.SetActive(false); Destroy(fence); return true;
        }

        public void RefreshPiecePositions(IReadOnlyList<Prisoner> prisoners)
        {
            if (prisoners == null) throw new ArgumentNullException(nameof(prisoners));
            var occupied = new HashSet<Vector2Int>();
            foreach (Prisoner p in prisoners)
            {
                if (!p.IsOnBoard) continue;
                if (!IsInside(p.Cell)) throw new InvalidOperationException($"囚人が存在しないマスに配置されています：{CellName(p.Cell)}");
                if (!occupied.Add(p.Cell)) throw new InvalidOperationException($"1マスに複数の囚人が存在します：{CellName(p.Cell)}");
            }
            foreach (Prisoner p in prisoners)
                if (p.IsOnBoard) p.transform.position = WorldPosition(p.Cell) + Vector3.up * (game.UsesTypedPrisoners ? CardPieceHeight : SpherePieceHeight);
        }

        private void FitCamera()
        {
            if (boardCamera == null || Field == null) return;
            const float pitch = 66f;
            const float verticalFov = 36f;
            boardCamera.clearFlags = CameraClearFlags.SolidColor;
            boardCamera.backgroundColor = new Color(.17f, .12f, .095f);
            boardCamera.orthographic = false;
            boardCamera.usePhysicalProperties = false;
            boardCamera.fieldOfView = verticalFov;
            Vector2Int output = CameraOutputSize();
            bool editorial = game != null && game.UsesTypedPrisoners;
            float fullAspect = output.x / (float)output.y;
            // A centered landscape board with room for the editorial card at lower left.
            // Retain more left-hand space on narrow screens and the old viewport on other stages.
            float seatLeft = editorial && fullAspect >= 1.55f ? .12f : .29f;
            float seatWidth = 1f - seatLeft;
            float aspect = fullAspect * seatWidth;
            boardCamera.rect = editorial ? new Rect(0, 0, 1, 1) : new Rect(seatLeft, 0, seatWidth, 1);
            boardCamera.aspect = editorial ? fullAspect : aspect;
            boardCamera.ResetProjectionMatrix();
            if (editorial)
            {
                Matrix4x4 projection = boardCamera.projectionMatrix;
                projection.m02 -= seatLeft;
                boardCamera.projectionMatrix = projection;
            }
            Quaternion seat = Quaternion.Euler(pitch, 0f, 0f);
            Vector3 forward = seat * Vector3.forward, up = seat * Vector3.up;
            Vector3 center = transform.position + Vector3.forward * (RowCount - 1) * Spacing * .5f;
            Vector3 aim = center + Vector3.back * .50f;
            float verticalTangent = Mathf.Tan(verticalFov * .5f * Mathf.Deg2Rad);
            float distance = 0f;

            // Pull back only as far as this seat view needs. In camera space every point
            // must satisfy |x| <= z*tanHalfH and |y| <= z*tanHalfV, minus HUD-safe margins.
            void Include(Vector3 point, float horizontalMargin, float lowerMargin, float upperMargin)
            {
                Vector3 relative = point - aim;
                float depth = Vector3.Dot(relative, forward);
                float height = Vector3.Dot(relative, up);
                float safeX = 1f - 2f * horizontalMargin;
                float safeY = 1f - 2f * (height < 0f ? lowerMargin : upperMargin);
                distance = Mathf.Max(distance, Mathf.Abs(relative.x) / (aspect * verticalTangent * safeX) - depth,
                    Mathf.Abs(height) / (verticalTangent * safeY) - depth,
                    boardCamera.nearClipPlane + .25f - depth);
            }

            void IncludeSquare(Vector3 point)
            {
                for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 corner = point + new Vector3(.81f * x, 0f, .81f * z);
                    Include(corner, .08f, .14f, .15f);
                    Include(corner + Vector3.up * .54f, .08f, .14f, .15f);
                }
            }

            foreach (FieldCell cell in Field.Cells)
                IncludeSquare(WorldPosition(new Vector2Int(cell.X, cell.Y)));
            IncludeSquare(GuardWorldPosition(Field.GuardColumn, GuardSide.Top));
            IncludeSquare(GuardWorldPosition(Field.GuardColumn, GuardSide.Bottom));

            // Preserve the original safe board area even when the left side is also rendered.
            if (aspect >= 1f)
            {
                float halfWidth = (Width + .6f) * Spacing * .5f;
                float halfDepth = (RowCount + .5f) * Spacing * .5f;
                for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Include(center + new Vector3(halfWidth * x, -.073f, halfDepth * z), .035f, .055f, .075f);
            }

            boardCamera.transform.SetPositionAndRotation(aim - forward * distance, seat);
            fittedOutput = output;
        }

        private Vector2Int CameraOutputSize()
        {
            RenderTexture target = boardCamera.targetTexture;
            return target != null ? new Vector2Int(Mathf.Max(1, target.width), Mathf.Max(1, target.height))
                : new Vector2Int(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
        }

        private void LateUpdate()
        {
            if (generated == null || boardCamera == null) return;
            Vector2Int output = CameraOutputSize();
            if (output != fittedOutput) FitCamera();
        }

        private static bool Contains(IReadOnlyCollection<FieldCell> cells, FieldCell value)
        {
            foreach (FieldCell cell in cells) if (cell.Equals(value)) return true;
            return false;
        }

        private void DrawCellFrame(Vector2Int cell)
        {
            Vector3 center = WorldPosition(cell) + Vector3.up * .085f;
            Color color = new(.12f, .14f, .16f);
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject horizontal = Primitive(PrimitiveType.Cube, $"CellFrame_{cell.x}_{cell.y}_H{side}",
                    center + Vector3.forward * (.70f * side), new Vector3(1.45f, .01f, .035f), color);
                GameObject vertical = Primitive(PrimitiveType.Cube, $"CellFrame_{cell.x}_{cell.y}_V{side}",
                    center + Vector3.right * (.70f * side), new Vector3(.035f, .01f, 1.45f), color);
                horizontal.GetComponent<Collider>().enabled = false;
                vertical.GetComponent<Collider>().enabled = false;
            }
        }

        private GameObject Primitive(PrimitiveType type, string title, Vector3 position, Vector3 scale, Color color)
        {
            GameObject obj = GameObject.CreatePrimitive(type);
            obj.name = title; obj.transform.SetParent(generated, false);
            obj.transform.position = position; obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = GetMaterial(color);
            return obj;
        }

        private TextMesh Label(string text, Vector3 position)
        {
            GameObject obj = new("Label_" + text);
            obj.transform.SetParent(generated, false);
            obj.transform.position = position; obj.transform.rotation = Quaternion.Euler(90, 0, 0);
            TextMesh label = obj.AddComponent<TextMesh>();
            if (boardFont == null) boardFont = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Arial" }, 40);
            label.font = boardFont;
            label.GetComponent<MeshRenderer>().sharedMaterial = boardFont.material;
            label.text = text; label.characterSize = .1f; label.fontSize = 40; label.color = new Color(.79f, .83f, .80f);
            label.anchor = TextAnchor.MiddleCenter;
            return label;
        }

        private void OnDestroy()
        {
            foreach (Material material in materials.Values) if (material != null) Destroy(material);
            if (boardFont != null) Destroy(boardFont);
        }
    }
}
