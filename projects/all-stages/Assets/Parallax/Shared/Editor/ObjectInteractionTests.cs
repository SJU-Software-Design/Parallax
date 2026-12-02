using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShadeLink.Editor
{
    // Run in an isolated project copy with -executeMethod ShadeLink.Editor.ObjectInteractionTests.Run.
    public static class ObjectInteractionTests
    {
        [Serializable] sealed class Results
        {
            public List<string> passed = new List<string>();
            public List<string> failed = new List<string>();
        }

        sealed class Fixture : IDisposable
        {
            public readonly Component game, prop;
            public readonly Camera view;
            public readonly CharacterController controller;
            readonly List<GameObject> objects = new List<GameObject>();

            public Fixture(string stage, float cameraZ = 0)
            {
                var assembly = typeof(ShadeLink.Starship.StarshipGame).Assembly;
                var gameObject = New("Interaction test game");
                gameObject.SetActive(false); // Configure the real game without running its scene-specific Awake.
                game = gameObject.AddComponent(assembly.GetType("ShadeLink." + stage + "." + stage + "Game", true));
                controller = New("Interaction test player").AddComponent<CharacterController>();
                controller.height = 1.8f; controller.radius = .24f; controller.center = Vector3.up * .9f;
                controller.transform.position = new Vector3(0, 0, cameraZ);
                view = New("Interaction test camera").AddComponent<Camera>(); view.enabled = false;
                view.transform.position = new Vector3(0, 2, cameraZ);
                Set(game, "controller", controller); Set(game, "view", view); Set(game, "active", true);
                var lighting = gameObject.AddComponent(assembly.GetType("ShadeLink." + stage + "." + stage + "Lighting", true));
                Set(game, "lighting", lighting);
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); objects.Add(cube);
                cube.name = "Interaction test prop"; cube.transform.position = new Vector3(0, 2, 5);
                prop = cube.AddComponent(assembly.GetType("ShadeLink." + stage + "." + stage + "Prop", true));
                Set(prop, "title", "Test prop"); Call(prop, "Remember"); Call(prop, "InitializePhysics");
                var props = Array.CreateInstance(prop.GetType(), 1); props.SetValue(prop, 0); Set(game, "props", props);
                Physics.SyncTransforms();
            }

            public GameObject New(string name) { var value = new GameObject(name); objects.Add(value); return value; }
            public GameObject Blocker(Vector3 position)
            {
                var value = GameObject.CreatePrimitive(PrimitiveType.Cube); objects.Add(value);
                value.name = "Interaction test blocker"; value.transform.position = position;
                value.transform.localScale = new Vector3(4, 4, .2f); Physics.SyncTransforms(); return value;
            }
            public void Grab()
            {
                Call(game, "Interact");
                Require(ReferenceEquals(Get(game, "held"), prop), "Visible prop was not picked up");
            }
            public void Dispose()
            {
                if (Get(game, "held") != null) Call(game, "Cancel", true);
                for (int i = objects.Count - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(objects[i]);
                Physics.SyncTransforms();
            }
        }

        static object Get(object target, string name)
        {
            var type = target.GetType(); var field = type.GetField(name);
            return field != null ? field.GetValue(target) : type.GetProperty(name).GetValue(target);
        }
        static void Set(object target, string name, object value) { target.GetType().GetField(name).SetValue(target, value); }
        static object Call(object target, string name, params object[] arguments)
        {
            try { return target.GetType().GetMethod(name).Invoke(target, arguments); }
            catch (TargetInvocationException error) { throw error.InnerException; }
        }
        static void Require(bool value, string message) { if (!value) throw new Exception(message); }
        static void Near(Vector3 actual, Vector3 expected, string message)
        { Require(Vector3.Distance(actual, expected) < .002f, message + ": " + actual + " != " + expected); }

        static object Shared(Fixture fixture) => fixture.game.GetType()
            .GetField("interaction", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fixture.game);

        // Keep the physical pose fixed while exercising the shared rotation request.
        // The normal map projection may resize or move the prop to a distant surface,
        // which would otherwise hide the rotation-only obstacle in these fixtures.
        static Quaternion AdvanceAtCurrentPose(Fixture fixture, float dt)
        {
            object shared = Shared(fixture);
            Call(shared, "Advance", dt);
            Quaternion rotation = (Quaternion)Get(shared, "Rotation");
            fixture.prop.transform.rotation = rotation;
            Physics.SyncTransforms();
            return rotation;
        }

        static bool Penetrates(Collider first, Collider second)
        {
            return Physics.ComputePenetration(first, first.transform.position, first.transform.rotation,
                second, second.transform.position, second.transform.rotation, out _, out float distance) && distance > .002f;
        }

        static void CheckAnchoredOverlap(Results result, string stage, bool rotatedNonuniform)
        {
            Check(result, stage, rotatedNonuniform
                ? "player overlap preserves a rotated nonuniform custom hold anchor"
                : "player overlap preserves the custom hold anchor on the aim", () =>
            {
                using (var f = new Fixture(stage, 10))
                {
                    Vector3 localAnchor = new Vector3(.2f, .35f, -.1f);
                    Vector3 originalScale = rotatedNonuniform ? new Vector3(1.2f, 1.4f, .65f) : Vector3.one;
                    // Stay inside both maps while making the rotated shape actually overlap the player.
                    f.prop.GetComponent<BoxCollider>().size = new Vector3(20, 8, rotatedNonuniform ? 12 : 8);
                    f.prop.transform.position += Vector3.forward * 10;
                    f.prop.transform.localScale = originalScale;
                    Set(f.prop, "holdLocalPoint", localAnchor);
                    Set(f.prop, "minScale", .05f);
                    Call(f.prop, "Remember"); Physics.SyncTransforms(); f.Grab();
                    object shared = Shared(f);
                    Call(shared, "Advance", .8f);
                    Quaternion requested = rotatedNonuniform ? Quaternion.Euler(-18, 37, 11) : Quaternion.identity;
                    shared.GetType().GetProperty("Rotation").SetValue(shared, requested);
                    shared.GetType().GetProperty("Depth").SetValue(shared, 1f);
                    float referenceScale = (float)Get(shared, "ReferenceScale");
                    float referenceDistance = (float)Get(shared, "ReferenceDistance");
                    Vector3 expectedAnchor = f.view.transform.position + (Vector3)Get(shared, "HeldDirection");
                    Vector3 shapeRatio = originalScale / originalScale.x;
                    var intersectsPlayer = f.game.GetType().GetMethod("IntersectsPlayer", BindingFlags.Instance | BindingFlags.NonPublic);
                    Require(intersectsPlayer != null, "Host player-overlap validation is unavailable");
                    for (int repeat = 0; repeat < 2; repeat++)
                    {
                        Require((bool)Call(shared, "TryApplyPlacement"), "Anchored overlap correction found no valid pose");
                        float reduction = (float)Get(shared, "OverlapReduction");
                        Require(reduction > 0 && reduction < .99f, "Fixture did not exercise player-overlap shrinking");
                        Near(f.prop.transform.TransformPoint(localAnchor), expectedAnchor, "Overlap shrinking moved the hold anchor off the aim");
                        Near(f.prop.transform.localScale, shapeRatio * (referenceScale / referenceDistance * reduction),
                            "Overlap shrinking lost the perspective ratio or authored proportions");
                        Require(Quaternion.Angle(f.prop.transform.rotation, requested) < .01f, "Overlap shrinking changed the requested rotation");
                        Require(Mathf.Abs((float)Get(shared, "Depth") - 1) < .00001f &&
                            Mathf.Abs((float)Get(shared, "ReferenceScale") - referenceScale) < .00001f &&
                            Mathf.Abs((float)Get(shared, "ReferenceDistance") - referenceDistance) < .00001f,
                            "Overlap shrinking rewrote the original perspective reference");
                        Require((bool)Get(shared, "ProjectionApplied"), "Accepted anchored projection was not reported");
                        foreach (var part in f.prop.GetComponentsInChildren<BoxCollider>())
                            Require(!(bool)intersectsPlayer.Invoke(f.game, new object[] { part }), "Accepted anchored preview still intersects the player");
                    }
                }
            });
        }

        static void CheckAnchoredRollback(Results result, string stage)
        {
            Check(result, stage, "blocked custom-anchor projection restores the complete previous pose", () =>
            {
                using (var f = new Fixture(stage))
                {
                    Set(f.prop, "holdLocalPoint", new Vector3(.2f, .35f, -.1f));
                    f.prop.transform.localScale = new Vector3(1.2f, 1.4f, .65f);
                    Call(f.prop, "Remember"); Physics.SyncTransforms(); f.Grab();
                    object shared = Shared(f);
                    Call(shared, "Advance", .8f);
                    shared.GetType().GetProperty("Rotation").SetValue(shared, Quaternion.Euler(-18, 37, 11));
                    shared.GetType().GetProperty("Depth").SetValue(shared, 3f);
                    Vector3 position = f.prop.transform.position, scale = f.prop.transform.localScale;
                    Quaternion rotation = f.prop.transform.rotation;
                    Vector3 target = f.view.transform.position + (Vector3)Get(shared, "HeldDirection") * 3;
                    var blocker = f.Blocker(target); blocker.transform.localScale = Vector3.one * .05f;
                    Physics.SyncTransforms();
                    Require(!(bool)Call(shared, "TryApplyPlacement"), "Projection accepted a blocker inside the custom anchor");
                    Near(f.prop.transform.position, position, "Failed projection lost the previous position");
                    Near(f.prop.transform.localScale, scale, "Failed projection lost the previous proportions");
                    Require(Quaternion.Angle(f.prop.transform.rotation, rotation) < .01f, "Failed projection lost the previous rotation");
                    Require(!(bool)Get(shared, "ProjectionApplied"), "Rejected projection was reported as applied");
                }
            });
        }

        static void CheckAnchoredUprightClearance(Results result, string stage)
        {
            Check(result, stage, "automatic upright probes the custom-anchor sweep and restores the inspected pose", () =>
            {
                using (var f = new Fixture(stage))
                {
                    Vector3 position = new Vector3(0, 2, 5), localAnchor = new Vector3(0, .5f, 0);
                    Quaternion original = Quaternion.Euler(0, 0, 60), upright = Quaternion.identity;
                    f.prop.GetComponent<BoxCollider>().size = new Vector3(.2f, 2, .2f);
                    f.prop.transform.SetPositionAndRotation(position, original);
                    Set(f.prop, "holdLocalPoint", localAnchor); Set(f.prop, "maxScale", 1f);
                    Vector3 worldAnchor = f.prop.transform.TransformPoint(localAnchor);
                    f.view.transform.LookAt(worldAnchor);
                    Call(f.prop, "Remember"); Physics.SyncTransforms(); f.Grab();
                    // Pickup also projects the prop in Gallery. Restore the explicit
                    // inspection pose, as in the existing rotation-only fixtures.
                    f.prop.transform.SetPositionAndRotation(position, original);
                    f.prop.transform.localScale = Vector3.one;
                    Physics.SyncTransforms();
                    var blocker = f.Blocker(new Vector3(.307f, .968f, 5));
                    blocker.transform.localScale = new Vector3(.04f, .04f, .4f);
                    Physics.SyncTransforms();
                    object shared = Shared(f);
                    var clear = shared.GetType().GetMethod("HasRotationClearance", BindingFlags.Instance | BindingFlags.NonPublic);
                    var sweep = shared.GetType().GetMethod("ClearUprightRotation", BindingFlags.Instance | BindingFlags.NonPublic);
                    Require(clear != null && sweep != null, "Automatic upright clearance probes are unavailable");
                    // This obstacle separates the two rotation paths: fixing the root is
                    // clear throughout, whereas fixing the actual hold anchor crosses it.
                    for (int step = 0; step <= 12; step++)
                    {
                        f.prop.transform.SetPositionAndRotation(position, Quaternion.Slerp(original, upright, step / 12f));
                        Physics.SyncTransforms();
                        Require((bool)clear.Invoke(shared, new object[] { f.prop }), "Fixture root-pivot path unexpectedly hits the obstacle");
                    }
                    f.prop.transform.SetPositionAndRotation(worldAnchor - upright * localAnchor, upright);
                    Physics.SyncTransforms();
                    Require((bool)clear.Invoke(shared, new object[] { f.prop }), "Fixture anchored upright endpoint is blocked");
                    Quaternion middle = Quaternion.Slerp(original, upright, .5f);
                    f.prop.transform.SetPositionAndRotation(worldAnchor - middle * localAnchor, middle);
                    Physics.SyncTransforms();
                    Require(!(bool)clear.Invoke(shared, new object[] { f.prop }), "Fixture misses the obstacle in the anchored intermediate sweep");
                    f.prop.transform.SetPositionAndRotation(position, original);
                    Physics.SyncTransforms();
                    Require((bool)clear.Invoke(shared, new object[] { f.prop }), "Fixture initial endpoint is blocked");
                    Quaternion accepted = (Quaternion)sweep.Invoke(shared, new object[] { original, upright });
                    Near(f.prop.transform.position, position, "Upright probing left a candidate position applied");
                    Near(f.prop.transform.localScale, Vector3.one, "Upright probing changed the physical scale");
                    Require(Quaternion.Angle(f.prop.transform.rotation, original) < .01f, "Upright probing left a candidate rotation applied");
                    Require(Quaternion.Angle(accepted, original) > .5f, "Clear initial upright motion was rejected");
                    Require(Quaternion.Angle(accepted, upright) > 10, "Automatic upright crossed the intermediate anchored obstacle");
                    f.prop.transform.SetPositionAndRotation(worldAnchor - accepted * localAnchor, accepted);
                    Physics.SyncTransforms();
                    Require((bool)clear.Invoke(shared, new object[] { f.prop }), "Accepted anchored rotation is not collision clear");
                    Near(f.prop.transform.TransformPoint(localAnchor), worldAnchor, "Accepted upright pose moved the custom anchor");
                }
            });
        }

        static void CheckAutoUpright(Results result, string stage)
        {
            Check(result, stage, "pickup eases upright while preserving heading, child geometry and cancel state", () =>
            {
                using (var f = new Fixture(stage))
                {
                    Quaternion original = Quaternion.Euler(20, 37, 25);
                    Vector3 heading = Vector3.ProjectOnPlane(original * Vector3.forward, Vector3.up).normalized;
                    Quaternion upright = Quaternion.LookRotation(heading, Vector3.up);
                    var child = f.New("Intentionally tilted compound reflector");
                    child.transform.SetParent(f.prop.transform, false);
                    child.transform.localPosition = new Vector3(.2f, .55f, .1f);
                    child.transform.localRotation = Quaternion.Euler(35, 17, -12);
                    child.transform.localScale = new Vector3(.3f, .4f, .2f);
                    child.AddComponent<BoxCollider>();
                    Vector3 childPosition = child.transform.localPosition, childScale = child.transform.localScale;
                    Quaternion childRotation = child.transform.localRotation;
                    Vector3 position = f.prop.transform.position;
                    f.prop.transform.rotation = original; Call(f.prop, "Remember"); Physics.SyncTransforms(); f.Grab();
                    Require(Quaternion.Angle(f.prop.transform.rotation, original) < .01f, "Pickup snapped upright in its first frame");
                    f.prop.transform.SetPositionAndRotation(position, original); f.prop.transform.localScale = Vector3.one; Physics.SyncTransforms();
                    Quaternion first = AdvanceAtCurrentPose(f, .05f);
                    Require(Quaternion.Angle(first, original) > .05f, "Automatic alignment did not start");
                    Require(Quaternion.Angle(first, upright) > .1f, "Automatic alignment finished in one short frame");
                    float previous = Quaternion.Angle(first, upright);
                    for (int i = 0; i < 30; i++)
                    {
                        Quaternion current = AdvanceAtCurrentPose(f, .05f);
                        float remaining = Quaternion.Angle(current, upright);
                        Require(remaining <= previous + .02f, "Automatic alignment moved away from upright");
                        previous = remaining;
                        Near(child.transform.localPosition, childPosition, "Alignment moved a compound child");
                        Near(child.transform.localScale, childScale, "Alignment resized a compound child");
                        Require(Quaternion.Angle(child.transform.localRotation, childRotation) < .01f, "Alignment flattened the reflector's authored local tilt");
                    }
                    Require(Quaternion.Angle(f.prop.transform.rotation, upright) < .1f, "Alignment did not finish in free space");
                    Require(Vector3.Angle(f.prop.transform.forward, heading) < .1f, "Alignment changed the horizontal facing");
                    Call(f.game, "Cancel", false);
                    Require(Quaternion.Angle(f.prop.transform.rotation, original) < .01f, "Cancel lost the pre-alignment rotation");
                    Near(f.prop.transform.position, position, "Cancel lost the pre-alignment position");
                }
            });
            Check(result, stage, "vertical forward pickup uses its right axis to recover horizontal facing", () =>
            {
                using (var f = new Fixture(stage))
                {
                    Quaternion original = Quaternion.Euler(90, 37, 0);
                    Vector3 position = f.prop.transform.position;
                    f.prop.transform.rotation = original; Physics.SyncTransforms(); f.Grab();
                    f.prop.transform.SetPositionAndRotation(position, original); f.prop.transform.localScale = Vector3.one; Physics.SyncTransforms();
                    for (int i = 0; i < 30; i++) AdvanceAtCurrentPose(f, .05f);
                    Require(Quaternion.Angle(f.prop.transform.rotation, Quaternion.Euler(0, 37, 0)) < .1f,
                        "Vertical forward produced an invalid or arbitrary upright facing");
                }
            });
            Check(result, stage, "manual rotation interrupts automatic alignment and survives later advances and release", () =>
            {
                using (var f = new Fixture(stage))
                {
                    Quaternion original = Quaternion.Euler(28, 12, 15);
                    Vector3 position = f.prop.transform.position;
                    f.prop.transform.rotation = original; Physics.SyncTransforms(); f.Grab();
                    f.prop.transform.SetPositionAndRotation(position, original); f.prop.transform.localScale = Vector3.one; Physics.SyncTransforms();
                    AdvanceAtCurrentPose(f, .1f);
                    Quaternion requested = Quaternion.Euler(-18, 81, 9);
                    Shared(f).GetType().GetProperty("Rotation").SetValue(Shared(f), requested);
                    f.prop.transform.rotation = requested; Physics.SyncTransforms();
                    for (int i = 0; i < 30; i++)
                        Require(Quaternion.Angle(AdvanceAtCurrentPose(f, .05f), requested) < .01f,
                            "Automatic alignment overwrote the player's manual rotation");
                    Require((bool)Call(f.game, "Drop"), "Manually rotated release was rejected");
                    Require(Quaternion.Angle(f.prop.transform.rotation, requested) < .01f, "Release lost the manually selected rotation");
                }
            });
            Check(result, stage, "unchanged rotation keeps alignment active but a tiny manual turn interrupts it", () =>
            {
                using (var f = new Fixture(stage))
                {
                    Quaternion original = Quaternion.Euler(28, 12, 15);
                    Vector3 position = f.prop.transform.position;
                    f.prop.transform.rotation = original; Physics.SyncTransforms(); f.Grab();
                    f.prop.transform.SetPositionAndRotation(position, original); f.prop.transform.localScale = Vector3.one; Physics.SyncTransforms();
                    object shared = Shared(f);
                    var rotationProperty = shared.GetType().GetProperty("Rotation");
                    rotationProperty.SetValue(shared, rotationProperty.GetValue(shared));
                    Quaternion continued = AdvanceAtCurrentPose(f, .05f);
                    Require(Quaternion.Angle(continued, original) > .1f, "Reassigning the same rotation cancelled alignment");
                    rotationProperty.SetValue(shared, new Quaternion(-continued.x, -continued.y, -continued.z, -continued.w));
                    Quaternion beforeTurn = AdvanceAtCurrentPose(f, .05f);
                    Require(Quaternion.Angle(beforeTurn, continued) > .1f, "Equivalent negative quaternion cancelled alignment");
                    Quaternion requested = Quaternion.AngleAxis(.002f, Vector3.up) * beforeTurn;
                    Require(Vector3.Distance(requested * Vector3.forward, beforeTurn * Vector3.forward) > .00001f,
                        "Fixture did not apply the tiny manual turn");
                    rotationProperty.SetValue(shared, requested);
                    f.prop.transform.rotation = requested; Physics.SyncTransforms();
                    for (int i = 0; i < 10; i++)
                    {
                        Quaternion actual = AdvanceAtCurrentPose(f, .1f);
                        // Quaternion.Angle rounds very small differences to zero;
                        // compare transformed axes to retain the tiny-input signal.
                        Require(Vector3.Distance(actual * Vector3.forward, requested * Vector3.forward) < .000001f &&
                            Vector3.Distance(actual * Vector3.up, requested * Vector3.up) < .000001f,
                            "Automatic alignment overwrote a .002-degree manual turn");
                    }
                }
            });
            Check(result, stage, "release during automatic alignment preserves the displayed intermediate rotation", () =>
            {
                using (var f = new Fixture(stage))
                {
                    Quaternion original = Quaternion.Euler(25, 37, 15);
                    Vector3 position = f.prop.transform.position;
                    f.prop.transform.rotation = original; Physics.SyncTransforms(); f.Grab();
                    f.prop.transform.SetPositionAndRotation(position, original); f.prop.transform.localScale = Vector3.one; Physics.SyncTransforms();
                    Quaternion displayed = AdvanceAtCurrentPose(f, .1f);
                    Require(Vector3.Angle(displayed * Vector3.up, Vector3.up) > 1, "Fixture completed alignment before release");
                    Require((bool)Call(f.game, "Drop"), "Intermediate aligned release was rejected");
                    Require(Quaternion.Angle(f.prop.transform.rotation, displayed) < .01f, "Release snapped the displayed prop to its final upright pose");
                }
            });
            Check(result, stage, "alignment cannot pass an intermediate obstacle and resumes when it is removed", () =>
            {
                using (var f = new Fixture(stage))
                {
                    var bar = f.prop.GetComponent<BoxCollider>(); bar.size = new Vector3(.2f, 2, .2f);
                    Quaternion original = Quaternion.Euler(0, 0, 60);
                    Vector3 position = f.prop.transform.position;
                    f.prop.transform.rotation = original; Call(f.prop, "Remember"); Physics.SyncTransforms(); f.Grab();
                    f.prop.transform.SetPositionAndRotation(position, original); f.prop.transform.localScale = Vector3.one;
                    var obstacle = f.Blocker(position + Quaternion.Euler(0, 0, 30) * (Vector3.up * .9f));
                    obstacle.transform.localScale = new Vector3(.1f, .1f, .4f); var obstacleShape = obstacle.GetComponent<Collider>();
                    Physics.SyncTransforms();
                    Require(!Penetrates(bar, obstacleShape), "Obstacle overlaps the initial tilted bar");
                    f.prop.transform.rotation = Quaternion.identity; Physics.SyncTransforms();
                    Require(!Penetrates(bar, obstacleShape), "Obstacle overlaps the final upright bar");
                    f.prop.transform.rotation = Quaternion.Euler(0, 0, 30); Physics.SyncTransforms();
                    Require(Penetrates(bar, obstacleShape), "Fixture does not obstruct the intermediate rotation");
                    f.prop.transform.rotation = original; Physics.SyncTransforms();
                    // A long frame must check the swept orientations even when both
                    // the start and requested end orientations are collision-free.
                    Quaternion stopped = AdvanceAtCurrentPose(f, 1f);
                    Require(Quaternion.Angle(stopped, Quaternion.identity) > 5, "Alignment jumped through the thin obstacle to a clear endpoint");
                    Require(Quaternion.Angle(stopped, original) > 1, "Alignment did not use the available clear rotation");
                    for (int i = 0; i < 10; i++)
                    {
                        AdvanceAtCurrentPose(f, .1f);
                        Require(!Penetrates(bar, obstacleShape), "Automatic alignment penetrated its blocking obstacle");
                        Require(Quaternion.Angle(f.prop.transform.rotation, Quaternion.identity) > 5, "Blocked alignment bypassed the obstacle over later frames");
                    }
                    obstacleShape.enabled = false; Physics.SyncTransforms();
                    for (int i = 0; i < 30; i++) AdvanceAtCurrentPose(f, .05f);
                    Require(Quaternion.Angle(f.prop.transform.rotation, Quaternion.identity) < .1f, "Alignment did not resume after clearance became available");
                }
            });
        }

        static Vector2 ProjectedSize(Component prop, Camera camera)
        {
            Vector2 minimum=Vector2.one*float.PositiveInfinity,maximum=Vector2.one*float.NegativeInfinity;
            foreach(var part in (BoxCollider[])Get(prop,"parts"))
                for(int i=0;i<8;i++)
                {
                    Vector3 point=part.transform.TransformPoint(part.center+Vector3.Scale(part.size*.5f,
                        new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                    Vector2 projected=camera.WorldToViewportPoint(point);
                    minimum=Vector2.Min(minimum,projected);maximum=Vector2.Max(maximum,projected);
                }
            return maximum-minimum;
        }

        static Vector2 ReferenceCubeSize(Camera camera, Quaternion orientation)
        {
            // The fixture starts as a unit cube with its centre at z=5.
            // Keep its requested world orientation on the current aim ray so this
            // comparison measures perspective scaling independently of camera angle.
            Vector3 center=camera.transform.position+camera.transform.forward*5;
            Vector2 minimum=Vector2.one*float.PositiveInfinity,maximum=Vector2.one*float.NegativeInfinity;
            for(int i=0;i<8;i++)
            {
                Vector3 corner=center+orientation*new Vector3((i&1)==0?-.5f:.5f,(i&2)==0?-.5f:.5f,(i&4)==0?-.5f:.5f);
                Vector2 projected=camera.WorldToViewportPoint(corner);
                minimum=Vector2.Min(minimum,projected);maximum=Vector2.Max(maximum,projected);
            }
            return maximum-minimum;
        }

        public static void RunPhysicsPolicies()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var result=new Results();
            foreach(string stage in new[]{"Gallery","Library","Beach","Starship"})
            {
                Check(result,stage,"held layers stay queryable and restore on cancel and release",()=>
                {
                    using(var f=new Fixture(stage))
                    {
                        f.prop.gameObject.layer=8;f.Grab();
                        Require(f.prop.gameObject.layer==29,"Grab did not separate ordinary solver contacts");
                        foreach(var part in ((IInteractionProp)f.prop).Parts)Require(part.enabled,"Grab disabled an owned query collider");
                        Call(f.game,"Cancel",false);Require(f.prop.gameObject.layer==8,"Cancel lost the source layer");
                        f.Grab();Require((bool)Call(f.game,"Drop"),"Valid release was rejected");
                        Require(f.prop.gameObject.layer==8,"Drop did not return the physical world layer");
                    }
                });
                Check(result,stage,"rejected preview preserves accepted mass and pose",()=>
                {
                    using(var f=new Fixture(stage))
                    {
                        f.Grab();var body=((IInteractionProp)f.prop).Body;
                        var position=f.prop.transform.position;var scale=f.prop.transform.localScale;float mass=body.mass;
                        f.Blocker(new Vector3(0,2,3));Physics.SyncTransforms();
                        var shared=f.game.GetType().GetField("interaction",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(f.game);
                        shared.GetType().GetProperty("Depth").SetValue(shared,3f);
                        Require(!(bool)shared.GetType().GetMethod("TryApplyPlacement").Invoke(shared,null),"Fixture preview should overlap the wall");
                        Near(f.prop.transform.position,position,"Rejected preview moved the prop");Near(f.prop.transform.localScale,scale,"Rejected preview changed scale");
                        Require(Mathf.Abs(body.mass-mass)<.001f,"Rejected preview left the candidate mass on the accepted body");
                    }
                });
                Check(result,stage,"disabling the interaction host cancels carried physics",()=>
                {
                    using(var f=new Fixture(stage))
                    {
                        f.prop.gameObject.layer=8;f.Grab();
                        if(stage=="Beach"||stage=="Starship")
                        {
                            // Query objects have a separate scene root and may be destroyed first.
                            var lighting=(Component)Get(f.game,"lighting");
                            var type=lighting.GetType().GetNestedType("Proxy",BindingFlags.NonPublic);
                            object proxy=Activator.CreateInstance(type,true);
                            var query=f.New("Destroyed shutdown shadow query").AddComponent<MeshCollider>();
                            type.GetField("source").SetValue(proxy,f.prop.transform);
                            type.GetField("renderer").SetValue(proxy,f.prop.GetComponent<Renderer>());
                            type.GetField("collider").SetValue(proxy,query);
                            var proxies=(System.Collections.IList)lighting.GetType().GetField("proxies",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(lighting);
                            proxies.Add(proxy);UnityEngine.Object.DestroyImmediate(query);
                        }
                        var disabled=f.game.GetType().GetMethod("OnDisable",BindingFlags.NonPublic|BindingFlags.Instance);
                        Require(disabled!=null,"Host has no held-state shutdown cleanup");disabled.Invoke(f.game,null);
                        Require(Get(f.game,"held")==null&&f.prop.gameObject.layer==8,"Host shutdown stranded a carried object");
                    }
                });
            }
            if(result.failed.Count>0)throw new Exception("INTERACTION_PHYSICS_POLICIES_FAILED\n"+string.Join("\n",result.failed));
            Debug.Log("INTERACTION_PHYSICS_POLICIES_OK "+result.passed.Count);
        }

        public static void RunFeel()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var result = new Results();
            foreach (string stage in new[] { "Gallery", "Beach" })
            {
                CheckAnchoredOverlap(result, stage, false);
                CheckAnchoredOverlap(result, stage, true);
                CheckAnchoredRollback(result, stage);
            }
            Check(result, "Gallery", "custom hold anchor uses pickup distance and restores the original pose", () =>
            {
                using (var f = new Fixture("Gallery"))
                {
                    Vector3 localAnchor = new Vector3(0, .35f, 0);
                    Set(f.prop, "holdLocalPoint", localAnchor);
                    Vector3 originalPosition = f.prop.transform.position;
                    Vector3 anchor = f.prop.transform.TransformPoint(localAnchor);
                    f.Grab();
                    Near((Vector3)Get(f.game, "GrabLocalPoint"), localAnchor, "Custom hold anchor");
                    Require(Mathf.Abs((float)Get(f.game, "referenceDistance") - Vector3.Distance(anchor, f.view.transform.position)) < .001f,
                        "Reference distance must use the custom anchor");
                    Call(f.game, "Cancel", false);
                    Near(f.prop.transform.position, originalPosition, "Cancel lost pickup position");
                }
            });
            foreach (string stage in new[] { "Gallery", "Library", "Beach", "Starship" })
            {
                Check(result, stage, "pickup uses centre distance rather than front-face distance", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        f.Grab();
                        Require(Mathf.Abs((float)Get(f.game,"referenceDistance")-5)<.001f,
                            "Reference distance must measure the object's centre");
                        Near((Vector3)Get(f.game,"GrabLocalPoint"),Vector3.zero,"Perspective anchor must be the centre");
                    }
                });
                Check(result, stage, "mouse pickup assistance catches a visible near miss", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        f.prop.transform.position += Vector3.right*.52f;
                        Physics.SyncTransforms(); f.Grab();
                    }
                });
                Check(result, stage, "assisted pickup respects a foreground wall", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        f.prop.transform.position += Vector3.right*.52f;
                        f.Blocker(new Vector3(0,2,3)); Physics.SyncTransforms();
                        Call(f.game,"Interact");
                        Require(Get(f.game,"held")==null,"Pickup assistance selected through a wall");
                    }
                });
                Check(result, stage, "off-centre pickup eases to the aim over .8 seconds", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        f.prop.transform.position+=Vector3.right*.3f;
                        Physics.SyncTransforms();f.Grab();
                        object shared=f.game.GetType().GetField("interaction",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(f.game);
                        float start=Vector3.Angle(f.prop.transform.position-f.view.transform.position,f.view.transform.forward);
                        Require(start>1,"Pickup jumped straight to the screen centre");
                        shared.GetType().GetMethod("Advance").Invoke(shared,new object[]{.4f});Call(f.game,"UpdateHeldPose");
                        float halfway=Vector3.Angle(f.prop.transform.position-f.view.transform.position,f.view.transform.forward);
                        Require(Mathf.Abs(halfway-start*.25f)<.05f,"Initial alignment is not quadratic ease-out");
                        shared.GetType().GetMethod("Advance").Invoke(shared,new object[]{.4f});Call(f.game,"UpdateHeldPose");
                        Require(Vector3.Angle(f.prop.transform.position-f.view.transform.position,f.view.transform.forward)<.05f,"Alignment did not finish after .8 seconds");
                    }
                });
                Check(result, stage, "player overlap shrinks the object at its projected centre", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        f.prop.GetComponent<BoxCollider>().size=new Vector3(20,20,8);
                        Set(f.prop,"minScale",.05f);Call(f.prop,"Remember");Physics.SyncTransforms();f.Grab();
                        object shared=f.game.GetType().GetField("interaction",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(f.game);
                        shared.GetType().GetProperty("Depth").SetValue(shared,1f);
                        Require((bool)shared.GetType().GetMethod("TryApplyPlacement").Invoke(shared,null),"Overlap correction found no valid pose");
                        Near(f.prop.transform.position,f.view.transform.position+f.view.transform.forward,"Overlap correction moved the projected centre");
                        Require(f.prop.transform.localScale.x<.199f&&f.prop.transform.localScale.x>=.05f,"Overlap did not shrink safely above minimum size");
                    }
                });
                Check(result, stage, "drop resolves the current view before enabling physics", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        f.Grab();
                        f.view.transform.rotation=Quaternion.Euler(0,25,0);
                        var wall=f.Blocker(f.view.transform.position+f.view.transform.forward*12);
                        wall.transform.rotation=f.view.transform.rotation;
                        wall.transform.localScale=new Vector3(100,100,.2f);
                        Physics.SyncTransforms();
                        Require((bool)Call(f.game,"Drop"),"Current-view release was rejected");
                        Require(Vector3.Angle(f.prop.transform.position-f.view.transform.position,f.view.transform.forward)<.1f,
                            "Drop used the previous frame's projection");
                    }
                });
            }
            string report=Path.Combine(Path.GetTempPath(),"parallax-control-interaction-results.json");
            File.WriteAllText(report,JsonUtility.ToJson(result,true));
            if(result.failed.Count>0)throw new Exception("CONTROL_INTERACTION_TESTS_FAILED "+result.failed.Count+"; "+report);
            Debug.Log("CONTROL_INTERACTION_TESTS_OK "+result.passed.Count);
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run these scene fixtures in a separate batch-mode project.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var result = new Results();
            foreach (string stage in new[] { "Gallery", "Beach" })
            {
                CheckAutoUpright(result, stage);
                CheckAnchoredUprightClearance(result, stage);
            }
            Check(result,"Starship","successful dense placement reports its physics queries",()=>
            {
                using(var f=new Fixture("Starship"))
                {
                    f.Grab();var wall=f.Blocker(new Vector3(0,2,12));wall.transform.localScale=new Vector3(100,100,.2f);
                    Physics.SyncTransforms();Call(f.game,"UpdateHeldPose");
                    Require(StarshipHold.QueryCount((ShadeLink.Starship.StarshipGame)f.game)>8,"Dense placement physics work was omitted from the query report");
                }
            });
            foreach (string stage in new[] { "Gallery", "Library", "Beach", "Starship" })
            {
                Check(result, stage, "tilted pickup and cancel preserve the original world rotation", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        Quaternion original = Quaternion.Euler(20, 37, 25);
                        f.prop.transform.rotation = original; Physics.SyncTransforms(); f.Grab();
                        Require(Quaternion.Angle(f.prop.transform.rotation, original) < .01f,
                            "Pickup changed the object's original world rotation");
                        Call(f.game, "Cancel", false);
                        Require(Quaternion.Angle(f.prop.transform.rotation, original) < .01f, "Cancel lost original tilt");
                    }
                });
                Check(result, stage, "looking up down and sideways preserves the held world rotation", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        Quaternion original = Quaternion.Euler(20, 37, 25);
                        f.prop.transform.rotation = original; Physics.SyncTransforms(); f.Grab();
                        foreach (var angle in new[] { new Vector3(25, 0, 0), new Vector3(-25, 0, 0), new Vector3(0, 40, 0) })
                        {
                            f.view.transform.rotation = Quaternion.Euler(angle);
                            Call(f.game, "UpdateHeldPose");
                            Require(Quaternion.Angle(f.prop.transform.rotation, original) < .01f,
                                "Camera movement changed the object's world rotation");
                        }
                    }
                });
                Check(result, stage, "pickup and distance scaling preserve nonuniform compound proportions", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        Vector3 original = new Vector3(1, 1.4f, .65f);
                        f.prop.transform.localScale = original;
                        var detail = f.New("Offset compound detail"); detail.transform.SetParent(f.prop.transform, false);
                        detail.transform.localPosition = new Vector3(.6f, .2f, 0); detail.transform.localScale = Vector3.one * .2f;
                        detail.AddComponent<BoxCollider>(); Call(f.prop, "Remember"); Physics.SyncTransforms(); f.Grab();
                        f.Blocker(new Vector3(0, 2, 10));
                        Call(f.game, "UpdateHeldPose");
                        Vector3 size = f.prop.transform.localScale;
                        Near(size / size.x, original, "Holding changed width height or depth proportions");
                        Require(Mathf.Abs(size.x - 1) > .05f, "Fixture did not exercise perspective resizing");
                        Near(detail.transform.localPosition, new Vector3(.6f, .2f, 0), "Compound detail moved");
                        Require(!(bool)Get(f.game, "invalid"), "Preserved compound shape became invalid");
                        Call(f.game, "Cancel", false); Near(f.prop.transform.localScale, original, "Cancel lost original proportions");
                    }
                });
                Check(result, stage, "a close surface retracts and releases the clear small preview", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        f.Grab();f.view.transform.position+=Vector3.forward*2;f.controller.transform.position+=Vector3.forward*2;
                        f.view.transform.rotation=Quaternion.Euler(0,60,0);
                        var wall=f.Blocker(f.view.transform.position+f.view.transform.forward*.5f);
                        wall.transform.rotation=f.view.transform.rotation;wall.transform.localScale=new Vector3(100,100,.2f);
                        Physics.SyncTransforms();Call(f.game,"UpdateHeldPose");
                        float projectedDepth=Vector3.Dot(f.prop.transform.position-f.view.transform.position,f.view.transform.forward);
                        Require(projectedDepth>0&&projectedDepth<.4f,"Close contact projected the preview behind its occluding wall");
                        Require(!(bool)Get(f.game,"invalid"),"Clear small preview was rejected");
                        Require((bool)Call(f.game,"Drop"),"A clear small preview could not be released");
                    }
                });
                Check(result, stage, "a post visible through a compound frame hole does not block placement", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        UnityEngine.Object.DestroyImmediate(f.prop.GetComponent<BoxCollider>());
                        foreach(float x in new[]{-.75f,.75f})
                        {
                            var leg=f.New("Frame upright");leg.transform.SetParent(f.prop.transform,false);leg.transform.localPosition=new Vector3(x,0,0);
                            leg.AddComponent<BoxCollider>().size=new Vector3(.3f,1,.4f);
                        }
                        var top=f.New("Frame top");top.transform.SetParent(f.prop.transform,false);top.transform.localPosition=new Vector3(0,.45f,0);
                        top.AddComponent<BoxCollider>().size=new Vector3(1.8f,.1f,.4f);Call(f.prop,"Remember");
                        f.view.transform.position=new Vector3(-.75f,2,0);Physics.SyncTransforms();f.Grab();
                        var wall=f.Blocker(new Vector3(0,2,12));wall.transform.localScale=new Vector3(100,100,.2f);
                        var post=f.New("Post through empty frame");post.AddComponent<BoxCollider>();
                        post.transform.position=new Vector3(.5f,2,8);post.transform.localScale=new Vector3(.08f,.08f,.2f);
                        Physics.SyncTransforms();for(int i=0;i<120;i++)Call(f.game,"UpdateHeldPose");
                        Vector3 anchor=f.prop.transform.TransformPoint((Vector3)Get(f.game,"GrabLocalPoint"))-f.view.transform.position;
                        Require(anchor.magnitude>10.9f,"The empty silhouette hole was treated as solid");
                        object[] validation={f.prop,null};Require((bool)Call(f.game,"ValidPlacement",validation),"Frame overlaps the post");
                    }
                });
                Check(result, stage, "unobstructed quick camera turns keep the prop on the aim immediately", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        Quaternion original=f.prop.transform.rotation;f.Grab();
                        f.view.transform.rotation=Quaternion.Euler(0,60,0);Call(f.game,"UpdateHeldPose");
                        Vector3 anchor=f.prop.transform.TransformPoint((Vector3)Get(f.game,"GrabLocalPoint"))-f.view.transform.position;
                        Require(Vector3.Angle(anchor,f.view.transform.forward)<.1f,"Free-space projection lagged behind the aim");
                        Require(Quaternion.Angle(f.prop.transform.rotation,original)<.01f,"Quick camera turn rotated the held prop");
                        Vector2 reference=ReferenceCubeSize(f.view,original),actual=ProjectedSize(f.prop,f.view);
                        Require(Mathf.Abs(actual.x/reference.x-1)<.005f&&Mathf.Abs(actual.y/reference.y-1)<.005f,"Quick turn changed perspective scaling");
                    }
                });
                Check(result, stage, "camera yaw and pitch preserve the picked-up world orientation", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        // Use a non-square, already turned prop so a changed world
                        // orientation cannot hide behind the symmetry of a cube.
                        f.prop.GetComponent<BoxCollider>().size=new Vector3(1.8f,.6f,.4f);
                        Quaternion original=Quaternion.Euler(0,15,0);
                        f.prop.transform.rotation=original;Physics.SyncTransforms();f.Grab();
                        var wall=f.Blocker(new Vector3(0,2,12));wall.transform.localScale=new Vector3(100,100,.2f);
                        foreach(var cameraAngles in new[]{new Vector3(-5,20,0),new Vector3(8,-25,0),Vector3.zero})
                        {
                            f.view.transform.rotation=Quaternion.Euler(cameraAngles);Physics.SyncTransforms();
                            for(int i=0;i<120;i++)Call(f.game,"UpdateHeldPose");
                            Require(Quaternion.Angle((Quaternion)Get(f.game,"heldRotation"),original)<.01f,
                                "Camera movement changed the requested world orientation");
                            Require(Quaternion.Angle(f.prop.transform.rotation,original)<.01f,
                                "Camera movement tilted the carried prop");
                        }
                    }
                });
                Check(result, stage, "manual rotation survives camera movement and release", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        Quaternion original=f.prop.transform.rotation;f.Grab();
                        Call(f.game,"RotateHeld",30f,-12f);
                        Quaternion requested=Quaternion.AngleAxis(30,Vector3.up)*original*Quaternion.AngleAxis(-12,Vector3.right);
                        Require(Quaternion.Angle((Quaternion)Get(f.game,"heldRotation"),requested)<.01f,
                            "Manual rotation no longer changes the requested orientation");
                        f.view.transform.rotation=Quaternion.Euler(-5,20,0);Physics.SyncTransforms();
                        for(int i=0;i<120;i++)Call(f.game,"UpdateHeldPose");
                        Vector2 reference=ReferenceCubeSize(f.view,requested),actual=ProjectedSize(f.prop,f.view);
                        Require(Mathf.Abs(actual.x/reference.x-1)<.005f&&Mathf.Abs(actual.y/reference.y-1)<.005f,
                            "Camera movement changed perspective scaling: "+actual.x/reference.x+", "+actual.y/reference.y);
                        Require(Quaternion.Angle(f.prop.transform.rotation,requested)<.01f,
                            "Camera movement changed the manually selected orientation");
                        Vector3 position=f.prop.transform.position,size=f.prop.transform.localScale;
                        Require((bool)Call(f.game,"Drop"),"Manually rotated drop was rejected");
                        Require(Quaternion.Angle(f.prop.transform.rotation,requested)<.01f,
                            "Release discarded the manually selected orientation");
                        Near(f.prop.transform.position,position,"Rotated release changed the preview position");
                        Near(f.prop.transform.localScale,size,"Rotated release changed the preview size");
                    }
                });
                Check(result, stage, "narrow posts allow the maximum non-overlapping perspective depth", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        f.prop.transform.rotation=Quaternion.Euler(0,20,0);Physics.SyncTransforms();
                        Vector2 original=ProjectedSize(f.prop,f.view);f.Grab();
                        var post=f.Blocker(new Vector3(0,2,12));post.transform.localScale=new Vector3(.08f,4,.2f);Physics.SyncTransforms();
                        for(int i=0;i<120;i++)Call(f.game,"UpdateHeldPose");
                        Vector3 anchor=f.prop.transform.TransformPoint((Vector3)Get(f.game,"GrabLocalPoint"));
                        float depth=Vector3.Distance(anchor,f.view.transform.position);
                        float expected=(11.9f-.002f-.04f*Mathf.Tan(20*Mathf.Deg2Rad))*.99f/
                            (1+.5f/(5*Mathf.Cos(20*Mathf.Deg2Rad)));
                        Require(Mathf.Abs(depth-expected)<.02f,"Stopped short of the physically available centre depth: "+depth);
                        object[] validation={f.prop,null};Require((bool)Call(f.game,"ValidPlacement",validation),"Maximum-depth pose overlaps the post");
                        Vector2 actual=ProjectedSize(f.prop,f.view);
                        Require(Mathf.Abs(actual.x/original.x-1)<.005f&&Mathf.Abs(actual.y/original.y-1)<.005f,"Depth search changed screen size");
                    }
                });
                Check(result, stage, "interior-face bumps limit the requested depth before movement", () =>
                {
                    using(var f=new Fixture(stage))
                    {
                        f.Grab();f.Blocker(new Vector3(0,2,12));
                        var bump=f.New("Interior face bump");bump.AddComponent<BoxCollider>();
                        bump.transform.position=new Vector3(.35f,2.35f,8);bump.transform.localScale=new Vector3(.12f,.12f,.2f);
                        Physics.SyncTransforms();Call(f.game,"UpdateHeldPose");
                        float expected=(8-.1f-.002f)*.99f/1.1f;
                        Require(Mathf.Abs((float)Get(f.game,"holdDistance")-expected)<.03f,"Surface search missed an obstruction inside the visible face");
                    }
                });
                Check(result, stage, "near pickup and cancel preserve pose and physics", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        var body = (Rigidbody)Get(f.prop, "body"); body.isKinematic = false; body.useGravity = true;
                        body.linearVelocity = new Vector3(.4f, .2f, -.3f); body.angularVelocity = new Vector3(.1f, .2f, .3f);
                        var position = f.prop.transform.position; var size = f.prop.transform.localScale;
                        var rotation = f.prop.transform.rotation;
                        f.Grab(); Call(f.game, "RotateHeld", 30f, -12f);
                        f.view.transform.rotation=Quaternion.Euler(-5,20,0);
                        Call(f.game,"UpdateHeldPose");Call(f.game, "Cancel", false);
                        Require(Get(f.game, "held") == null, "Cancel retained the held prop");
                        Near(f.prop.transform.position, position, "Cancel changed pickup position");
                        Near(f.prop.transform.localScale, size, "Cancel changed pickup size");
                        Require(Quaternion.Angle(f.prop.transform.rotation,rotation)<.01f,"Cancel changed pickup orientation");
                        Require(!body.isKinematic && body.useGravity, "Cancel lost dynamic physics ownership");
                        Near(body.linearVelocity, new Vector3(.4f, .2f, -.3f), "Cancel lost linear velocity");
                        Near(body.angularVelocity, new Vector3(.1f, .2f, .3f), "Cancel lost angular velocity");
                    }
                });
                Check(result, stage, "visible pickup beyond 100 metres", () =>
                {
                    using (var f = new Fixture(stage, -120))
                    {
                        Vector2 size = ProjectedSize(f.prop,f.view);
                        f.Grab();
                        Require((float)Get(f.game, "referenceDistance") > 120, "Pickup used a short replacement ray");
                        Vector2 actual=ProjectedSize(f.prop,f.view);
                        Require(Vector2.Distance(size,actual)<.0001f,"Initial projection changed the distant object's angular size");
                    }
                });
                Check(result, stage, "walls still block distant pickup", () =>
                {
                    using (var f = new Fixture(stage, -120))
                    {
                        f.Blocker(new Vector3(0, 2, -60)); Call(f.game, "Interact");
                        Require(Get(f.game, "held") == null, "Picked up a prop through a wall");
                    }
                });
                Check(result, stage, "placement sees surfaces beyond 48 metres", () =>
                {
                    using (var f = new Fixture(stage, -120))
                    {
                        f.Grab(); f.Blocker(new Vector3(0, 2, 12));
                        for (int i = 0; i < 20; i++) Call(f.game, "UpdateHeldPose");
                        Require((bool)Get(f.game, "HasPlacementSurface"), "Distant surface was not detected");
                        Require(f.prop.transform.position.z > 8, "Prop could not be placed towards the distant surface");
                        Require((float)Get(f.game, "holdDistance") > 120, "Placement retained a distance cap");
                    }
                });
                Check(result, stage, "drop preserves the displayed pose and enables gravity", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        f.Grab();
                        for (int i = 0; i < 20; i++) Call(f.game, "UpdateHeldPose");
                        var position=f.prop.transform.position;var size=f.prop.transform.localScale;var rotation=f.prop.transform.rotation;
                        Physics.SyncTransforms(); Require((bool)Call(f.game, "Drop"), "Valid airborne drop was rejected");
                        Require(Get(f.game, "held") == null && (int)Get(f.game, "drops") == 1, "Drop did not clear the hand exactly once");
                        Near(f.prop.transform.position, position, "Release resolved a different position");
                        Near(f.prop.transform.localScale, size, "Release changed the displayed size");
                        Require(Quaternion.Angle(f.prop.transform.rotation, rotation) < .01f, "Release changed the displayed rotation");
                        var body = (Rigidbody)Get(f.prop, "body"); Require(!body.isKinematic && body.useGravity, "Drop did not enable gravity");
                    }
                });
                Check(result, stage, "blocked drop keeps the prop in hand", () =>
                {
                    using (var f = new Fixture(stage))
                    {
                        f.Grab();var wall=f.Blocker(f.view.transform.position);
                        wall.transform.localScale=new Vector3(100,100,.2f);Physics.SyncTransforms();Call(f.game,"UpdateHeldPose");
                        Require(!(bool)Call(f.game, "Drop"), "Released a prop overlapping a wall");
                        Require(ReferenceEquals(Get(f.game, "held"), f.prop), "Invalid release lost the held prop");
                    }
                });
                if (stage == "Beach" || stage == "Starship")
                    Check(result, stage, "cancel restores floating state and ball colliders", () =>
                    {
                        using (var f = new Fixture(stage))
                        {
                            var body = (Rigidbody)Get(f.prop, "body"); body.isKinematic = false;
                            Set(f.prop, "floating", true); Set(f.prop, "driftDistance", 12.5f);
                            Set(f.prop, "lastDriftPosition", new Vector3(1, 2, 3)); Set(f.prop, "isBall", true);
                            var sphere = f.prop.gameObject.AddComponent<SphereCollider>(); Set(f.prop, "sphere", sphere);
                            foreach (var part in (BoxCollider[])Get(f.prop, "parts")) part.enabled = false;
                            Physics.SyncTransforms(); f.Grab(); Call(f.game, "Cancel", false);
                            Require((bool)Get(f.prop, "floating") && (float)Get(f.prop, "driftDistance") == 12.5f, "Cancel lost water state");
                            Near((Vector3)Get(f.prop, "lastDriftPosition"), new Vector3(1, 2, 3), "Cancel lost drift origin");
                            Require(sphere.enabled, "Cancel did not restore the rolling ball collider");
                            foreach (var part in (BoxCollider[])Get(f.prop, "parts")) Require(!part.enabled, "Cancel enabled box colliders on a rolling ball");
                        }
                    });
            }
            Check(result, "Beach", "movable mirror body uses normal pickup", () =>
            {
                using (var f = new Fixture("Beach"))
                {
                    // The real beach mirror has its body collider under a mirror
                    // head, with the movable prop on the parent root.
                    f.prop.GetComponent<BoxCollider>().enabled = false;
                    var head = f.New("Interaction test mirror head");
                    head.transform.SetParent(f.prop.transform, false);
                    var mirror = head.AddComponent<ShadeLink.Beach.BeachMirror>();
                    head.AddComponent<BoxCollider>(); Set(f.game, "mirror", mirror);
                    Physics.SyncTransforms(); f.Grab();
                    Require(!(bool)Get(f.game, "adjustingMirror"), "Movable mirror entered angle adjustment instead of pickup");
                }
            });
            Check(result, "Shared", "dense rays retain the nearest target and wall", () =>
            {
                using (var f = new Fixture("Gallery"))
                {
                    for (int i = 0; i < 70; i++) f.Blocker(new Vector3(0, 2, 10 + i));
                    var hits = new RaycastHit[1];
                    Require(InteractionRaycast.Nearest(f.view.transform.position, f.view.transform.forward, f.controller,
                        null, ~0, ref hits, out var hit, out int queries), "Dense ray missed all colliders");
                    Require(hit.collider.GetComponentInParent<ShadeLink.Gallery.GalleryProp>() == f.prop,
                        "Buffer saturation hid the nearest prop");
                    Require(queries > 1 && hits.Length > 70, "Fixture did not exercise buffer growth");
                    var wall = f.Blocker(new Vector3(0, 2, 3));
                    Require(InteractionRaycast.Nearest(f.view.transform.position, f.view.transform.forward, f.controller,
                        null, ~0, ref hits, out hit, out _), "Dense ray missed the near wall");
                    Require(hit.collider.gameObject == wall, "Dense ray selected a prop through the near wall");
                }
            });
            string report = Path.Combine(Path.GetTempPath(), "parallax-object-interaction-results.json");
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-interactionReport");
            if (at >= 0 && at + 1 < args.Length) report = args[at + 1];
            File.WriteAllText(report, JsonUtility.ToJson(result, true));
            if (result.failed.Count > 0) throw new Exception("OBJECT_INTERACTION_TESTS_FAILED: " + result.failed.Count + "; " + report);
            Debug.Log("OBJECT_INTERACTION_TESTS_OK " + result.passed.Count + "; " + report);
        }
        static void Check(Results result, string stage, string name, Action test)
        {
            string label = stage + ": " + name;
            try { test(); result.passed.Add(label); Debug.Log("PASS " + label); }
            catch (Exception error) { result.failed.Add(label + " — " + error.Message); Debug.Log("FAIL " + label + " — " + error.Message); }
        }
    }
}
