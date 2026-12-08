using System;
using System.IO;
using System.Linq;
using Daidatsugoku;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class DesignAViewChecks
{
    private const string Session = "TOKAI2.DesignAViewChecks";
    private static int stage = -1;
    private static RenderTexture target;
    private static readonly Vector2Int[] Sizes = { new(1280, 720), new(1024, 768), new(540, 960) };

    static DesignAViewChecks()
    {
        if (SessionState.GetBool(Session, false)) EditorApplication.update += Update;
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene(DaidatsugokuSceneBuilder.ScenePath);
        SessionState.SetBool(Session, true);
        EditorApplication.update += Update;
        EditorApplication.EnterPlaymode();
    }

    private static void Update()
    {
        if (!EditorApplication.isPlaying) return;
        var game = UnityEngine.Object.FindFirstObjectByType<GameManager>();
        var cam = Camera.main;
        if (game == null || cam == null || game.Grid == null) return;
        try
        {
            if (stage < 0 && (!game.SelectStage("01") || !game.StartSelectedStage()))
                throw new InvalidOperationException("Stage 01 failed to start: " + game.StageSelectionMessage);
            if (stage < 0 && game.Phase != TurnPhase.PlayerInput)
                throw new InvalidOperationException("Normal scene did not reach player input: " + game.Message);
            if (stage == Sizes.Length)
            {
                var result = DaidatsugokuPrototypeChecks.LastReport;
                if (result.StartsWith("PASS:")) Finish(0, "PASS: 25 visible grid ray hits at each of 3 aspect ratios. " + result);
                else if (result.StartsWith("FAIL")) Finish(1, result);
                return;
            }

            if (target != null)
            {
                var size = Sizes[stage];
                var actualAspect = size.x * cam.rect.width / (size.y * cam.rect.height);
                if (Mathf.Abs(cam.aspect - actualAspect) > .001f) return; // Allow LateUpdate to refit.
                Require(!cam.orthographic && Mathf.Abs(cam.transform.eulerAngles.x - 66f) < .01f, "Expected angled perspective");
                Require(game.UsesTypedPrisoners && cam.rect == new Rect(0, 0, 1, 1),
                    "Editorial HUD should render the table across the display.");
                Require(Mathf.Abs(cam.projectionMatrix.m02 + (actualAspect >= 1.55f ? .12f : .29f)) < .001f,
                    "Leave the editorial card a clear side of the screen at every output ratio.");
                var grid = game.Grid;
                Require(grid.GetComponentsInChildren<Collider>().Where(c => c.transform.IsChildOf(
                    grid.transform.Find("GeneratedBoard/Design A - Table and Board"))).All(c => !c.enabled),
                    "Decoration blocks input");
                var physicalBoard = grid.transform.Find("GeneratedBoard/Design A - Table and Board");
                Require(physicalBoard.Find("Continuous walnut tabletop") != null &&
                    physicalBoard.Find("Original two-tone board print") != null, "Stage 01 printed table did not load");
                Physics.SyncTransforms();
                int count = 0;
                foreach (FieldCell fieldCell in grid.Field.Cells)
                {
                    var cell = new Vector2Int(fieldCell.X, fieldCell.Y);
                    var world = grid.WorldPosition(cell) + Vector3.up * .075f;
                    var point = cam.WorldToViewportPoint(world);
                    float left = actualAspect >= 1.55f ? .17f : .29f;
                    Require(point.z > 0f && point.x > left && point.x < .98f && point.y > .02f && point.y < .98f, $"Cell {cell} is offscreen at {size}");
                    Require(Physics.Raycast(cam.ViewportPointToRay(point), out RaycastHit hit, 100f)
                        && hit.collider.GetComponent<GridCell>() != null && hit.collider.name == grid.CellName(cell),
                        $"Click ray missed cell {cell} at {size}");
                    count++;
                }
                Require(count == 25 && grid.FenceCount == 5, "Baseline board or fences changed");
                if (stage == 0 && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                    Capture(cam, target);
                cam.targetTexture = null;
                UnityEngine.Object.Destroy(target);
            }

            stage++;
            if (stage == Sizes.Length)
            {
                DaidatsugokuPrototypeChecks.Run();
                return;
            }
            target = new RenderTexture(Sizes[stage].x, Sizes[stage].y, 24);
            cam.targetTexture = target;
            EditorApplication.QueuePlayerLoopUpdate();
        }
        catch (Exception exception) { Finish(1, exception.ToString()); }
    }

    private static void Capture(Camera camera, RenderTexture texture)
    {
        var request = new RenderPipeline.StandardRequest { destination = texture };
        if (RenderPipeline.SupportsRenderRequest(camera, request))
            RenderPipeline.SubmitRenderRequest(camera, request);
        else camera.Render();
        var previous = RenderTexture.active;
        RenderTexture.active = texture;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        File.WriteAllBytes("design-a-pr-board.png", image.EncodeToPNG());
        RenderTexture.active = previous;
        UnityEngine.Object.Destroy(image);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Finish(int code, string message)
    {
        SessionState.EraseBool(Session);
        EditorApplication.update -= Update;
        File.WriteAllText("design-a-pr-result.txt", message);
        EditorApplication.Exit(code);
    }
}
