using System.Collections.Generic;
using UnityEngine;

namespace Daidatsugoku
{
    /// <summary>Design A scenery. None of these pieces participate in physics or input.</summary>
    internal sealed class DesignATable : MonoBehaviour
    {
        private readonly List<Material> paints = new();

        internal static void Build(GridManager grid, Transform generated)
        {
            var root = new GameObject("Design A - Table and Board");
            root.transform.SetParent(generated, false);
            root.AddComponent<DesignATable>().Create(grid);
        }

        private Material Paint(Color color, Shader shader)
        {
            var m = new Material(shader) { color = color };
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

        private void Create(GridManager grid)
        {
            var middle = grid.transform.position + Vector3.forward * (GridManager.RowCount - 1) * GridManager.Spacing * .5f;
            var boardWidth = (GridManager.Width + .6f) * GridManager.Spacing;
            var boardDepth = (GridManager.RowCount + .5f) * GridManager.Spacing;
            var shader = grid.GetMaterial(Color.white).shader;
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

        private void OnDestroy()
        {
            foreach (var material in paints) if (material != null) Destroy(material);
        }
    }
}