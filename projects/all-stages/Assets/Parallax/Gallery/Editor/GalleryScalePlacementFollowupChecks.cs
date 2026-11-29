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

namespace ShadeLink.Editor
{
    public static class GalleryScalePlacementFollowupChecks
    {
        const string ScenePath="Assets/Parallax/Gallery/Scenes/Gallery.unity";
        [Serializable] sealed class Attempt
        {
            public float initialScale,viewOffset,aimHeight,scaleAfterAim,scaleBeforeDrop,scaleAfterDrop;
            public bool picked,preview,placed,onOriginalDish;
            public string reason;
            public Vector3 source,feet,finalPosition;
        }
        [Serializable] sealed class Report
        {
            public bool passed,portraitTitleAbsent,portraitGuideAbsent,portraitPuzzlePreserved,sceneFilePreserved;
            public int originalStructureColliders,viewpointsPassed,largeBookPathsPassed,placementPathsPassed,carrySamples;
            public float maximumDropScaleError;
            public string sceneBefore,sceneAfter,failure;
            public string scope="F02 explicitly restores the earlier ordinary perspective then position-only receiver assistance; the superseded pre-aim scale-lock requirement is withdrawn. Actual prepared Gallery scene and production Dike statue, bowl, plinth, body collider and recovery tray remain present. Initial extracted-book poses are declared fixtures; subsequent pickup, aiming, carry and Drop use public production methods. Brief real PhysX settling checks the original dish, not an empty synthetic receiver. F03 checks only title/guide removal and retained portrait puzzle authoring. No rendering/capture/OS input or full user playthrough.";
            public List<Attempt> attempts=new List<Attempt>();
        }
        static GalleryGame game;
        static GalleryBottleBalanceCourse course;
        static Report report;
        static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        [MenuItem("Parallax/Check scale placement and portrait followup")]
        public static void RunPrepared()
        {
            Require(Application.isBatchMode&&!Application.isPlaying,"Run in an isolated non-playing batch Editor.");
            string project=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            Require(project.Replace('\\','/').IndexOf("/Builds/",StringComparison.OrdinalIgnoreCase)>=0,"Only a generated Builds project may be inspected.");
            report=new Report();string sceneFile=Path.Combine(project,ScenePath);report.sceneBefore=Hash(sceneFile);
            SimulationMode previousSimulation=Physics.simulationMode;
            try
            {
                var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                game=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<GalleryGame>(true)).Single();
                Require(game.conceptLayout&&game.controller!=null&&game.view!=null,"Prepared actual museum is incomplete.");
                CheckPortrait();
                Require(GalleryBottleBalanceCourse.Requested(),"Pass -gallery-bottle-balance to exercise the production installer.");
                course=game.bottleBalance=GalleryBottleBalanceCourse.Install(game);
                Require(course!=null&&course.Art!=null&&course.Art.dikeExhibit!=null&&course.Art.dikeExhibit.Ready,
                    "Production Dike statue and real weighing dishes did not install.");
                foreach(var camera in game.GetComponentsInChildren<Camera>(true))camera.enabled=false;
                game.player=new Player(new Vector2(game.controller.transform.position.x,game.controller.transform.position.z));
                game.active=game.started=true;game.won=false;
                foreach(var prop in game.props){prop.InitializePhysics();prop.placement.SetPlayer(game.controller);}
                game.lighting.Rebuild();Physics.SyncTransforms();
                report.originalStructureColliders=course.Art.root.GetComponentsInChildren<Collider>(true).Count(c=>c.enabled&&c.gameObject.activeInHierarchy);
                Require(report.originalStructureColliders>15&&course.Art.dikeExhibit.StatueRoot.GetComponent<BoxCollider>()!=null,
                    "Actual statue/plinth/tray collision structures are absent from this fixture.");
                Physics.simulationMode=SimulationMode.Script;
                foreach(float viewOffset in new[]{-.65f,0f,.65f})
                {
                    bool ordinary=TryPath(1.65f,viewOffset);
                    bool large=TryPath(3.40f,viewOffset);
                    Require(ordinary&&large,"Actual dish placement did not succeed from floor viewpoint "+viewOffset+"; inspect all attempted aim heights.");
                    report.viewpointsPassed++;
                }
                report.passed=report.portraitTitleAbsent&&report.portraitGuideAbsent&&report.portraitPuzzlePreserved&&
                    report.viewpointsPassed==3&&report.placementPathsPassed==6&&report.largeBookPathsPassed==3&&report.maximumDropScaleError<.00001f;
                Require(report.passed,"Actual receiver/portrait followup did not complete all cases.");
                Debug.Log("GALLERY_SCALE_FOLLOWUP_OK paths="+report.placementPathsPassed+" large="+report.largeBookPathsPassed+
                    " originalColliders="+report.originalStructureColliders+" carrySamples="+report.carrySamples+" dropScaleError="+report.maximumDropScaleError+
                    " portraitTextRemoved=true captures=0");
            }
            catch(Exception exception){report.failure=exception.ToString();throw;}
            finally
            {
                if(game!=null&&game.held!=null)game.Cancel(true);
                Physics.simulationMode=previousSimulation;
                report.sceneAfter=Hash(sceneFile);report.sceneFilePreserved=report.sceneAfter==report.sceneBefore;
                report.passed&=report.sceneFilePreserved;
                Directory.CreateDirectory("Validation/Gallery");
                File.WriteAllText("Validation/Gallery/scale-placement-followup-checks.json",JsonUtility.ToJson(report,true));
                game=null;course=null;
            }
            Require(report.sceneFilePreserved,"Prepared scene file was unexpectedly written.");
        }
        static void CheckPortrait()
        {
            var labels=game.GetComponentsInChildren<GalleryLabel>(true);
            report.portraitTitleAbsent=!labels.Any(l=>(l.caption??"")=="시점의 초상");
            report.portraitGuideAbsent=!labels.Any(l=>(l.caption??"").Contains("눈·코·입을 얼굴처럼 이어 놓고")||
                (l.caption??"").Contains("보이는 자리에서 잠깐 바라보세요"));
            var portrait=game.GetComponentInChildren<GalleryConceptPerspective>(true);
            report.portraitPuzzlePreserved=portrait!=null&&portrait.pieces!=null&&portrait.pieces.Length==3&&
                portrait.pieces.All(p=>p!=null)&&portrait.viewingPoint!=null&&portrait.feedback!=null&&
                portrait.solutionPositions.Length==3&&portrait.markerLocalPositions.Length==3&&
                portrait.solutionScales.SequenceEqual(new[]{1f,1f,.82f})&&game.portraitGate!=null&&game.portraitGate.portrait==portrait;
            Require(report.portraitTitleAbsent&&report.portraitGuideAbsent,"Removed portrait title/guide is still serialized in the prepared scene; run full prepare.");
            Require(report.portraitPuzzlePreserved,"Portrait pieces, observation point or gate authoring changed.");
        }
        static bool TryPath(float initialScale,float viewOffset)
        {
            foreach(float aimHeight in new[]{.14f,.08f,.04f,.20f,.28f})
            {
                if(game.held!=null)game.Cancel(true);
                course.ResetCourse();
                typeof(GalleryBottleBalanceCourse).GetProperty("Extracted",Private).SetValue(course,true);
                var book=course.Sculpture;
                foreach(var part in book.parts)part.enabled=true;
                var support=course.Art.rightPan.GetComponent<BoxCollider>();
                Vector3 top=new Vector3(support.bounds.center.x,support.bounds.max.y,support.bounds.center.z);
                var attempt=new Attempt {initialScale=initialScale,viewOffset=viewOffset,aimHeight=aimHeight,
                    feet=new Vector3(top.x+viewOffset,0,top.z-4.25f),source=new Vector3(0,0,34.8f)};
                report.attempts.Add(attempt);
                game.PlacePlayer(attempt.feet);
                if(!game.CanStand(game.controller.transform.position)){attempt.reason="Actual floor viewpoint obstructed";continue;}
                book.body.isKinematic=true;book.body.useGravity=false;
                book.transform.SetPositionAndRotation(attempt.source,Quaternion.identity);book.transform.localScale=Vector3.one*initialScale;
                book.transform.position+=Vector3.up*(.012f-book.WorldBounds.min.y);
                book.body.position=book.transform.position;book.body.rotation=book.transform.rotation;Physics.SyncTransforms();
                attempt.source=book.transform.position;
                if(!game.ValidPlacement(book,out string initialReason)){attempt.reason="Initial extracted-book fixture: "+initialReason;continue;}
                bool picked=false;
                foreach(var part in book.parts)
                {
                    Look(part.bounds.center);game.UpdateAim();
                    if(game.aimed!=book)continue;
                    game.Interact();if(game.held==book){picked=true;break;}
                }
                attempt.picked=picked;if(!picked){attempt.reason="Actual public floor pickup failed";continue;}
                Look(top+Vector3.up*aimHeight);
                for(int frame=0;frame<32;frame++)
                {
                    game.AdvanceHeld(1f/60);report.carrySamples++;
                    Require(game.ValidPlacement(book,out var carryReason),"Actual accepted carry pose intersects original geometry: "+carryReason);
                    Require(game.PlacementDiagnostic.Samples>0,"Ordinary perspective was bypassed while approaching the actual dish.");
                }
                attempt.scaleAfterAim=book.transform.localScale.x;
                course.Placement.TryPreview(book,out _,out var reason);attempt.preview=course.Placement.HasPreview;attempt.reason=reason;
                if(!attempt.preview)continue;
                attempt.scaleBeforeDrop=book.transform.localScale.x;
                attempt.placed=game.Drop();attempt.scaleAfterDrop=book.transform.localScale.x;attempt.finalPosition=book.transform.position;
                if(!attempt.placed)continue;
                float error=Mathf.Abs(attempt.scaleBeforeDrop-attempt.scaleAfterDrop);report.maximumDropScaleError=Mathf.Max(report.maximumDropScaleError,error);
                Require(error<.00001f&&!book.body.isKinematic&&book.body.useGravity,"Receiver altered the currently resolved size or skipped ordinary release.");
                for(int tick=0;tick<30;tick++){Physics.Simulate(1f/120);course.TickBalance(1f/120);}
                Physics.SyncTransforms();
                var bounds=book.WorldBounds;var dish=support.bounds;
                attempt.onOriginalDish=Mathf.Abs(bounds.center.x-dish.center.x)<dish.extents.x+.08f&&
                    Mathf.Abs(bounds.center.z-dish.center.z)<dish.extents.z+.08f&&
                    bounds.min.y>=dish.max.y-.025f&&bounds.min.y<=dish.max.y+.08f;
                Require(attempt.onOriginalDish,"Placed book did not remain on the original Dike dish after real physics settling.");
                report.placementPathsPassed++;
                if(initialScale>3)
                {
                    Require(attempt.scaleBeforeDrop<initialScale-.10f,"Large-book approach did not recover ordinary perspective resizing before receiver assistance.");
                    report.largeBookPathsPassed++;
                }
                return true;
            }
            return false;
        }
        static void Look(Vector3 target)
        {
            Vector3 d=target-game.view.transform.position;
            game.yaw=Mathf.Atan2(d.x,d.z);game.pitch=Mathf.Atan2(d.y,new Vector2(d.x,d.z).magnitude);game.SyncView();
        }
        static string Hash(string path)
        {using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","");}
        static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException("GALLERY_SCALE_FOLLOWUP: "+message);}
    }
}