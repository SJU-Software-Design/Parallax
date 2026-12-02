using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ShadeLink.Gallery;
using ShadeLink.Tutorial;
using UnityEngine;

namespace ShadeLink.Editor
{
    // Rollback contract for the exact 33389e1 tutorial. These checks intentionally
    // require its original size-only rules; today's location/visual-fit changes
    // have been retired at the user's request.
    public static class TutorialTargetPlacementTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        [Serializable] sealed class Results
        {
            public string scope = "Exact pre-detail tutorial rules plus public pickup/project/drop in a controlled Editor geometry fixture. Not a subjective manual playthrough.";
            public List<string> passed = new List<string>();
            public List<string> failed = new List<string>();
        }
        static object Call(TutorialGame game, string name, params object[] args)
        {
            try { return typeof(TutorialGame).GetMethod(name, Instance).Invoke(game, args); }
            catch (TargetInvocationException error) { throw error.InnerException; }
        }
        static void Set(TutorialGame game, string name, object value) => typeof(TutorialGame).GetField(name, Instance).SetValue(game, value);
        static T Get<T>(TutorialGame game, string name) => (T)typeof(TutorialGame).GetField(name, Instance).GetValue(game);
        static T Constant<T>(string name) => (T)typeof(TutorialGame).GetField(name, Static).GetValue(null);
        static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
        static void Check(Results report, string name, Action test)
        {
            try { test(); report.passed.Add(name); Debug.Log("PASS " + name); }
            catch (Exception error) { report.failed.Add(name + " — " + error.Message); Debug.Log("FAIL " + name + " — " + error.Message); }
        }
        public static void Run()
        {
            var report = new Results();
            var root = new GameObject("Pre-detail tutorial contract fixture");
            try
            {
                var game = root.AddComponent<TutorialGame>(); game.enabled = false;
                GameObject Child(string name) { var go = new GameObject(name); go.transform.SetParent(root.transform, false); return go; }
                var dieObject = Child("Contract practice die"); dieObject.AddComponent<BoxCollider>();
                var die = dieObject.AddComponent<GalleryProp>(); die.parts = dieObject.GetComponents<BoxCollider>(); Set(game, "die", die);
                var controller = Child("Contract player").AddComponent<CharacterController>();
                typeof(TutorialGame).GetProperty("Controller", Instance).SetValue(game, controller);
                foreach (string name in new[] { "firstSign", "shrinkSign", "secondSign" }) Set(game, name, Child(name));
                foreach (string name in new[] { "primaryTarget", "tabletopTarget", "secondaryTarget" }) Set(game, name, Child(name).transform);
                var door = GameObject.CreatePrimitive(PrimitiveType.Cube); door.transform.SetParent(root.transform, false);
                Set(game, "door", door.transform); Set(game, "doorLamp", door.GetComponent<Renderer>());
                Set(game, "unlockedLamp", door.GetComponent<Renderer>().sharedMaterial);
                void Lesson(int value) { Set(game, "step", value); Set(game, "exitUnlocked", false); }
                bool SizePass(float value) => (string)Call(game, "SizeFeedback", value) == null;
                void Pose(float size, Vector3 at) { die.transform.localScale = Vector3.one * size; die.transform.position = at; }
                Check(report, "No added world-location or visual-ratio tutorial gate remains", () =>
                {
                    Require(typeof(TutorialGame).GetMethod("IsLessonTargetPlacement", Instance) == null &&
                        typeof(TutorialGame).GetMethod("LessonFeedback", Instance) == null &&
                        typeof(TutorialGame).GetMethod("TryWallVisualRatio", Instance) == null, "Superseded tutorial predicates remain.");
                });
                Check(report, "Original Orange thresholds are exactly 3.7 to 4.65 inclusive", () =>
                {
                    Require(Constant<float>("OrangeMinimumSize") == 3.7f && Constant<float>("OrangeTargetSize") == 4.65f, "Original Orange constants changed.");
                    Lesson(0); Require(SizePass(3.7f) && SizePass(4.2f) && SizePass(4.65f) && !SizePass(3.699f) && !SizePass(4.651f), "Original Orange size-only band changed.");
                });
                Check(report, "Original tabletop shrinking threshold is 0.56 inclusive", () =>
                { Lesson(1); Require(SizePass(.36f) && SizePass(.56f) && !SizePass(.561f), "Original shrinking threshold changed."); });
                Check(report, "Original Mint thresholds are exactly 8.5 to 10.35 inclusive", () =>
                {
                    Require(Constant<float>("MintMinimumSize") == 8.5f && Constant<float>("MintMaximumSize") == 10.35f, "Original Mint constants changed.");
                    Lesson(2); Require(SizePass(8.5f) && SizePass(9.5f) && SizePass(10.35f) && !SizePass(8.499f) && !SizePass(10.351f), "Original Mint size-only band changed.");
                });
                Check(report, "First valid release away from wall advances without an added position gate", () =>
                {
                    Lesson(0); Pose(4.2f, new Vector3(5, 2.5f, 12)); game.FinishInteraction(true);
                    Require(Get<int>(game, "step") == 1 && Get<float>(game, "firstSize") == 4.2f, "Original first release did not advance.");
                    Vector3 expected = new Vector3(0, 2.1f, Constant<Bounds>("Room").max.z - 2.1f - .32f);
                    Require(Vector3.Distance(die.homePosition, expected) < .0001f && Mathf.Abs(die.homeScale.x - 4.2f) < .0001f, "Original retry checkpoint changed.");
                });
                Check(report, "Small valid release away from tabletop advances as in the baseline", () =>
                {
                    Lesson(1); Pose(.36f, new Vector3(4, .18f, 10)); game.FinishInteraction(true);
                    Require(Get<int>(game, "step") == 2 && Vector3.Distance(die.homePosition, Constant<Vector3>("TableHome")) < .0001f &&
                        Mathf.Abs(die.homeScale.x - .36f) < .0001f, "Original shrinking release/checkpoint changed.");
                });
                Check(report, "Mint valid release away from marked wall unlocks the exit as in the baseline", () =>
                { Lesson(2); Pose(9.5f, new Vector3(4, 4.75f, 15)); game.FinishInteraction(true); Require(Get<bool>(game, "exitUnlocked"), "Added placement gate still blocks baseline completion."); });
                Check(report, "A too-small Mint release retains the original size rejection", () =>
                { Lesson(2); Pose(8.4f, new Vector3(0, 4.2f, 27)); game.FinishInteraction(true); Require(!Get<bool>(game, "exitUnlocked"), "Original minimum size was relaxed."); });
                Check(report, "Cancelled release cannot advance the original tutorial", () =>
                { Lesson(0); Pose(4.2f, new Vector3(0, 2.1f, 29)); game.FinishInteraction(false); Require(Get<int>(game, "step") == 0, "Cancelled release advanced."); });
                Check(report, "Original valid checkpoint captures its original first size", () =>
                {
                    Lesson(1); Set(game, "firstSize", 4.2f); var saved = game.CaptureProgress();
                    Require(saved.tutorialStep == 1 && saved.tutorialFirstSize == 4.2f && GameProgress.Validate(saved, out _), "Original checkpoint capture changed.");
                });
                Check(report, "Original saved first-size clamp and validity requirements are restored", () =>
                {
                    Lesson(1); Set(game, "firstSize", 5f); Require(game.CaptureProgress().tutorialFirstSize == 4.65f, "Capture no longer uses original upper clamp.");
                    Set(game, "firstSize", 3.56f); Require(game.CaptureProgress().tutorialFirstSize == 0, "Capture no longer uses original lower bound.");
                    Require(!GameProgress.Validate(new GameProgressRecord { tutorialStep = 1, tutorialFirstSize = 3.56f }, out _) &&
                        !GameProgress.Validate(new GameProgressRecord { tutorialStep = 1, tutorialFirstSize = 4.67f }, out _), "Post-detail expanded save sizes still accepted.");
                });
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Check(report, "Baseline public pickup/project/drop and isolated save/load fixture", () =>
                TutorialNaturalPlacementChecks.Verify((name, test) => Check(report, name, test)));
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-tutorial-rollback-report");
            if (at < 0) at = Array.IndexOf(args, "-tutorial-placement-report");
            if (at < 0) at = Array.IndexOf(args, "-tutorialPlacementReport");
            if (at >= 0 && at + 1 < args.Length)
            {
                string path = args[at + 1], directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(path, JsonUtility.ToJson(report, true));
            }
            if (report.failed.Count != 0) throw new Exception("TUTORIAL_BASELINE_ROLLBACK_TESTS_FAILED " + report.failed.Count);
            Debug.Log("TUTORIAL_BASELINE_ROLLBACK_TESTS_OK " + report.passed.Count + " captures=0");
        }
    }
}
