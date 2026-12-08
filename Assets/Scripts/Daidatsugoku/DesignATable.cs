using System.Collections.Generic;
using UnityEngine;

namespace Daidatsugoku
{
    /// <summary>Design A scenery. None of these pieces participate in physics or input.</summary>
    internal sealed class DesignATable : MonoBehaviour
    {
        private readonly List<Material> paints = new();
        private const string Resource = "Tokai2DesignA/";
        private const float PrintedWidth = 970f, PrintedHeight = 690f;
        internal static readonly Vector2 PrintSize = new(PrintedWidth * GridManager.Spacing / 92f, PrintedHeight * GridManager.Spacing / 90f);
        internal static Texture2D Artwork(string name) => Resources.Load<Texture2D>(Resource + name);

        internal static void Build(GridManager grid, Transform generated)
        {
            var root = new GameObject("Design A - Table and Board");
            root.transform.SetParent(generated, false);
            root.AddComponent<DesignATable>().Create(grid, grid.OriginalBoardPrint);
        }

        private Material Paint(Color color, Texture2D texture = null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(shader) { color = color };
            if (texture != null) m.mainTexture = texture;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .24f);
            paints.Add(m); return m;
        }

        private GameObject Form(string name, PrimitiveType shape, Vector3 position, Vector3 scale, Material m, Quaternion rotation)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name; go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(position, rotation); go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
            var collider = go.GetComponent<Collider>();
            if (collider != null) { collider.enabled = false; Destroy(collider); }
            go.layer = LayerMask.NameToLayer("Ignore Raycast");
            return go;
        }

        private void Cube(string name, Vector3 p, Vector3 s, Material m)
            => Form(name, PrimitiveType.Cube, p, s, m, Quaternion.identity);
        private void Paper(string name, Vector3 p, float width, float height, Material m, float angle = 0)
            => Form(name, PrimitiveType.Quad, p, new Vector3(width, height, 1), m, Quaternion.Euler(90, angle, 0));

        private void Create(GridManager grid, Texture2D art)
        {
            var middle = grid.WorldPosition(new Vector2Int(0, 0));
            middle.x = grid.transform.position.x; middle.z += (grid.RowCount - 1) * .8f;
            var boardWidth = Mathf.Max(8.9f, (grid.Width + .6f) * 1.6f);
            var boardDepth = Mathf.Max(6.34f, (grid.RowCount + .5f) * 1.6f);
            // The supplied Stage 01 print uses a 92 px horizontal and ~90 px vertical
            // cell pitch in a 970×690 source. Keep tile/collider centres unchanged.
            if (art != null) { boardWidth = PrintSize.x; boardDepth = PrintSize.y; }
            var woodDark = Paint(new Color(.40f,.24f,.14f));
            var woodSurface = Paint(Artwork("Wood") ? new Color(.95f,.84f,.72f) : new Color(.63f,.43f,.27f), Artwork("Wood"));
            var edge = Paint(new Color(.43f,.29f,.18f));
            var paper = Paint(new Color(.83f,.73f,.54f));
            var border = Paint(new Color(.54f,.25f,.18f));
            var faceTexture = Artwork("CardBack");
            var face = Paint(faceTexture ? Color.white : new Color(.49f,.19f,.16f), faceTexture);
            var guardTexture = Artwork("CardFace");
            var guardFace = Paint(guardTexture ? Color.white : new Color(.17f,.37f,.26f), guardTexture);
            float tableWidth = boardWidth + 7.9f, tableDepth = boardDepth + 4.6f;
            Cube("Solid wood table top", middle + new Vector3(0,-.50f,0), new Vector3(tableWidth,.35f,tableDepth), woodDark);
            Paper("Wood grain - table surface", middle + new Vector3(0,-.322f,0), tableWidth, tableDepth, woodSurface);
            Cube("Printed board - chipboard edge", middle + new Vector3(0,-.197f,0), new Vector3(boardWidth,.24f,boardDepth), edge);
            Paper("Printed board - paper stock", middle + new Vector3(0,-.073f,.16f), boardWidth, boardDepth, art ? Paint(Color.white,art) : paper);
            if (!art)
            {
                Cube("Printed upper border", middle + new Vector3(0,-.057f,boardDepth/2-.22f), new Vector3(boardWidth-.38f,.02f,.03f), border);
                Cube("Printed lower border", middle + new Vector3(0,-.057f,-boardDepth/2+.22f), new Vector3(boardWidth-.38f,.02f,.03f), border);
            }
            var stack = middle + new Vector3(-boardWidth*.5f + 1.0f, -.25f, -boardDepth*.5f - .83f);
            for (int i=0; i<5; i++)
                Form("Skill deck - paper layer "+i, PrimitiveType.Cube, stack + new Vector3(i*.024f,i*.021f,0), new Vector3(1.04f,.022f,1.42f), i%2==0 ? paper : edge, Quaternion.Euler(0,-11,0));
            Paper("Skill deck - printed card back", stack + Vector3.up*.102f, 1.04f, 1.42f, face, -11);
            var guardCard = stack + new Vector3(1.26f,0,-.05f);
            Form("Guard deck - paper", PrimitiveType.Cube, guardCard, new Vector3(1.02f,.045f,1.42f), paper, Quaternion.Euler(0,7,0));
            Paper("Guard deck - print", guardCard + Vector3.up*.026f, 1.02f, 1.42f, guardFace, 7);
        }

        private void OnDestroy()
        {
            foreach (var material in paints) if (material != null) Destroy(material);
        }
    }
}