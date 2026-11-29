using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ShadeLink.Gallery;
using ShadeLink.Tutorial;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadeLink.Editor
{
    // Rollback proof: original size-only TutorialGame + GalleryProp/ObjectInteraction and complete
    // PerspectivePlacement queries against controlled floor/table/wall geometry.
    // Target poses are never assigned after pickup: only camera/rotation input is
    // changed before the public project/drop path. This is not manual play QA.
    internal static class TutorialNaturalPlacementChecks
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        sealed class Fixture : IDisposable
        {
            public TutorialGame Game;
            public GalleryProp Die;
            public ObjectInteraction<GalleryProp> Interaction;
            public Camera Camera;
            public CharacterController Controller;
            public Bounds Room;
            public Vector3 TableHome;
            public float EyeHeight;
            public GameProgressRecord LastProgress;
            readonly List<GameObject> disabled = new List<GameObject>();
            readonly Scene previous;
            readonly Scene scene;
            readonly GameObject root;
            readonly float originalTimeScale;

            public Fixture()
            {
                previous = SceneManager.GetActiveScene(); originalTimeScale = Time.timeScale;
                for (int i = 0; i < SceneManager.sceneCount; i++)
                    foreach (var item in SceneManager.GetSceneAt(i).GetRootGameObjects())
                        if (item.activeSelf) { disabled.Add(item); item.SetActive(false); }
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                root = new GameObject("Natural tutorial pickup/project/drop fixture");
                Game = root.AddComponent<TutorialGame>(); Game.enabled = false;
                Room = Constant<Bounds>("Room"); TableHome = Constant<Vector3>("TableHome");
                var player = Child("Controlled tutorial player"); player.layer = 2;
                Controller = player.AddComponent<CharacterController>();
                Camera = Child("Controlled tutorial camera").AddComponent<Camera>();
                Camera.transform.SetParent(player.transform, false);
                FirstPersonMotor.Configure(Controller, Camera);
                EyeHeight = Camera.transform.localPosition.y;
                Camera.enabled = false; Camera.fieldOfView = 70; Camera.aspect = 16f / 9;
                typeof(TutorialGame).GetProperty("Controller", Flags).SetValue(Game, Controller);
                typeof(TutorialGame).GetProperty("Camera", Flags).SetValue(Game, Camera);
                Box("Floor", new Vector3(0, -.10f, Room.center.z), new Vector3(Room.size.x, .2f, Room.size.z));
                Box("Back wall", new Vector3(0, Room.center.y, Room.max.z + .2f), new Vector3(Room.size.x, Room.size.y, .4f));
                Box("Front wall", new Vector3(0, Room.center.y, Room.min.z - .2f), new Vector3(Room.size.x, Room.size.y, .4f));
                Box("Left wall", new Vector3(Room.min.x - .2f, Room.center.y, Room.center.z), new Vector3(.4f, Room.size.y, Room.size.z));
                Box("Right wall", new Vector3(Room.max.x + .2f, Room.center.y, Room.center.z), new Vector3(.4f, Room.size.y, Room.size.z));
                Box("Ceiling", new Vector3(0, Room.max.y + .2f, Room.center.z), new Vector3(Room.size.x, .4f, Room.size.z));
                Vector3 table = Constant<Vector3>("TablePosition");
                Box("Practice tabletop", table + Vector3.up * (TutorialGame.TableHeight - .04f), new Vector3(1.42f, .08f, .94f));
                var dieObject = Child("Practice die with actual production components");
                dieObject.transform.position = TableHome; dieObject.transform.localScale = Vector3.one * .36f;
                dieObject.AddComponent<BoxCollider>(); Die = dieObject.AddComponent<GalleryProp>();
                dieObject.AddComponent<TutorialLandingFeedback>(); Die.Remember(); Die.InitializePhysics();
                Die.placement.PreviewUntilSettled = false;
                Set("die", Die); typeof(TutorialGame).GetProperty("Props", Flags).SetValue(Game, new[] { Die });
                Interaction = new ObjectInteraction<GalleryProp>(Game, true); Set("interaction", Interaction);
                foreach (string name in new[] { "firstSign", "shrinkSign", "secondSign" }) Set(name, Child(name));
                foreach (string name in new[] { "primaryTarget", "tabletopTarget", "secondaryTarget" })
                {
                    var target = Child(name).transform; Set(name, target);
                    if (name == "tabletopTarget") continue;
                    float side = name == "primaryTarget" ? 4.65f : 10f;
                    target.position = new Vector3(0, side * .5f, Room.max.z - .082f + (name == "secondaryTarget" ? .01f : 0));
                    target.rotation = Quaternion.Euler(-90, 0, 0); target.localScale = new Vector3(side, 1, side);
                }
                var door = GameObject.CreatePrimitive(PrimitiveType.Cube); door.transform.SetParent(root.transform, false);
                door.name = "Test exit lamp"; door.transform.position = new Vector3(15, 2, 4.5f);
                Set("door", door.transform); Set("doorLamp", door.GetComponent<Renderer>());
                Set("unlockedLamp", door.GetComponent<Renderer>().sharedMaterial);
            }
            GameObject Child(string name) { var go = new GameObject(name); go.transform.SetParent(root.transform, false); return go; }
            void Box(string name, Vector3 center, Vector3 size)
            { var box = Child(name).AddComponent<BoxCollider>(); box.transform.position = center; box.size = size; }
            void Set(string name, object value) => typeof(TutorialGame).GetField(name, Flags).SetValue(Game, value);
            T Get<T>(string name) => (T)typeof(TutorialGame).GetField(name, Flags).GetValue(Game);
            static T Constant<T>(string name) => (T)typeof(TutorialGame).GetField(name, Static).GetValue(null);
            void View(Vector3 feet, Vector3 aim)
            {
                Controller.enabled = false; Controller.transform.position = feet; Controller.enabled = true;
                Camera.transform.LookAt(aim, Vector3.up); Physics.SyncTransforms();
            }
            public void Reset(int lesson)
            {
                if (Game.Held != null) Interaction.Cancel(true);
                Set("step", lesson); Set("exitUnlocked", false); Set("paused", false); Set("firstSize", 0f);
                Die.homePosition = TableHome; Die.homeScale = Vector3.one * .36f; Die.homeRotation = Quaternion.identity;
                Die.Restore(); Physics.SyncTransforms(); LastProgress = null;
            }
            static Rect Project(Camera camera, IEnumerable<Vector3> points)
            {
                Vector2 lo = Vector2.one * float.PositiveInfinity, hi = -lo;
                foreach (var world in points)
                {
                    Vector3 p = camera.WorldToViewportPoint(world);
                    Require(p.z > camera.nearClipPlane, "Controlled target is behind the camera.");
                    lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p);
                }
                return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            }
            static IEnumerable<Vector3> Corners(Vector3 center, float side, Quaternion rotation)
            {
                for (int i = 0; i < 8; i++) yield return center + rotation * (new Vector3((i & 1) == 0 ? -.5f : .5f, (i & 2) == 0 ? -.5f : .5f, (i & 4) == 0 ? -.5f : .5f) * side);
            }
            Rect TargetRect(int lesson)
            {
                var target = Get<Transform>(lesson == 0 ? "primaryTarget" : "secondaryTarget");
                var corners = new Vector3[4];
                for (int i = 0; i < 4; i++) corners[i] = target.TransformPoint(new Vector3((i & 1) == 0 ? -.5f : .5f, .014f, (i & 2) == 0 ? -.5f : .5f));
                return Project(Camera, corners);
            }
            Vector3 IntendedCenter(float side, float yaw, float x, float bottom)
            {
                float a = yaw * Mathf.Deg2Rad;
                float halfDepth = side * .5f * (Mathf.Abs(Mathf.Cos(a)) + Mathf.Abs(Mathf.Sin(a)));
                return new Vector3(x, bottom + side * .5f, Room.max.z - .32f - halfDepth);
            }
            public Vector2 ProjectFromPickup(int lesson, float cameraZ, float fov, float worldSize = 4.2f,
                float yaw = 0, float x = 0, float bottom = .025f, float aspect = 16f / 9)
            {
                Reset(lesson); Camera.fieldOfView = fov; Camera.aspect = aspect;
                Vector3 endFeet = new Vector3(0, 0, cameraZ), endEye = endFeet + Vector3.up * EyeHeight;
                Quaternion rotation = Quaternion.Euler(0, yaw, 0);
                // Choose the original world-side lesson size. No projected-fit or target-location acceptance is imposed.
                float intendedSize = worldSize;
                Vector3 intended = IntendedCenter(intendedSize, yaw, x, bottom);
                float referenceDistance = .36f * Vector3.Distance(endEye, intended) / intendedSize;
                float vertical = EyeHeight - TableHome.y;
                Require(referenceDistance > Mathf.Abs(vertical), "Requested pickup cannot be reached from standing eye height.");
                float horizontal = Mathf.Sqrt(referenceDistance * referenceDistance - vertical * vertical);
                Vector3 pickupFeet = new Vector3(TableHome.x, 0, TableHome.z - horizontal);
                Require(pickupFeet.z - Controller.radius > Room.min.z, "Controlled pickup leaves the room.");
                Require(pickupFeet.z + Controller.radius < TableHome.z - .47f,
                    "Controlled pickup must stand in front of the actual tabletop, not inside it.");
                View(pickupFeet, Die.transform.position);
                Interaction.Interact(); Require(Game.Held == Die, "Public pickup did not acquire the die.");
                Interaction.Rotation = rotation; Interaction.Advance(.8f);
                View(endFeet, intended);
                Game.PrepareRelease();
                Require(Interaction.ProjectionApplied && Interaction.PlacementFeasible, "Public perspective solver did not apply a feasible pose.");
                Rect targetAfter = TargetRect(lesson);
                Rect actual = Project(Camera, Corners(Die.transform.position, Die.transform.localScale.x, Die.transform.rotation));
                Vector2 fit = new Vector2(actual.width / targetAfter.width, actual.height / targetAfter.height);
                Debug.Log("TUTORIAL_NATURAL_SAMPLE lesson=" + lesson + " cameraZ=" + cameraZ + " fov=" + fov + " yaw=" + yaw +
                    " size=" + Die.transform.localScale.x + " fit=" + fit.ToString("F4") + " floor=" + Die.WorldBounds.min.y +
                    " wallGap=" + (Room.max.z - Die.WorldBounds.max.z) + " limiter=" + Interaction.LastPlacement.Limiter);
                return fit;
            }
            public float ProjectShrinkFromLargePickup()
            {
                Reset(1);
                Die.homePosition = new Vector3(0, 2.1f, Room.max.z - 2.1f - .32f);
                Die.homeScale = Vector3.one * 4.2f; Die.Restore();
                View(Vector3.zero, Die.transform.position);
                Interaction.Interact(); Require(Game.Held == Die, "Public shrink pickup did not acquire the large die.");
                Interaction.Advance(.8f);
                View(new Vector3(TableHome.x, 0, 0), TableHome);
                Game.PrepareRelease();
                Require(Interaction.ProjectionApplied && Interaction.PlacementFeasible, "Public shrink projection is not feasible.");
                Debug.Log("TUTORIAL_BASELINE_SHRINK size=" + Die.transform.localScale.x + " position=" + Die.transform.position.ToString("F4"));
                return Die.transform.localScale.x;
            }
            public void Drop(bool expectAdvance, int lesson)
            {
                Vector3 position = Die.transform.position, scale = Die.transform.localScale;
                Require(Interaction.Drop(), "Public Drop rejected the physically valid controlled release.");
                Require(Vector3.Distance(position, Die.transform.position) < .02f && Vector3.Distance(scale, Die.transform.localScale) < .02f,
                    "Drop's final reprojection changed the accepted preview unexpectedly.");
                bool advanced = lesson == 0 ? Get<int>("step") == 1 : lesson == 1 ? Get<int>("step") == 2 : Get<bool>("exitUnlocked");
                Require(advanced == expectAdvance, "Public completion result did not match visible fit/location.");
                if (expectAdvance) LastProgress = Game.CaptureProgress();
            }
            public void Dispose()
            {
                if (Game != null && Game.Held != null) Interaction.Cancel(true);
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                foreach (var item in disabled) if (item != null) item.SetActive(true);
                Time.timeScale = originalTimeScale;
            }
        }
        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        public static void Verify(Action<string, Action> check)
        {
            using (var fixture = new Fixture())
            {
                check("Original Orange size succeeds through public pickup/project/drop", () =>
                {
                    fixture.ProjectFromPickup(0, 0, 70, 4.2f);
                    Require(fixture.Die.transform.localScale.x >= 3.7f && fixture.Die.transform.localScale.x <= 4.65f, "Controlled Orange projection left the original band.");
                    fixture.Drop(true, 0);
                });
                check("Original Mint size succeeds through public pickup/project/drop", () =>
                {
                    fixture.ProjectFromPickup(2, 0, 70, 9.5f);
                    Require(fixture.Die.transform.localScale.x >= 8.5f && fixture.Die.transform.localScale.x <= 10.35f, "Controlled Mint projection left the original band.");
                    fixture.Drop(true, 2);
                });
                check("Original Mint public release also works with FOV90 and yaw15", () =>
                { fixture.ProjectFromPickup(2, 0, 90, 9.5f, yaw: 15); fixture.Drop(true, 2); });
                check("Original size-only Orange release has no new wall-position requirement", () =>
                { fixture.ProjectFromPickup(0, 0, 70, 4.2f, x: 4); fixture.Drop(true, 0); });
                check("Original size-only Mint release has no new floor or wall-position gate", () =>
                { fixture.ProjectFromPickup(2, 0, 70, 9.5f, x: 4, bottom: .4f); fixture.Drop(true, 2); });
                check("Original too-small Orange projection remains rejected", () =>
                { fixture.ProjectFromPickup(0, 0, 70, 3.5f); fixture.Drop(false, 0); });
                check("Original too-large Orange projection remains rejected", () =>
                { fixture.ProjectFromPickup(0, 0, 70, 5f); fixture.Drop(false, 0); });
                check("Original too-small Mint projection remains rejected", () =>
                { fixture.ProjectFromPickup(2, 0, 70, 8.3f); fixture.Drop(false, 2); });
                check("Original public shrinking release advances to the final lesson", () =>
                {
                    float size = fixture.ProjectShrinkFromLargePickup();
                    Require(size > .15f && size <= .56f, "Original public shrinking path did not create a valid small die.");
                    fixture.Drop(true, 1);
                });
                check("Original public cancel restores the picked-up small die", () =>
                {
                    fixture.ProjectFromPickup(2, 0, 70, 9.5f); fixture.Interaction.Cancel(true);
                    Require(fixture.Game.Held == null && Vector3.Distance(fixture.Die.transform.position, fixture.TableHome) < .001f &&
                        Vector3.Distance(fixture.Die.transform.localScale, Vector3.one * .36f) < .001f, "Cancel did not restore pickup pose/size.");
                });
                check("Original successful checkpoint roundtrips through isolated atomic save/load", () =>
                {
                    fixture.ProjectFromPickup(0, 0, 70, 4.2f); fixture.Drop(true, 0);
                    var record = fixture.LastProgress;
                    Require(record != null && record.tutorialStep == 1 && record.tutorialFirstSize >= 3.7f && record.tutorialFirstSize <= 4.65f,
                        "Original successful Orange checkpoint was not captured.");
                    Require(GameProgress.Validate(record, out string reason), "Original checkpoint is not valid: " + reason);
                    string[] args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-tutorial-rollback-report");
                    if (at < 0) at = Array.IndexOf(args, "-tutorial-placement-report");
                    if (at < 0) at = Array.IndexOf(args, "-tutorialPlacementReport");
                    string directory = at >= 0 && at + 1 < args.Length ? Path.GetDirectoryName(Path.GetFullPath(args[at + 1])) :
                        Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Validation", "Tutorial"));
                    Require(directory.Replace('\\', '/').IndexOf("/Builds/", StringComparison.OrdinalIgnoreCase) >= 0, "Save roundtrip must stay under Builds.");
                    string isolated = Path.Combine(directory, "tutorial-baseline-progress-" + Guid.NewGuid().ToString("N"));
                    var field = typeof(GameProgress).GetField("directoryOverride", Static); object previous = field.GetValue(null);
                    try
                    {
                        Require(GameProgress.SetSaveDirectoryForValidation(isolated), "Pass -game-progress-validate for isolated roundtrip: " + GameProgress.LastError);
                        Require(GameProgress.TrySave(record), "Original atomic checkpoint save failed: " + GameProgress.LastError);
                        Require(GameProgress.TryLoad(out var loaded), "Original atomic checkpoint load failed: " + GameProgress.LastError);
                        Require(loaded.tutorialStep == record.tutorialStep && Mathf.Abs(loaded.tutorialFirstSize - record.tutorialFirstSize) < .0001f,
                            "Original save roundtrip changed the checkpoint.");
                    }
                    finally { field.SetValue(null, previous); }
                });
                check("Original legacy saves remain valid and broadened/corrupt sizes are rejected", () =>
                {
                    foreach (float size in new[] { 3.7f, 4.2f, 4.65f })
                        Require(GameProgress.Validate(new GameProgressRecord { tutorialStep = 1, tutorialFirstSize = size }, out _), "Original valid save rejected.");
                    foreach (float size in new[] { float.NaN, float.PositiveInfinity, -1f, 0f, 3.56f, 4.67f, 16f })
                        Require(!GameProgress.Validate(new GameProgressRecord { tutorialStep = 1, tutorialFirstSize = size }, out _), "Original invalid size accepted: " + size);
                    Require(GameProgress.Validate(new GameProgressRecord { tutorialStep = 3, tutorialFirstSize = 0 }, out _), "Original completed checkpoint rejected.");
                    Require(!GameProgress.Validate(new GameProgressRecord { tutorialStep = 4, tutorialFirstSize = 4.2f }, out _), "Invalid completion step accepted.");
                });
            }
        }
    }
}
