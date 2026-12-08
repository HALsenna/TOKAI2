using System.Collections.Generic;
using UnityEngine;

namespace Daidatsugoku
{
    /// <summary>Design A scenery. None of these pieces participate in physics or input.</summary>
    internal sealed class DesignATable : MonoBehaviour
    {
        private readonly List<Material> paints = new();
        private readonly List<Texture2D> prints = new();

        internal static void Build(GridManager grid, Transform generated, bool printed)
        {
            var root = new GameObject("Design A - Table and Board");
            root.transform.SetParent(generated, false);
            root.AddComponent<DesignATable>().Create(grid, printed);
        }

        private Material Paint(Color color, Shader shader, Texture2D print = null)
        {
            var m = new Material(shader) { color = color };
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .24f);
            if (print != null) m.mainTexture = print;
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

        private void Create(GridManager grid, bool printed)
        {
            var middle = grid.transform.position + Vector3.forward * (grid.RowCount - 1) * GridManager.Spacing * .5f;
            var boardWidth = (grid.Width + .6f) * GridManager.Spacing;
            var boardDepth = (grid.RowCount + .5f) * GridManager.Spacing;
            var shader = grid.GetMaterial(Color.white).shader;
            if (printed)
            {
                CreatePrintedTable(middle, boardWidth, boardDepth, shader);
                return;
            }
            var woodDark = Paint(new Color(.40f,.24f,.14f), shader);
            var woodSurface = Paint(new Color(.63f,.43f,.27f), shader);
            var edge = Paint(new Color(.43f,.29f,.18f), shader);
            var paper = Paint(new Color(.83f,.73f,.54f), shader);
            var border = Paint(new Color(.54f,.25f,.18f), shader);
            var face = Paint(new Color(.49f,.19f,.16f), shader);
            var guardFace = Paint(new Color(.17f,.37f,.26f), shader);
            float tableWidth = boardWidth + 7.9f, tableDepth = boardDepth + 4.6f;
            Cube("Solid wood table top", middle + new Vector3(0,-.50f,0), new Vector3(tableWidth,.35f,tableDepth), woodDark);
            Paper("Wood tabletop", middle + new Vector3(0,-.322f,0), tableWidth, tableDepth, woodSurface);
            Cube("Board - chipboard edge", middle + new Vector3(0,-.197f,0), new Vector3(boardWidth,.24f,boardDepth), edge);
            Paper("Board - paper stock", middle + new Vector3(0,-.073f,0), boardWidth, boardDepth, paper);
            Cube("Upper board border", middle + new Vector3(0,-.057f,boardDepth/2-.14f), new Vector3(boardWidth-.24f,.02f,.03f), border);
            Cube("Lower board border", middle + new Vector3(0,-.057f,-boardDepth/2+.14f), new Vector3(boardWidth-.24f,.02f,.03f), border);

            var stack = middle + new Vector3(-boardWidth*.5f + 1.0f, -.25f, -boardDepth*.5f - .83f);
            for (int i=0; i<5; i++)
                Form("Skill deck - paper layer "+i, PrimitiveType.Cube, stack + new Vector3(i*.024f,i*.021f,0), new Vector3(1.04f,.022f,1.42f), i%2==0 ? paper : edge, Quaternion.Euler(0,-11,0));
            Paper("Skill deck - printed card back", stack + Vector3.up*.102f, 1.04f, 1.42f, face, -11);
            var guardCard = stack + new Vector3(1.26f,0,-.05f);
            Form("Guard deck - paper", PrimitiveType.Cube, guardCard, new Vector3(1.02f,.045f,1.42f), paper, Quaternion.Euler(0,7,0));
            Paper("Guard deck - print", guardCard + Vector3.up*.026f, 1.02f, 1.42f, guardFace, 7);
        }

        private void CreatePrintedTable(Vector3 middle, float width, float depth, Shader shader)
        {
            width += 3.2f;
            depth += .70f;
            Color ink = new(.15f,.22f,.36f), ivory = new(.97f,.92f,.78f);
            var wood = Paint(Color.white, shader, WoodPrint());
            var cutEdge = Paint(new Color(.28f,.16f,.085f), shader);
            var stock = Paint(ivory, shader);
            var navy = Paint(ink, shader);
            var rose = Paint(new Color(.74f,.32f,.35f), shader);
            var mint = Paint(new Color(.32f,.54f,.43f), shader);
            var top = Paint(Color.white, shader, BoardPrint());
            // The wood extends beyond the complete camera frustum, including the former UI sidebar.
            Paper("Continuous walnut tabletop", middle + Vector3.down * .32f, 48f, 48f, wood);
            Cube("Board cut edge", middle + Vector3.down * .195f, new Vector3(width,.24f,depth), cutEdge);
            Paper("Original two-tone board print", middle + Vector3.down * .071f, width, depth, top);

            var deck = middle + new Vector3(width * .5f + .84f,-.28f,-depth * .25f);
            Deck("Draw pile", deck, 7f, navy, stock);
            Deck("Guard pile", middle + new Vector3(-.10f,-.28f,-depth * .5f - .89f), -9f, mint, stock);
            Deck("Discard pile", middle + new Vector3(1.15f,-.28f,-depth * .5f - 1.02f), 9f, rose, stock);
            // Decorative wooden components use a different shape from both the HUD score and play pieces.
            MarkerGroup(middle + new Vector3(-width * .5f - .62f,-.263f,depth * .13f), navy, rose);
            MarkerGroup(middle + new Vector3(width * .5f + .73f,-.263f,depth * .19f), mint, navy);
            MarkerGroup(middle + new Vector3(-2.1f,-.263f,-depth * .5f - .87f), rose, navy);
        }

        private void Deck(string name, Vector3 p, float angle, Material print, Material stock)
        {
            var rotation = Quaternion.Euler(0, angle, 0);
            for (int i = 0; i < 5; i++)
                Form(name + " stock", PrimitiveType.Cube, p + new Vector3(i * .012f,i * .022f,0),
                    new Vector3(1.08f,.022f,1.50f), stock, rotation);
            Vector3 top = p + new Vector3(.048f,.101f,0);
            Paper(name + " ink", top, .99f, 1.40f, print, angle);
            Paper(name + " ivory inset", top + Vector3.up * .003f, .84f, 1.25f, stock, angle);
            Paper(name + " printed emblem", top + Vector3.up * .006f, .26f, .26f, print, angle + 45);
        }

        private void MarkerGroup(Vector3 p, Material accent, Material second)
        {
            for (int i = 0; i < 3; i++)
                Form("Wooden component", PrimitiveType.Cylinder, p + Vector3.right * (.27f * i),
                    new Vector3(.22f,.057f,.22f), i == 0 ? accent : second, Quaternion.identity);
        }

        private Texture2D Print(string name, int w, int h, Color32[] pixels)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = name, filterMode = FilterMode.Trilinear, anisoLevel = 4,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            prints.Add(texture);
            return texture;
        }

        private Texture2D WoodPrint()
        {
            const int w = 512, h = 512;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float grain = Mathf.PerlinNoise(x * .017f, y * .67f) - .5f;
                float body = Mathf.PerlinNoise(x * .009f, y * .055f) - .5f;
                float seam = y % 39 == 0 ? -.022f : 0;
                float tone = grain * .095f + body * .07f + seam;
                pixels[y * w + x] = new Color(.55f + tone,.34f + tone,.21f + tone);
            }
            return Print("Procedural walnut", w, h, pixels);
        }

        private Texture2D BoardPrint()
        {
            const int w = 768, h = 512;
            var pixels = new Color32[w * h];
            Color navy = new(.22f,.29f,.44f), straw = new(.90f,.83f,.53f);
            Color32 coral = new Color(.79f,.42f,.45f), blue = new Color(.34f,.46f,.58f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // The paper boundary and contour lines follow an original, slightly imperfect print.
                float sweep = Mathf.Sin(y * .015f) * 8f;
                Color tone = x < w * .47f + sweep ? navy : straw;
                float trail = 574f + 88f * Mathf.Sin(y * .013f + .5f);
                if (Mathf.Abs(x - trail) < 8f) tone = new Color(.97f,.91f,.66f);
                bool border = x < 6 || x >= w - 6 || y < 6 || y >= h - 6;
                float mottling = (Mathf.PerlinNoise(x * .12f,y * .16f) - .5f) * .052f;
                pixels[y * w + x] = border ? (Color32)new Color(.49f,.33f,.28f)
                    : (Color32)(tone + new Color(mottling,mottling,mottling,0));
            }
            void Dot(int x, int y, Color32 color)
            {
                if (x >= 7 && x < w - 7 && y >= 7 && y < h - 7) pixels[y * w + x] = color;
            }
            void Stroke(Vector2Int from, Vector2Int to, Color32 color, int radius = 1)
            {
                int steps = Mathf.Max(1, Mathf.Max(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y)));
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    int x = Mathf.RoundToInt(Mathf.Lerp(from.x, to.x, t));
                    int y = Mathf.RoundToInt(Mathf.Lerp(from.y, to.y, t));
                    for (int a = -radius; a <= radius; a++)
                    for (int b = -radius; b <= radius; b++)
                        if (a * a + b * b <= radius * radius + 1) Dot(x + a,y + b,color);
                }
            }
            for (int y = 38; y < h - 22; y += 52)
            for (int x = 22; x < 365; x += 65)
            {
                if (y > 331 && x < 285) continue;
                // Coral barred windows on deep blue; the playable tiles naturally hide the middle.
                for (int bar = 0; bar < 6; bar++)
                    Stroke(new Vector2Int(x + 6 * bar, y), new Vector2Int(x + 6 * bar + 4,y + 22), coral, 2);
                Stroke(new Vector2Int(x,y), new Vector2Int(x + 34,y), coral);
            }
            foreach (var center in new[] { new Vector2Int(597, 441), new Vector2Int(685, 313),
                         new Vector2Int(718, 113), new Vector2Int(592, 55), new Vector2Int(715, 47) })
            {
                int x = center.x, y = center.y;
                Stroke(new Vector2Int(x - 25,y), new Vector2Int(x - 3,y + 32), blue);
                Stroke(new Vector2Int(x - 3,y + 32), new Vector2Int(x + 9,y + 16), blue);
                Stroke(new Vector2Int(x + 9,y + 16), new Vector2Int(x + 17,y + 26), blue);
                Stroke(new Vector2Int(x + 17,y + 26), new Vector2Int(x + 32,y), blue);
                Stroke(new Vector2Int(x - 10,y + 22), new Vector2Int(x - 2,y + 18), blue);
                Stroke(new Vector2Int(x - 2,y + 18), new Vector2Int(x + 3,y + 22), blue);
            }
            foreach (var tree in new[] { new Vector2Int(718, 409), new Vector2Int(682, 400),
                         new Vector2Int(481, 449), new Vector2Int(716, 230), new Vector2Int(653, 175),
                         new Vector2Int(646, 75), new Vector2Int(514, 68) })
            {
                int x = tree.x, y = tree.y;
                Stroke(new Vector2Int(x,y - 3),new Vector2Int(x,y + 29),blue);
                for (int tier = 0; tier < 3; tier++)
                {
                    int foot = y + tier * 6, spread = 10 - tier * 2;
                    Stroke(new Vector2Int(x - spread,foot),new Vector2Int(x,foot + 13),blue);
                    Stroke(new Vector2Int(x,foot + 13),new Vector2Int(x + spread,foot),blue);
                }
            }
            var sun = new Vector2(712,459);
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI / 12f, b = (i + 1) * Mathf.PI / 12f;
                var dir = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                Stroke(Vector2Int.RoundToInt(sun + dir * 16),Vector2Int.RoundToInt(sun +
                    new Vector2(Mathf.Cos(b),Mathf.Sin(b)) * 16),blue);
                if (i % 3 == 0)
                    Stroke(Vector2Int.RoundToInt(sun + dir * 22), Vector2Int.RoundToInt(sun + dir * 29),blue);
            }
            return Print("Original cellblock and hillside board ink", w, h, pixels);
        }
        private void OnDestroy()
        {
            foreach (var material in paints) if (material != null) Destroy(material);
            foreach (var texture in prints) if (texture != null) Destroy(texture);
        }
    }
}