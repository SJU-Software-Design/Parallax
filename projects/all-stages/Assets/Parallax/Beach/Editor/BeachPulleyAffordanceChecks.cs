using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using ShadeLink.Beach;

namespace ShadeLink.Editor
{
    public static class BeachPulleyAffordanceChecks
    {
        [Serializable] sealed class Report
        {
            public bool passed;
            public string error;
            public int progressSamples,visibleWheelsAtObservation,visibleWheelsAtEntry;
            public float maximumRopeRadiusError,maximumTangentError,maximumLengthDrift;
            public List<string> checks=new List<string>();
            public List<string> approachVisibleSheaves=new List<string>();
        }
        static Report report;
        static void Require(bool result,string message)
        {if(!result)throw new InvalidOperationException(message);report.checks.Add(message);}
        static void CheckEntryViews(BeachGame game,BeachCounterweightFinale f)
        {
            var node=new GameObject("Pulley viewport and physical visibility probe");
            var camera=node.AddComponent<Camera>();camera.enabled=false;camera.aspect=16f/9f;camera.fieldOfView=game.view.fieldOfView;
            bool backfaces=Physics.queriesHitBackfaces;Physics.queriesHitBackfaces=true;
            try
            {
                Vector3[] eyes={f.ObservationPoint+Vector3.up*1.55f,new Vector3(0,1.575f,82.7f)};
                for(int view=0;view<eyes.Length;view++)
                {
                    camera.transform.SetPositionAndRotation(eyes[view],Quaternion.Euler(f.reviewLookDegrees.y,f.reviewLookDegrees.x,0));
                    int visible=0,loadVisible=0,bridgeVisible=0,wheelIndex=0;
                    foreach(var wheel in f.pulleyWheels)
                    {
                        int samples=0;
                        for(int n=0;n<8;n++)
                        {
                            float angle=n*Mathf.PI*.25f;
                            Vector3 point=wheel.position+(wheel.parent.right*Mathf.Cos(angle)+wheel.parent.up*Mathf.Sin(angle))*f.pulleyRadius;
                            if(Visible(camera,point,game.controller))samples++;
                        }
                        report.approachVisibleSheaves.Add("view="+view+" wheel="+wheelIndex+" visibleSamples="+samples);
                        if(samples>=2){visible++;if(wheelIndex%2==0)loadVisible++;else bridgeVisible++;}wheelIndex++;
                    }
                    if(view==0)report.visibleWheelsAtObservation=visible;else report.visibleWheelsAtEntry=visible;
                    Require(visible>=2,"At least two large sheaves are in frame and physically unobstructed from the approach view "+view+" (visible="+visible+")");
                    Require(loadVisible>=1&&bridgeVisible>=1,"Approach view reveals both load-side and bridge-side sheaves "+view);
                    Require(Visible(camera,f.cradle.position+Vector3.up*.15f,game.controller),"The receiving tray is visible in the same approach view "+view);
                }
            }
            finally{Physics.queriesHitBackfaces=backfaces;UnityEngine.Object.DestroyImmediate(node);}
        }
        static bool Visible(Camera camera,Vector3 point,CharacterController player)
        {
            Vector3 vp=camera.WorldToViewportPoint(point);
            if(vp.z<=camera.nearClipPlane||vp.x<0||vp.x>1||vp.y<0||vp.y>1)return false;
            Vector3 delta=point-camera.transform.position;
            return !Physics.RaycastAll(camera.transform.position,delta.normalized,Mathf.Max(0,delta.magnitude-.04f),BeachWorld.PhysicalMask,QueryTriggerInteraction.Ignore)
                .Any(h=>h.collider!=player);
        }        public static void RunPrepared()
        {
            report=new Report();string output="D:/ParallaxWork/Builds/Validation/DetailPolishFollowup_20261128/pulley-checks.json";
            var args=Environment.GetCommandLineArgs();for(int i=0;i+1<args.Length;i++)if(args[i]=="-pulley-report")output=args[i+1];
            const string scene="Assets/Parallax/Beach/Scenes/Beach.unity";
            try
            {
                EditorSceneManager.OpenScene(scene,OpenSceneMode.Single);
                var game=UnityEngine.Object.FindFirstObjectByType<BeachGame>();
                var f=game.counterweightFinale;
                Require(f!=null&&f.pulleyWheels!=null&&f.pulleyWheels.Length==4,"Four distinct working sheaves connect the two load lines");
                Require(f.pulleyRadius>=.60f&&f.ropes.Length==2,"Large sheaves and two visible ropes retain the existing hoist");
                foreach(var wheel in f.pulleyWheels)
                {
                    var parts=wheel.GetComponentsInChildren<Transform>();
                    Require(parts.Count(t=>t.name=="도르래 바퀴 살")==6,"Six visible spokes show wheel rotation");
                    Require(parts.Count(t=>t.name=="도르래 황동 바퀴 테두리")==2,"Twin brass flanges define a real central rope groove");
                    Require(wheel.GetComponentsInChildren<Collider>().Length==0,"Wheel detailing adds no collision obstacles");
                }
                var marker=f.cradle.GetComponentsInChildren<LineRenderer>().Single(l=>l.name=="돌을 올리는 자리 · 바위 윤곽 도장");
                Require(marker.loop&&!marker.useWorldSpace&&marker.positionCount>=6,"Stone outline is painted directly on the moving cargo tray");
                for(int i=0;i<marker.positionCount;i++)
                {
                    float gap=marker.transform.TransformPoint(marker.GetPosition(i)).y-f.CradleTop;
                    Require(gap>.005f&&gap<.03f,"Stone outline lies flat just above the actual receiving floor");
                }
                Require(marker.GetComponent<Collider>()==null,"Stone destination marking preserves the original receiving floor");
                Require(f.cradle.GetComponentsInChildren<Transform>().Count(t=>t.name=="화물 추 받침 철제 옆띠")==2,"Cargo tray has an identifiable suspended iron frame");
                CheckEntryViews(game,f);
                var update=typeof(BeachCounterweightFinale).GetMethod("ApplyMechanism",BindingFlags.Instance|BindingFlags.NonPublic);
                var lengths=new float[f.ropes.Length];
                for(int sample=0;sample<=20;sample++)
                {
                    float progress=sample/20f;
                    update.Invoke(f,new object[]{progress,false,false});report.progressSamples++;
                    for(int lineIndex=0;lineIndex<f.ropes.Length;lineIndex++)
                    {
                        var line=f.ropes[lineIndex];int arc=BeachCounterweightFinale.PulleyArcSegments;
                        Require(line.positionCount==2+2*(arc+1),"Rope follows both quarter-circle wheel contacts");
                        Require(Vector3.Distance(line.GetPosition(0),f.ropeStartPoints[lineIndex].position)<.001f&&Vector3.Distance(line.GetPosition(line.positionCount-1),f.ropeEndPoints[lineIndex].position)<.001f,"Moving rope ends stay attached to load and bridge");
                        Vector3 a=f.ropeGuides[lineIndex*2].position,b=f.ropeGuides[lineIndex*2+1].position;
                        for(int n=0;n<=arc;n++)
                        {
                            float errorA=Mathf.Abs(Vector3.Distance(line.GetPosition(1+n),a)-f.pulleyRadius);
                            float errorB=Mathf.Abs(Vector3.Distance(line.GetPosition(arc+2+n),b)-f.pulleyRadius);
                            report.maximumRopeRadiusError=Mathf.Max(report.maximumRopeRadiusError,Mathf.Max(errorA,errorB));
                        }
                        Require(report.maximumRopeRadiusError<.0001f,"Rope wraps the sheave perimeter rather than crossing its axle");
                        Vector3 lowerA=line.GetPosition(0),entry=line.GetPosition(1),exit=line.GetPosition(line.positionCount-2),lowerB=line.GetPosition(line.positionCount-1);
                        float tangentA=new Vector2(lowerA.x-entry.x,lowerA.z-entry.z).magnitude;
                        float tangentB=new Vector2(lowerB.x-exit.x,lowerB.z-exit.z).magnitude;
                        report.maximumTangentError=Mathf.Max(report.maximumTangentError,Mathf.Max(tangentA,tangentB));
                        Require(tangentA<.001f&&tangentB<.001f,"Both hanging rope legs enter the sheaves tangentially");
                        float length=0;for(int n=1;n<line.positionCount;n++)length+=Vector3.Distance(line.GetPosition(n-1),line.GetPosition(n));
                        if(sample==0)lengths[lineIndex]=length;
                        report.maximumLengthDrift=Mathf.Max(report.maximumLengthDrift,Mathf.Abs(length-lengths[lineIndex]));
                        Require(report.maximumLengthDrift<.001f,"Descending load and rising bridge conserve the rope length");
                    }
                    Quaternion expected=Quaternion.AngleAxis(-f.travel*progress/f.pulleyRadius*Mathf.Rad2Deg,Vector3.forward);
                    foreach(var wheel in f.pulleyWheels)Require(Quaternion.Angle(wheel.localRotation,expected)<.1f,"Sheave rotation follows actual load travel");
                    Require(Mathf.Abs(f.cradle.position.y-(f.cradleRaisedPosition.y-f.travel*progress))<.001f&&Mathf.Abs(f.bridge.position.y-(f.bridgeRaisedPosition.y-f.travel*(1-progress)))<.001f,"Original lift travel and endpoint positions are preserved");
                }
                update.Invoke(f,new object[]{0f,false,false});
                foreach(var wheel in f.pulleyWheels)Require(Quaternion.Angle(wheel.localRotation,Quaternion.identity)<.01f,"Reset returns the visible mechanism to its initial rotation");
                report.passed=true;Debug.Log("BEACH_PULLEY_AFFORDANCE_PASS checks="+report.checks.Count);
            }
            catch(Exception error){report.error=error.ToString();throw;}
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
                EditorSceneManager.OpenScene(scene,OpenSceneMode.Single);
            }
        }
    }
}