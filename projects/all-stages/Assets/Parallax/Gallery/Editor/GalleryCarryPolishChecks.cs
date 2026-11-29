using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ShadeLink.Gallery;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShadeLink.Editor
{
    // Isolated contact/receiver fixture. Uses the production 64-part glass shell,
    // public Interact/AdvanceHeld/Drop/Cancel, and real default-scene queries.
    // No rendering, capture, OS input, saved scene edits or physics simulation.
    public static class GalleryCarryPolishChecks
    {
        [Serializable] sealed class WallObservation
        {
            public string prop;public int frame;public Vector3 position,scale,propMinimum,propMaximum,wallMinimum,wallMaximum;
            public Quaternion rotation;public float penetrationDepth;public bool overlapsWallXZ,aboveWall,valid,floorFallback,projectionApplied;
        }
        [Serializable] sealed class ContactObservation
        {
            public int fps,frame;public Vector3 position;public float actualScale,projectedScale,bottom;
            public bool contained,projectionApplied,floorFallback;
        }
        [Serializable] sealed class Report
        {
            public bool passed, bottleSlides, bookSlides, floorProtected, wallProtected, lifted;
            public bool receiverKeepsSizes, oversizeRejected, perspectiveResumes, cancelRestores, resetRestores;
            public bool floorFallbackExercised,frameRateIndependent,zeroDeltaStationary,directUpdateRetainsDefault;
            public bool realContentsFollowed,realContentsScalePreserved,realContentsCollisionOwnership;
            public int realContainedCarrySamples;public float containedTravel,maximumContainedOffsetError,maximumContainedScaleError;
            public float floorTravelAt30,floorTravelAt60,floorTravelAt144,maximumFrameRatePositionDifference;
            public int contactSamples, receiverSamples;
            public float bottleTravel, bookTravel, maximumScaleError, liftMetres;
            public List<WallObservation> wallObservations=new List<WallObservation>();
            public List<ContactObservation> contactObservations=new List<ContactObservation>();
            public string failure;
            public string scope="Isolated synthetic floor/full-height-z-spanning-wall/dish fixture with the production compound glass shell and ordinary book box; public pickup/carry/drop/cancel; separate real contained-motion synchronization carry check. F02 restores ordinary perspective before receiver assist; receiverKeepsSizes checks current resolved scale at release, not the superseded pre-aim size lock. Not a complete map playthrough or user feel approval.";
        }
        static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static Report report;
        static GalleryGame game;
        static GalleryBottleBalanceCourse course;
        static Transform root;
        static GameObject floor,wall;
        static Camera camera;

        [MenuItem("Parallax/Check bottle and book carry polish")]
        public static void Run()
        {
            Require(Application.isBatchMode&&!Application.isPlaying,"Run in an isolated non-playing batch Editor.");
            string project=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            Require(project.Replace('\\', '/').IndexOf("/Builds/", StringComparison.OrdinalIgnoreCase) >= 0,
                "Only a generated Builds project may be inspected; interactive scenes remain untouched.");
            var previous=SceneManager.GetActiveScene();
            var disabled=new List<GameObject>();
            Scene fixture=default;
            report=new Report();
            try
            {
                for(int i=0;i<SceneManager.sceneCount;i++)
                    foreach(var item in SceneManager.GetSceneAt(i).GetRootGameObjects())
                        if(item.activeSelf){disabled.Add(item);item.SetActive(false);}
                fixture=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
                SceneManager.SetActiveScene(fixture);
                Build();
                CheckFloorCarry(course.Bottle,false);
                CheckFloorCarry(course.Sculpture,true);
                CheckConstrainedFloorTiming();
                CheckRealContainedCarry();
                CheckReceiver();
                if(game.held!=null)game.Cancel(true);
                course.ResetCourse();
                report.resetRestores=game.held==null&&!game.FloorCarryApplied&&
                    (course.Sculpture.transform.localScale-Vector3.one).sqrMagnitude<1e-10f&&
                    (course.Bottle.transform.localScale-course.Bottle.homeScale).sqrMagnitude<1e-10f;
                Require(report.resetRestores,"Course reset retained a receiver/contact size state.");
                report.passed=report.bottleSlides&&report.bookSlides&&report.floorProtected&&report.wallProtected&&
                    report.lifted&&report.receiverKeepsSizes&&report.oversizeRejected&&report.perspectiveResumes&&
                    report.cancelRestores&&report.resetRestores&&report.floorFallbackExercised&&report.frameRateIndependent&&
                    report.zeroDeltaStationary&&report.directUpdateRetainsDefault&&report.realContentsFollowed&&
                    report.realContentsScalePreserved&&report.realContentsCollisionOwnership;
                Require(report.passed,"Carry fixture did not complete every required check.");
                Debug.Log("GALLERY_CARRY_POLISH_OK bottle="+report.bottleTravel+" book="+report.bookTravel+
                    " scaleError="+report.maximumScaleError+" contactSamples="+report.contactSamples+" receiverSamples="+report.receiverSamples);
            }
            catch(Exception exception){report.failure=exception.ToString();throw;}
            finally
            {
                if(game!=null&&game.held!=null)game.Cancel(true);
                if(fixture.IsValid()&&fixture.isLoaded)EditorSceneManager.CloseScene(fixture,true);
                foreach(var item in disabled)if(item!=null)item.SetActive(true);
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                Directory.CreateDirectory("Validation/Gallery");
                File.WriteAllText("Validation/Gallery/carry-polish-checks.json",JsonUtility.ToJson(report,true));
                game=null;course=null;root=null;camera=null;
            }
        }

        static void Build()
        {
            root=new GameObject("Carry polish fixture").transform;
            game=root.gameObject.AddComponent<GalleryGame>();game.enabled=false;game.active=true;
            game.controller=Child("Visitor").gameObject.AddComponent<CharacterController>();
            game.controller.height=1.8f;game.controller.center=Vector3.up*.9f;game.controller.radius=.3f;
            camera=Child("Camera").gameObject.AddComponent<Camera>();camera.aspect=16f/9;camera.fieldOfView=60;game.view=camera;
            game.lighting=root.gameObject.AddComponent<GalleryLighting>();
            floor=Box("Floor",new Vector3(0,-.10f,35),new Vector3(20,.20f,20)).gameObject;
            course=root.gameObject.AddComponent<GalleryBottleBalanceCourse>();course.enabled=false;course.game=game;game.bottleBalance=course;
            var art=new GalleryBottleBalanceArt.View {root=root,bottleStation=Child("Bottle station"),
                bottlePivot=Child("Bottle pivot"),bottleVisual=Child("Glass visual"),scaleStation=Child("Scale station"),
                beam=Child("Beam"),indicatorMaterial=new Material(Shader.Find("Unlit/Color"))};
            art.bottleStation.position=new Vector3(-3,0,35);
            art.scaleStation.position=new Vector3(3,0,37);art.beam.position=new Vector3(3,3,37);
            art.leftPan=Box("Left pan",new Vector3(6,1.3f,37),new Vector3(1.18f,.10f,1.05f));
            art.rightPan=Box("Right pan",new Vector3(3,1.3f,37),new Vector3(1.18f,.10f,1.05f));
            var bottle=GalleryBottleBalanceVessel.CreateMovableBottle(art,root,1);
            var book=Child("Book").gameObject.AddComponent<GalleryProp>();
            book.gameObject.AddComponent<BoxCollider>().size=new Vector3(.50f,.12f,.35f);
            book.title="법전";book.minScale=.35f;book.transform.position=new Vector3(7,2,34);
            book.Remember();book.InitializePhysics();
            Set("Art",art);Set("Bottle",bottle);Set("Sculpture",book);
            Set("Placement",new GalleryBottleBalancePlacement(game,course));
            game.props=new[]{bottle,book};
            foreach(var prop in game.props)prop.placement.SetPlayer(game.controller);
            Physics.SyncTransforms();
        }

        static void CheckFloorCarry(GalleryProp prop,bool book)
        {
            if(game.held!=null)game.Cancel(true);
            Set("Extracted",book);
            float x=book?1.0f:-3.0f;
            Pose(prop,new Vector3(x,1,34),Quaternion.identity,1);
            prop.transform.position+=Vector3.up*(.008f-prop.WorldBounds.min.y);
            Physics.SyncTransforms();
            Visitor(new Vector3(x,0,31.2f));Grab(prop);
            // Disclosed pose fixture keeps the same just-picked physical object
            // on the real floor while only subsequent aiming drives carry.
            Pose(prop,new Vector3(x,1,34),Quaternion.identity,1);
            prop.transform.position+=Vector3.up*(.008f-prop.WorldBounds.min.y);
            game.heldRotation=Quaternion.identity;Physics.SyncTransforms();
            Vector3 start=prop.transform.position;
            Look(new Vector3(x+1.1f,-.35f,34));
            bool contact=false;
            for(int i=0;i<28;i++)
            {
                game.AdvanceHeld(.05f);contact|=game.FloorCarryApplied;CheckSafe(prop);report.contactSamples++;
            }
            float travel=Vector3.ProjectOnPlane(prop.transform.position-start,Vector3.up).magnitude;
            Require(travel>.22f,"Grounded "+prop.title+" did not move along the floor. Travel="+travel);
            if(book){report.bookTravel=travel;report.bookSlides=true;}else{report.bottleTravel=travel;report.bottleSlides=true;}
            float bottom=prop.WorldBounds.min.y;
            Look(prop.transform.position+Vector3.up*1.7f);
            for(int i=0;i<25;i++){game.AdvanceHeld(.05f);CheckSafe(prop);}
            report.liftMetres=Mathf.Max(report.liftMetres,prop.WorldBounds.min.y-bottom);
            Require(prop.WorldBounds.min.y>bottom+.10f,"Grounded carry could not lift away from the support.");report.lifted=true;

            Pose(prop,new Vector3(x,1,34),Quaternion.identity,1);
            prop.transform.position+=Vector3.up*(.008f-prop.WorldBounds.min.y);game.heldRotation=Quaternion.identity;Physics.SyncTransforms();
            float barrierX=prop.WorldBounds.max.x+.24f;
            wall=Box("Contact safety wall",new Vector3(barrierX+.08f,10f,35),new Vector3(.16f,20,200)).gameObject;
            Physics.SyncTransforms();Look(new Vector3(x+4,-.35f,34));
            for(int i=0;i<35;i++)
            {
                game.AdvanceHeld(.05f);CheckSafe(prop);
                var box=wall.GetComponent<BoxCollider>();Bounds pb=prop.WorldBounds,wb=box.bounds;
                float penetration=0;
                foreach(var part in prop.parts)
                    if(Physics.ComputePenetration(part,part.transform.position,part.transform.rotation,box,box.transform.position,box.transform.rotation,
                        out _,out float depth))penetration=Mathf.Max(penetration,depth);
                var observation=new WallObservation {prop=prop.title,frame=i,position=prop.transform.position,scale=prop.transform.localScale,
                    rotation=prop.transform.rotation,propMinimum=pb.min,propMaximum=pb.max,wallMinimum=wb.min,wallMaximum=wb.max,
                    penetrationDepth=penetration,overlapsWallXZ=pb.min.x<wb.max.x&&pb.max.x>wb.min.x&&pb.min.z<wb.max.z&&pb.max.z>wb.min.z,
                    aboveWall=pb.min.y>=wb.max.y,valid=game.ValidPlacement(prop,out _),floorFallback=game.FloorCarryApplied,projectionApplied=game.ProjectionApplied};
                report.wallObservations.Add(observation);
                if(pb.max.x>barrierX+.003f)Debug.Log("GALLERY_CARRY_WALL_DIAGNOSTIC "+JsonUtility.ToJson(observation));
                Require(pb.max.x<=barrierX+.003f,"Contact sliding crossed the wall.");
            }
            UnityEngine.Object.DestroyImmediate(wall);wall=null;report.wallProtected=true;
            game.Cancel(true);
        }

        static void CheckConstrainedFloorTiming()
        {
            var bottle=course.Bottle;
            Set("Extracted",false);
            Vector3[] ends=new Vector3[3];
            int[] rates={30,60,144};
            for(int index=0;index<rates.Length;index++)
            {
                if(game.held!=null)game.Cancel(true);
                Visitor(new Vector3(-3,0,31.2f));
                Pose(bottle,new Vector3(-3,1,34),Quaternion.identity,1);
                bottle.transform.position+=Vector3.up*(.008f-bottle.WorldBounds.min.y);Physics.SyncTransforms();Grab(bottle);
                // Settle pickup-to-crosshair alignment before measuring timed contact motion.
                game.AdvanceHeld(.8f);
                Pose(bottle,new Vector3(-3,1,34),Quaternion.identity,1);
                bottle.transform.position+=Vector3.up*(.008f-bottle.WorldBounds.min.y);game.heldRotation=Quaternion.identity;Physics.SyncTransforms();
                Vector3 start=bottle.transform.position;
                // A close floor projection would shrink the shell below the
                // unchanged contained book's required clearance. This is the
                // actual blocked branch, unlike a normal freely moving floor ray.
                Look(new Vector3(-1.9f,-.35f,31.8f));
                int steps=rates[index]/6;float dt=1f/rates[index];
                bool fallback=false;
                for(int i=0;i<steps;i++)
                {
                    game.AdvanceHeld(dt);fallback|=game.FloorCarryApplied;CheckSafe(bottle);report.contactSamples++;
                    report.contactObservations.Add(new ContactObservation {fps=rates[index],frame=i,position=bottle.transform.position,
                        actualScale=bottle.transform.localScale.x,projectedScale=game.referenceScale*game.PlacementDiagnostic.Depth/game.referenceDistance,
                        bottom=bottle.WorldBounds.min.y,contained=course.IsContained(course.Sculpture),
                        projectionApplied=game.ProjectionApplied,floorFallback=game.FloorCarryApplied});
                }
                ends[index]=bottle.transform.position;
                float travel=Vector3.ProjectOnPlane(ends[index]-start,Vector3.up).magnitude;
                Require(fallback&&travel>.15f,"Close-floor constraint did not exercise supported sliding at "+rates[index]+" FPS. Travel="+travel);
                Require(travel<=1.002f,"Contact carry exceeded 6m/s during the 1/6-second fixture.");
                if(index==0)report.floorTravelAt30=travel;else if(index==1)report.floorTravelAt60=travel;else report.floorTravelAt144=travel;
                report.floorFallbackExercised=true;
                Vector3 before=bottle.transform.position,sizeBefore=bottle.transform.localScale;
                Quaternion rotationBefore=bottle.transform.rotation;
                Look(new Vector3(-1.6f,-.35f,31.8f));game.AdvanceHeld(0);
                Require((before-bottle.transform.position).sqrMagnitude<1e-12f&&
                    (sizeBefore-bottle.transform.localScale).sqrMagnitude<1e-12f&&
                    Quaternion.Angle(rotationBefore,bottle.transform.rotation)<.0001f,
                    "Zero-delta contact carry changed its pose.");
                report.zeroDeltaStationary=true;
                if(index==0)
                {
                    game.UpdateHeldPose();CheckSafe(bottle);
                    float directTravel=Vector3.Distance(before,bottle.transform.position);
                    Require(game.FloorCarryApplied&&directTravel>.20f&&directTravel<=.351f,
                        "Direct UpdateHeldPose lost its existing bounded default contact movement.");
                    report.directUpdateRetainsDefault=true;
                }
                game.Cancel(true);
            }
            for(int a=0;a<ends.Length;a++)for(int b=a+1;b<ends.Length;b++)
                report.maximumFrameRatePositionDifference=Mathf.Max(report.maximumFrameRatePositionDifference,Vector3.Distance(ends[a],ends[b]));
            Require(report.maximumFrameRatePositionDifference<.055f,"Equal-time carry diverged across 30/60/144 FPS: "+report.maximumFrameRatePositionDifference);
            report.frameRateIndependent=true;
        }
        static void CheckRealContainedCarry()
        {
            if(game.held!=null)game.Cancel(true);
            Set("Extracted",false);
            var bottle=course.Bottle;var book=course.Sculpture;
            Visitor(new Vector3(-3,0,31.2f));
            Pose(bottle,new Vector3(-3,1,34),Quaternion.identity,1);
            bottle.transform.position+=Vector3.up*(.008f-bottle.WorldBounds.min.y);Physics.SyncTransforms();
            var contents=new GalleryBottleContentsMotion(bottle,book,root);
            Set("Contents",contents);contents.Reset();Physics.SyncTransforms();
            Grab(bottle);game.AdvanceHeld(.8f);
            Pose(bottle,new Vector3(-3,1,34),Quaternion.identity,1);
            bottle.transform.position+=Vector3.up*(.008f-bottle.WorldBounds.min.y);game.heldRotation=Quaternion.identity;
            contents.Reset();Physics.SyncTransforms();
            var frame=bottle.GetComponent<GalleryBottleBalanceVessel>().glassFrame;
            Vector3 initialOffset=frame.InverseTransformPoint(book.transform.position);
            Vector3 initialBookPosition=book.transform.position;
            Look(new Vector3(-1.9f,-.35f,31.8f));
            for(int i=0;i<10;i++)
            {
                // AdvanceHeld invokes the real course SyncContents path after
                // applying its collision-checked supported bottle movement.
                game.AdvanceHeld(1f/60);CheckSafe(bottle);
                Require(game.FloorCarryApplied,"Real contained carry did not retain the supported fallback path.");
                float offsetError=Vector3.Distance(initialOffset,frame.InverseTransformPoint(book.transform.position));
                float scaleError=Vector3.Distance(book.transform.localScale,Vector3.one);
                report.maximumContainedOffsetError=Mathf.Max(report.maximumContainedOffsetError,offsetError);
                report.maximumContainedScaleError=Mathf.Max(report.maximumContainedScaleError,scaleError);
                Require(offsetError<.02f&&scaleError<.00001f,
                    "Actual contained motion failed to follow the bottle at its unchanged book size.");
                Require(course.IsContained(book)&&book.body.isKinematic&&!book.body.useGravity,
                    "Actual contained book unexpectedly acquired free rigidbody ownership.");
                foreach(var part in book.parts)Require(!part.enabled,"Actual contained book collider became independently active.");
                report.realContainedCarrySamples++;
            }
            report.containedTravel=Vector3.Distance(initialBookPosition,book.transform.position);
            Require(report.containedTravel>.15f,"Actual contained book remained in the old position while its bottle moved.");
            report.realContentsFollowed=report.realContentsScalePreserved=report.realContentsCollisionOwnership=true;
            game.Cancel(true);
        }
        static void CheckReceiver()
        {
            Set("Extracted",true);
            var book=course.Sculpture;var support=course.Art.rightPan.GetComponent<BoxCollider>();
            foreach(var part in book.parts)part.enabled=true;
            // F02 restores ordinary projection while aiming. Receiver placement
            // still preserves the CURRENT resolved size at the click itself.
            foreach(float size in new[]{.75f,1.30f,1.65f,2.20f,3.40f})
            {
                if(game.held!=null)game.Cancel(true);
                Vector3 top=new Vector3(support.bounds.center.x,support.bounds.max.y,support.bounds.center.z);
                Visitor(new Vector3(top.x,0,top.z-3.25f));
                Vector3 source=top+new Vector3(-.55f,.45f,-.55f);
                Pose(book,source,Quaternion.identity,size);Grab(book);
                // Isolate position-only receiver affordance from preceding
                // free perspective manipulation; real Dike paths are covered
                // separately by GalleryScalePlacementFollowupChecks.
                Pose(book,source,Quaternion.identity,size);game.heldRotation=Quaternion.identity;
                Look(top+Vector3.up*.14f);Physics.SyncTransforms();
                Vector3 before=book.transform.position;Vector3 scaleBefore=book.transform.localScale;
                Require(course.Placement.TryPreview(book,out _,out var reason),"Receiver did not recognize the nearby dish.");
                Require((book.transform.position-before).sqrMagnitude<1e-10f&&(book.transform.localScale-scaleBefore).sqrMagnitude<1e-10f,
                    "Receiver preview changed the current resolved pose or scale.");
                report.receiverSamples++;
                if(size>3)
                {
                    Require(!course.Placement.HasPreview&&reason!=null&&!game.Drop()&&game.held==book&&
                        Mathf.Abs(book.transform.localScale.x-size)<.00001f,"Direct oversize receiver release was not rejected at its current size.");
                    report.oversizeRejected=true;game.Cancel(true);continue;
                }
                Require(reason==null&&course.Placement.HasPreview,"Fitting current-size receiver preview was rejected: "+reason);
                Require(game.Drop()&&game.held==null,"A fitting current-size book could not be placed.");
                float error=Mathf.Abs(book.transform.localScale.x-size);report.maximumScaleError=Mathf.Max(report.maximumScaleError,error);
                Require(error<.00001f&&book.body.useGravity&&!book.body.isKinematic,
                    "Position-only receiver drop resized the current book or bypassed dynamic release.");
            }
            report.receiverKeepsSizes=true;
            Vector3 targetTop=new Vector3(support.bounds.center.x,support.bounds.max.y,support.bounds.center.z);
            Vector3 home=targetTop+new Vector3(-1.05f,.55f,-.9f);
            Pose(book,home,Quaternion.identity,1.65f);Grab(book);
            Pose(book,home,Quaternion.identity,1.65f);game.heldRotation=Quaternion.identity;
            Look(targetTop+Vector3.up*.14f);for(int i=0;i<20;i++)game.AdvanceHeld(.05f);
            Require(game.PlacementDiagnostic.Samples>0,"Ordinary perspective was not consulted while aiming at the dish.");
            Look(new Vector3(-4,2,40));for(int i=0;i<20;i++)game.AdvanceHeld(.05f);
            Require(game.PlacementDiagnostic.Samples>0,"Ordinary perspective did not remain available away from the dish.");
            report.perspectiveResumes=true;game.Cancel(true);
            Require((book.transform.position-home).sqrMagnitude<1e-10f&&
                (book.transform.localScale-Vector3.one*1.65f).sqrMagnitude<1e-10f&&!game.FloorCarryApplied,
                "Cancel did not restore the original size/pose and clear carry state.");
            report.cancelRestores=true;
        }
        static void CheckSafe(GalleryProp prop)
        {
            Require(prop.WorldBounds.min.y>=-.003f,"Carry penetrated the floor.");
            Require(game.ValidPlacement(prop,out var reason),"Accepted carry pose is not collision safe: "+reason);
            report.floorProtected=true;
        }
        static Transform Child(string name){var t=new GameObject(name).transform;t.SetParent(root,false);return t;}
        static Transform Box(string name,Vector3 at,Vector3 size)
        {var t=Child(name);t.position=at;t.gameObject.AddComponent<BoxCollider>().size=size;return t;}
        static void Set(string name,object value){typeof(GalleryBottleBalanceCourse).GetProperty(name,Private).SetValue(course,value);}
        static void Visitor(Vector3 feet){game.controller.transform.position=feet;camera.transform.position=feet+Vector3.up*1.6f;Physics.SyncTransforms();}
        static void Look(Vector3 target){camera.transform.rotation=Quaternion.LookRotation(target-camera.transform.position);}
        static void Grab(GalleryProp prop)
        {
            bool grabbed=false;
            foreach(var part in prop.parts)
            {
                Look(part.bounds.center);game.UpdateAim();
                if(game.aimed!=prop)continue;
                game.Interact();grabbed=game.held==prop;if(grabbed)break;
            }
            Require(grabbed,"Public pickup failed for "+prop.title);
        }
        static void Pose(GalleryProp prop,Vector3 position,Quaternion rotation,float size)
        {
            prop.body.isKinematic=true;prop.body.useGravity=false;prop.transform.SetPositionAndRotation(position,rotation);
            prop.transform.localScale=Vector3.one*size;prop.body.position=position;prop.body.rotation=rotation;Physics.SyncTransforms();
        }
        static void Require(bool value,string message){if(!value)throw new InvalidOperationException("GALLERY_CARRY_POLISH: "+message);}
    }
}