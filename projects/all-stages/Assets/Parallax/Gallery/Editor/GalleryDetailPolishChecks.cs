using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using ShadeLink.Gallery;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadeLink.Editor
{
    // Loads the generated scene into an isolated batch editor, installs the real
    // runtime extension in memory and discards it. No SaveScene/SaveAssets,
    // Play Mode, camera rendering, capture, input or physics simulation.
    public static class GalleryDetailPolishChecks
    {
        const string ScenePath = "Assets/Parallax/Gallery/Scenes/Gallery.unity";
        const string RightWallName = "Concept museum right window wall";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        [Serializable] sealed class LabelMetric
        {
            public string caption, font, owner;
            public float width, height, availableWidth, availableHeight;
        }
        [Serializable] sealed class Report
        {
            public bool passed, sceneBytesPreserved;
            public int artworkCount, inscriptionCount, wallMeshCount, wallSamples, apertureSamples, captures;
            public string scope = "Prepared-scene Editor content, real TextMesh bounds and runtime-style insertion geometry. No graphics/capture; static batching flags are checked here, native-player batching/pixels remain a separate verification.";
            public string failure, sceneSHA256Before, sceneSHA256After;
            public List<string> passedChecks = new List<string>();
            public List<string> failedChecks = new List<string>();
            public List<LabelMetric> labels = new List<LabelMetric>();
            [NonSerialized] public readonly List<GalleryLabel> manuallyStartedLabels = new List<GalleryLabel>();
        }
        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        static void Check(Report report, string name, Action action)
        {
            try { action(); report.passedChecks.Add(name); Debug.Log("PASS " + name); }
            catch (Exception error) { report.failedChecks.Add(name + " — " + error.Message); Debug.Log("FAIL " + name + " — " + error.Message); }
        }
        static string Hash(string path)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
        }
        static Bounds InFrame(Transform source, Bounds local, Transform destination = null)
        {
            Bounds result = default; bool first = true;
            for (int i = 0; i < 8; i++)
            {
                Vector3 point = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                point = source.TransformPoint(point);
                if (destination != null) point = destination.InverseTransformPoint(point);
                if (first) { result = new Bounds(point, Vector3.zero); first = false; } else result.Encapsulate(point);
            }
            return result;
        }
        static void Measure(Report report, Transform plaque, Vector2 dimensions, GalleryLabel label, Font expected)
        {
            Require(label != null && !string.IsNullOrEmpty(label.caption), "Missing inscription text");
            Require(label.fontOverride == expected, "Wrong bundled font for " + label.caption);
            Require(label.maximumWidth > 0 && label.maximumWidth <= dimensions.x, "Unbounded plaque text: " + label.caption);
            label.fontOverride.RequestCharactersInTexture(label.caption, 96, FontStyle.Normal);
            if (label.GetComponent<TextMesh>() == null)
            {
                // Start is invoked manually in Edit Mode. Register ownership before
                // invocation so a partially failed Start also receives cleanup.
                report.manuallyStartedLabels.Add(label);
                typeof(GalleryLabel).GetMethod("Start", Private).Invoke(label, null);
            }
            var text = label.GetComponent<TextMesh>(); var renderer = label.GetComponent<MeshRenderer>();
            Require(text != null && renderer != null && text.text == label.caption && text.font == expected,
                "TextMesh did not retain the exact inscription/font");
            Bounds bounds = InFrame(label.transform, renderer.localBounds, plaque);
            report.labels.Add(new LabelMetric { caption = label.caption, font = expected.name, owner = plaque.name,
                width = bounds.size.x, height = bounds.size.y, availableWidth = dimensions.x, availableHeight = dimensions.y });
            Require(bounds.size.x > .001f && bounds.size.y > .001f, "No measurable text geometry: " + label.caption);
            Require(bounds.min.x >= -dimensions.x * .5f - .015f && bounds.max.x <= dimensions.x * .5f + .015f,
                "Text exceeds plaque horizontal edges: " + label.caption + " / " + bounds);
            Require(bounds.min.y >= -dimensions.y * .5f - .015f && bounds.max.y <= dimensions.y * .5f + .015f,
                "Text exceeds plaque vertical edges: " + label.caption + " / " + bounds);
        }
        static GalleryMuseumPlaque Plaque(GalleryGame game, string name) =>
            game.GetComponentsInChildren<GalleryMuseumPlaque>(true).Single(p => p.name == name);
        static bool IsOpaqueWall(MeshRenderer renderer) => renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy &&
            (renderer.name.StartsWith("Solid exterior wall", StringComparison.Ordinal) ||
             renderer.name.StartsWith("True curved window header", StringComparison.Ordinal) ||
             renderer.name.StartsWith("Solid wall below window sill", StringComparison.Ordinal)) &&
            renderer.sharedMaterial != null && renderer.sharedMaterial.renderQueue < 2500;
        static bool Triangle(Ray ray, Vector3 a, Vector3 b, Vector3 c, float maximum)
        {
            Vector3 ab = b - a, ac = c - a, p = Vector3.Cross(ray.direction, ac);
            float determinant = Vector3.Dot(ab, p);
            if (Mathf.Abs(determinant) < 1e-8f) return false;
            float inverse = 1 / determinant;
            Vector3 offset = ray.origin - a;
            float u = Vector3.Dot(offset, p) * inverse;
            if (u < -.00001f || u > 1.00001f) return false;
            Vector3 q = Vector3.Cross(offset, ab);
            float v = Vector3.Dot(ray.direction, q) * inverse;
            if (v < -.00001f || u + v > 1.00001f) return false;
            float distance = Vector3.Dot(ac, q) * inverse;
            return distance >= 0 && distance <= maximum;
        }
        static bool VisibleWallAt(MeshRenderer[] renderers, Ray ray, float maximum)
        {
            foreach (var renderer in renderers)
            {
                if (!IsOpaqueWall(renderer)) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                Mesh mesh = filter.sharedMesh;
                Require(mesh.isReadable, "Wall continuity probe needs readable actual mesh: " + renderer.name);
                if (!renderer.bounds.IntersectRay(ray, out float entry) || entry > maximum) continue;
                Vector3[] vertices = mesh.vertices;
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                {
                    int[] triangles = mesh.GetTriangles(submesh);
                    for (int i = 0; i < triangles.Length; i += 3)
                        if (Triangle(ray, filter.transform.TransformPoint(vertices[triangles[i]]),
                            filter.transform.TransformPoint(vertices[triangles[i + 1]]),
                            filter.transform.TransformPoint(vertices[triangles[i + 2]]), maximum)) return true;
                }
            }
            return false;
        }

        public static void RunPrepared()
        {
            Require(Application.isBatchMode && !Application.isPlaying, "RunPrepared must use an isolated non-playing batch editor.");
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Require(project.Replace('\\', '/').IndexOf("/Builds/", StringComparison.OrdinalIgnoreCase) >= 0,
                "RunPrepared only inspects a generated project under Builds; it never opens the canonical source scene.");
            var report = new Report();
            string sceneFile = Path.Combine(project, ScenePath);
            report.sceneSHA256Before = Hash(sceneFile);
            try
            {
                // This batch-owned process contains no user scene edits. OpenScene
                // loads the on-disk prepared copy; it is deliberately never saved.
                Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var game = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GalleryGame>(true)).Single();
                Require(game.conceptLayout && game.controller != null && game.view != null, "Prepared Gallery fixture is incomplete.");
                Require(GalleryBottleBalanceCourse.Requested(), "Pass -gallery-bottle-balance so the actual production installer is selected.");
                var rightWall = game.GetComponentsInChildren<Transform>(true).Single(t => t.name == RightWallName);
                var authoredFlags = rightWall.GetComponentsInChildren<Transform>(true)
                    .ToDictionary(t => t, t => GameObjectUtility.GetStaticEditorFlags(t.gameObject));
                var authoredMaterials = rightWall.GetComponentsInChildren<MeshRenderer>(true)
                    .ToDictionary(r => r, r => r.sharedMaterials);
                global::PlayerShellBuild.ConfigureFinalWindowBatching(scene);
                Check(report, "Entire right exterior wall is excluded from build static batching", () =>
                {
                    Require(authoredFlags.Count > 1, "No authored wall hierarchy found.");
                    foreach (var pair in authoredFlags)
                    {
                        var after = GameObjectUtility.GetStaticEditorFlags(pair.Key.gameObject);
                        Require((after & StaticEditorFlags.BatchingStatic) == 0, "Still batching: " + pair.Key.name);
                        Require((after & ~StaticEditorFlags.BatchingStatic) == (pair.Value & ~StaticEditorFlags.BatchingStatic),
                            "Unrelated static flag changed: " + pair.Key.name);
                    }
                    foreach (var pair in authoredMaterials)
                        Require(pair.Key.sharedMaterials.SequenceEqual(pair.Value), "Batching preparation altered a window/wall material.");
                });

                game.bottleBalance = GalleryBottleBalanceCourse.Install(game);
                Require(game.bottleBalance != null && game.bottleBalance.Art != null && game.bottleBalance.Art.dikeExhibit != null &&
                    game.bottleBalance.Art.dikeExhibit.Ready, "Production bottle/balance/Dike installation failed.");
                // Start is never invoked on the environment or game: no reflection
                // cubemap, portal camera, audio start or normal frame loop runs.
                foreach (var camera in game.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
                var bold = Resources.Load<Font>("MuseumTypography/NanumMyeongjo-Bold");
                var regular = Resources.Load<Font>("MuseumTypography/NanumMyeongjo-Regular");
                Require(bold != null && regular != null, "Bundled museum fonts are missing.");
                var plaques = game.GetComponentsInChildren<GalleryMuseumPlaque>(true);
                report.inscriptionCount = plaques.Length;
                Check(report, "Bottle exhibit has its title only and no subtitle", () =>
                {
                    var p = Plaque(game, "Bottle exhibition title plaque");
                    Require(p.title == "병 속의 법전" && string.IsNullOrEmpty(p.body), "Bottle plaque contains extra explanation.");
                    var labels = p.GetComponentsInChildren<GalleryLabel>(true);
                    Require(labels.Length == 1 && labels[0].caption == "병 속의 법전", "Bottle title-only label count/text differs.");
                });
                Check(report, "Floating bottle floor instruction and Cathedral operating guide are absent", () =>
                {
                    foreach (var label in game.GetComponentsInChildren<GalleryLabel>(true).Where(l => l.gameObject.activeInHierarchy))
                    {
                        string text = label.caption ?? "";
                        Require(!text.Contains("병을 옮겨 키우고") && !text.Contains("기울여 법전 꺼내기"), "Old bottle floor instruction remains.");
                        Require(!text.Contains("두 손 사이에는 다른 방이 있습니다") && !text.Contains("가까이에서 잡고, 먼 바닥을 향해") &&
                            !text.Contains("조각을 키워 내려놓아 보세요") && !text.Contains("손이 열리면 계단을 올라 들어갑니다"),
                            "Removed Cathedral operating guide remains.");
                    }
                    Require(!game.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Cathedral · operating instruction plaque"),
                        "Removed Cathedral guide backing remains.");
                });
                Check(report, "Cathedral title and exact artist attribution are preserved", () =>
                {
                    var p = Plaque(game, "Cathedral · bronze doorway title");
                    Require(p.title == "성당 · 두 손 사이의 문" && p.body == "오귀스트 로댕", "Cathedral doorway title changed.");
                    var credits = Plaque(game, "Cathedral · bronze artwork attribution");
                    Require(credits.title == "La Cathédrale · Auguste Rodin" && credits.body == "박물관 전시물 3D 스캔: Migg · CC BY 4.0",
                        "Original scan credit/license content was lost or changed.");
                });
                string[,] dike = {
                    {"Central receiver · brass instruction plate", "검을 꽂아\n봉인 해제", ""},
                    {"Dike · engraved brass exhibition plaque", "", GalleryDikeExhibit.Inscription},
                    {"Dike · wall quotation plaque", "", GalleryDikeExhibit.Inscription},
                    {"Dike · bronze exhibit title", "디케의 저울", ""}
                };
                for (int i = 0; i < dike.GetLength(0); i++)
                {
                    int index = i;
                    Check(report, "Dike inscription content " + dike[i, 0], () =>
                    {
                        var p = Plaque(game, dike[index, 0]);
                        Require((p.title ?? "") == dike[index, 1] && (p.body ?? "") == dike[index, 2], "Dike inscription text mismatch.");
                    });
                }
                foreach (var plaque in plaques)
                {
                    var current = plaque;
                    Check(report, "Mounted bronze plaque typography and bounds: " + current.name, () =>
                    {
                        Require(current.GetComponentsInChildren<Collider>(true).Length == 0, "Decorative plaque introduced collision.");
                        var face = current.transform.Find("Satin brushed bronze inscription face");
                        Require(face != null && face.GetComponent<MeshRenderer>().sharedMaterial.name == "Museum plaque · satin brushed bronze" &&
                            face.GetComponent<MeshRenderer>().sharedMaterial.mainTexture == Resources.Load<Texture2D>("MuseumMaterials/PlaqueBronzeAlbedo"),
                            "Plaque does not reuse the existing brushed-bronze texture/material.");
                        foreach (var label in current.GetComponentsInChildren<GalleryLabel>(true))
                            Measure(report, current.transform, current.dimensions, label, label.name == "Museum plaque title" ? bold : regular);
                    });
                }

                string[,] artworks = {
                    {"DurerFirst", "첫 번째 매듭", "알브레히트 뒤러 · 1521년 이전 · The Met"},
                    {"DurerSixth", "여섯 번째 매듭", "알브레히트 뒤러 · 1521년 이전 · The Met"},
                    {"VermeerBalance", "저울을 든 여인", "요하네스 베르메르 · 약 1664 · NGA"},
                    {"ChristusGoldsmith", "가게 안의 금세공인", "페트뤼스 크리스튀스 · 1449 · The Met"}
                };
                var artworkRoots = game.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Balance artwork · ", StringComparison.Ordinal)).ToArray();
                report.artworkCount = artworkRoots.Length;
                Check(report, "All four approved balance-gallery works retain full source images", () =>
                    Require(artworkRoots.Length == 4, "Expected four balance-gallery artworks, found " + artworkRoots.Length));
                for (int i = 0; i < artworks.GetLength(0); i++)
                {
                    int index = i;
                    Check(report, "Existing bronze catalogue plaque: " + artworks[i, 0], () =>
                    {
                        var painting = artworkRoots.Single(t => t.name == "Balance artwork · " + artworks[index, 0] + " · " + artworks[index, 1]);
                        var plaque = painting.Find("Bronze artwork catalogue plaque");
                        Require(plaque != null, "Standard catalogue plaque is missing.");
                        Require(painting.Find("Artwork title plaque") == null, "Old plain artwork board remains.");
                        var image = painting.Find("Original collection image · " + artworks[index, 0]).GetComponent<MeshRenderer>();
                        Require(image.sharedMaterial.mainTexture == Resources.Load<Texture2D>(GalleryBottleBalanceEnvironment.ArtResourceFolder + artworks[index, 0]),
                            "Artwork source texture changed.");
                        var face = plaque.Find("Brushed bronze face").GetComponent<MeshRenderer>();
                        Require(face.sharedMaterial.name == "Museum plaque · satin brushed bronze" &&
                            face.sharedMaterial.mainTexture == Resources.Load<Texture2D>("MuseumMaterials/PlaqueBronzeAlbedo"), "Catalogue bronze material differs.");
                        var labels = plaque.GetComponentsInChildren<GalleryLabel>(true);
                        Require(labels.Length == 2 && labels.Any(l => l.caption == artworks[index, 1]) && labels.Any(l => l.caption == artworks[index, 2]),
                            "Artwork title/credit text was lost or extra blank line label remains.");
                        foreach (var label in labels)
                            Measure(report, plaque, new Vector2(1.38f, .52f), label, label.caption == artworks[index, 1] ? bold : regular);
                    });
                }

                Physics.SyncTransforms();
                var wallMeshes = rightWall.GetComponentsInChildren<MeshRenderer>(true);
                report.wallMeshCount = wallMeshes.Length;
                Check(report, "Runtime-split right-wall meshes agree with their render bounds", () =>
                {
                    Require(wallMeshes.Length > authoredMaterials.Count, "Expected a new rear wall segment after insertion.");
                    foreach (var renderer in wallMeshes.Where(r => r.enabled && r.gameObject.activeInHierarchy))
                    {
                        Require(!renderer.isPartOfStaticBatch &&
                            (GameObjectUtility.GetStaticEditorFlags(renderer.gameObject) & StaticEditorFlags.BatchingStatic) == 0,
                            "Mutable wall mesh still static-batched: " + renderer.name);
                        var filter = renderer.GetComponent<MeshFilter>();
                        Require(filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0, "Empty visible wall mesh: " + renderer.name);
                        Bounds expected = InFrame(filter.transform, filter.sharedMesh.bounds);
                        Require(Vector3.Distance(expected.center, renderer.bounds.center) < .03f &&
                            Vector3.Distance(expected.size, renderer.bounds.size) < .06f,
                            "Renderer is detached from transform-local mesh: " + renderer.name + " expected=" + expected + " actual=" + renderer.bounds);
                    }
                });
                Check(report, "Visible wall triangles cover both sides and lower edge of final window", () =>
                {
                    float z = 50.5f + GalleryBottleBalanceLayout.AddedLength;
                    foreach (float offset in new[] { -3.5f, -2.5f, -1.6f, 1.6f, 2.5f, 3.5f })
                        foreach (float y in new[] { .75f, 2.5f, 5.8f })
                        {
                            var ray = new Ray(game.transform.TransformPoint(new Vector3(7.55f, y, z + offset)), game.transform.right);
                            Require(VisibleWallAt(wallMeshes, ray, 1.3f), "No visible opaque wall triangle at y=" + y + " z=" + (z + offset));
                            report.wallSamples++;
                        }
                    var sill = new Ray(game.transform.TransformPoint(new Vector3(7.55f, .75f, z)), game.transform.right);
                    Require(VisibleWallAt(wallMeshes, sill, 1.3f), "Opaque wall below window sill is missing."); report.wallSamples++;
                });
                Check(report, "Real window aperture is clear of opaque wall triangles", () =>
                {
                    float z = 50.5f + GalleryBottleBalanceLayout.AddedLength;
                    foreach (float y in new[] { 1.7f, 2.5f, 3.3f, 4.7f })
                    {
                        var ray = new Ray(game.transform.TransformPoint(new Vector3(7.55f, y, z)), game.transform.right);
                        Require(!VisibleWallAt(wallMeshes, ray, 1.3f), "An opaque wall blocks the intended arched opening at y=" + y);
                        report.apertureSamples++;
                    }
                });
            }
            catch (Exception error) { report.failure = error.ToString(); report.failedChecks.Add("Fixture failed — " + error.Message); }
            finally
            {
                // These ordinary MonoBehaviours have their Start invoked explicitly
                // in Edit Mode. Unity may not dispatch their OnDestroy when this
                // unsaved scene is discarded, so release the matching font event
                // subscriptions explicitly, including after a failed fixture.
                foreach (var label in report.manuallyStartedLabels)
                {
                    try
                    {
                        // A destroyed Unity object can still own a managed delegate;
                        // do not skip it through UnityEngine.Object's null operator.
                        if (!ReferenceEquals(label, null))
                            typeof(GalleryLabel).GetMethod("OnDestroy", Private).Invoke(label, null);
                    }
                    catch (Exception error)
                    { report.failedChecks.Add("Manual font subscription cleanup failed — " + error.GetBaseException().Message); }
                }
                report.manuallyStartedLabels.Clear();
                // Discard all fixture modifications without touching scene bytes.
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                report.sceneSHA256After = Hash(sceneFile);
                report.sceneBytesPreserved = report.sceneSHA256Before == report.sceneSHA256After;
                if (!report.sceneBytesPreserved) report.failedChecks.Add("Prepared scene bytes changed during a no-save fixture.");
                report.passed = report.failedChecks.Count == 0;
                string[] args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-gallery-detail-report");
                if (at >= 0 && at + 1 < args.Length)
                {
                    string path = args[at + 1], directory = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                    File.WriteAllText(path, JsonUtility.ToJson(report, true));
                }
            }
            if (!report.passed) throw new InvalidOperationException("GALLERY_DETAIL_POLISH_CHECKS_FAILED " + report.failedChecks.Count + "; " + report.failure);
            Debug.Log("GALLERY_DETAIL_POLISH_CHECKS_OK checks=" + report.passedChecks.Count + " plaques=" + report.inscriptionCount +
                " artworks=" + report.artworkCount + " wallMeshes=" + report.wallMeshCount + " wallSamples=" + report.wallSamples +
                " sceneBytesPreserved=" + report.sceneBytesPreserved + " captures=0 pixelsVerified=false");
        }
    }
}
