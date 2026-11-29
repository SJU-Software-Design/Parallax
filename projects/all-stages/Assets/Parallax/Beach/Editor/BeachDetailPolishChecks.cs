using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ShadeLink.Beach;

namespace ShadeLink.Editor
{
    public static class BeachDetailPolishChecks
    {
        [Serializable] sealed class PenetrationSample
        {
            public float progress,depth;public string moving,fixedFloor;
            public Vector3 separation,movingMin,movingMax,fixedMin,fixedMax;
        }
        [Serializable] sealed class Report
        {
            public bool passed;public string error;public List<string> checks=new List<string>();
            public int liftSamples,penetrationPairs,shadeSamples;
            public List<PenetrationSample> floorPenetrations=new List<PenetrationSample>();
        }
        static Report report;
        static void Require(bool value,string description)
        {if(!value)throw new InvalidOperationException(description);report.checks.Add(description);}
        [MenuItem("Parallax/검증/해변 디테일 수정 검사")]
        public static void RunPrepared()
        {
            if(!Application.isBatchMode||Application.isPlaying)
                throw new InvalidOperationException("RunPrepared must use an isolated non-playing batch editor.");
            report=new Report();const string scene="Assets/Parallax/Beach/Scenes/Beach.unity";
            string output="D:/ParallaxWork/Builds/Validation/DetailPolish_20261128/beach-detail-checks.json";
            var args=Environment.GetCommandLineArgs();for(int i=0;i+1<args.Length;i++)if(args[i]=="-beach-detail-report")output=args[i+1];
            try
            {
                EditorSceneManager.OpenScene(scene,OpenSceneMode.Single);
                var game=UnityEngine.Object.FindFirstObjectByType<BeachGame>();Require(game!=null,"Prepared Beach scene exists");
                CheckSigns(game);CheckHoist(game.counterweightFinale);report.passed=true;
                Debug.Log("BEACH_DETAIL_POLISH_PASS checks="+report.checks.Count+" lift="+report.liftSamples+" shade="+report.shadeSamples);
            }
            catch(Exception error){report.error=error.ToString();throw;}
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
                // PlacementSupport normally lives in Play mode. These isolated
                // Editor fixtures clean their temporary preview materials before
                // unloading, so its runtime-only Destroy path is not invoked.
                var ghostField=typeof(PlacementSupport).GetField("ghosts",BindingFlags.Instance|BindingFlags.NonPublic);
                foreach(var placement in UnityEngine.Object.FindObjectsByType<PlacementSupport>(FindObjectsSortMode.None))
                {
                    var ghosts=ghostField.GetValue(placement) as Material[][];
                    ghostField.SetValue(placement,null);
                    if(ghosts!=null)foreach(var set in ghosts)foreach(var material in set)if(material!=null)UnityEngine.Object.DestroyImmediate(material);
                }
                // Tests alter only this process's in-memory generated scene.
                EditorSceneManager.OpenScene(scene,OpenSceneMode.Single);
            }
        }
        static void CheckSigns(BeachGame game)
        {
            var labels=game.GetComponentsInChildren<BeachLabel>(true);
            foreach(string caption in new[]{"02  두 섬 잇기","그림자 배 제작소","E를 눌러 출항","돌과 그림자의 항구","돌의 무게로\n길을 인양합니다"})
            {
                var matches=labels.Where(l=>l.caption==caption).ToArray();Require(matches.Length==1,"Exactly one physical sign: "+caption.Replace('\n',' '));
                var label=matches[0];Require(label.fontOverride==BeachWoodSign.BoldFont&&label.fontOverride!=null,"Bundled bold Hangul font: "+caption.Replace('\n',' '));
                var root=label.transform.parent;Require(root!=null&&root.name.StartsWith("목재 안내판 · "),"Lettering belongs to its wood board");
                Require(root.GetComponentsInChildren<Collider>(true).Length==0,"Decorative sign preserves puzzle collision and walking");
            }
            Require(!labels.Any(l=>l.caption=="A · 선체"||l.caption=="B · 차양"),"Removed boat-part lettering is absent");
            Require(!game.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="목재 안내판 · 선체 부품 표찰"||t.name=="목재 안내판 · 차양 부품 표찰"),"Removed boat-part timber boards are absent");
            Require(game.shadowHarbor!=null&&game.shadowHarbor.Pieces.Length==2,"Actual hull and canopy source pieces remain");
            Require(!labels.Any(l=>l.caption=="제작 보드에서 꺼낸 배를 물가로 가져오세요"),"Removed boat-transfer instruction is absent");
            Require(!labels.Any(l=>l.caption=="가림막 그늘에 승선 → E 출항"),"Departure label contains only the chosen short wording");
            var wood=game.GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials).FirstOrDefault(m=>m!=null&&m.name=="Beach sign · weathered timber");
            Require(wood!=null&&wood.shader.name=="Parallax/BeachTexturedSurface"&&wood.GetTexture("_MainTex")!=null,"Wood signs use the existing acquired PBR wood texture");
            var start=typeof(BeachLabel).GetMethod("Start",BindingFlags.Instance|BindingFlags.NonPublic);
            foreach(var label in labels.Where(l=>l.fontOverride!=null&&l.transform.parent!=null&&l.transform.parent.name.StartsWith("목재 안내판 · ")))
            {
                start.Invoke(label,null);var text=label.GetComponent<TextMesh>();var bounds=label.GetComponent<Renderer>().localBounds;
                Require(text!=null&&text.font==label.fontOverride&&bounds.size.x>0,"Sign creates real font geometry");
                Require(bounds.size.x<=label.maximumWidth+.003f&&bounds.size.y<=label.maximumHeight+.003f,"Sign text fits its board: "+label.caption.Replace('\n',' '));
            }
        }
        static void CheckHoist(BeachCounterweightFinale f)
        {
            Require(f!=null&&f.bridgeFloor!=null&&f.bridgeCanopyRenderers.Length>0,"Real submerged counterweight mechanism exists");
            var moving=f.bridge.GetComponentsInChildren<Collider>(true);
            var decks=f.game.GetComponentsInChildren<BoxCollider>(true).Where(c=>c.name.Contains("연속 보행 충돌")&&!c.transform.IsChildOf(f.bridge)&&!c.transform.IsChildOf(f.cradle)).ToArray();
            Require(decks.Length>=3,"Fixed landing/ramp geometry available for sweep");
            var near=decks.Single(c=>c.name.StartsWith("가까운 고정 선착장"));var far=decks.Single(c=>c.name.StartsWith("배 쪽 고정 선착장"));
            Vector3 initial=f.bridge.position;
            try
            {
                // The complete hoist keeps its authored final floor and travel.
                // Sample actual colliders over the full vertical stroke, including
                // the interval where the canopy crosses fixed-deck height.
                for(int i=0;i<=80;i++)
                {
                    f.bridge.position=f.bridgeRaisedPosition-Vector3.up*f.travel*(1-i/80f);Physics.SyncTransforms();report.liftSamples++;
                    foreach(var roof in f.bridgeCanopyRenderers)
                    {
                        Require(roof.bounds.min.z>near.bounds.max.z+.15f,"Rising roof stays inside open water past the near floor");
                        Require(roof.bounds.max.z<far.bounds.min.z-.15f,"Rising roof clears the far fixed floor");
                    }
                    foreach(var collar in moving.Where(c=>c.name=="인양 다리 난간 철제 띠"))
                        Require(collar.bounds.min.z>near.bounds.max.z+.025f&&collar.bounds.max.z<far.bounds.min.z-.025f,
                            "Moving rail fasteners retain real clearance from both landing floors");
                    foreach(var part in moving)foreach(var fixedDeck in decks)
                    {
                        if(!part.bounds.Intersects(fixedDeck.bounds))continue;report.penetrationPairs++;
                        bool penetrates=Physics.ComputePenetration(part,part.transform.position,part.transform.rotation,fixedDeck,fixedDeck.transform.position,fixedDeck.transform.rotation,out Vector3 separation,out float depth);
                        if(penetrates&&depth>=.006f)
                            report.floorPenetrations.Add(new PenetrationSample{progress=i/80f,depth=depth,
                                moving=part.transform.parent.name+"/"+part.name+" ["+part.GetType().Name+"]",
                                fixedFloor=fixedDeck.transform.parent.name+"/"+fixedDeck.name,
                                separation=separation,movingMin=part.bounds.min,movingMax=part.bounds.max,
                                fixedMin=fixedDeck.bounds.min,fixedMax=fixedDeck.bounds.max});
                    }
                }
                Require(report.floorPenetrations.Count==0,"No moving hoist structure penetrates a fixed walking floor"+
                    (report.floorPenetrations.Count==0?string.Empty:
                    ": "+report.floorPenetrations[0].moving+" vs "+report.floorPenetrations[0].fixedFloor+
                    " progress="+report.floorPenetrations[0].progress+" depth="+report.floorPenetrations[0].depth));
                f.bridge.position=f.bridgeRaisedPosition;Physics.SyncTransforms();
                Require(f.bridgeCanopyRenderers.All(r=>r.bounds.min.y-f.bridgeFloor.bounds.max.y>=4.15f),"Raised roof retains full jump headroom");
                // Test the newly joined fixed/moving canopy seam using the real
                // mesh colliders and actual sun direction, not a visual mask.
                for(float z=98.6f;z<=101.6f;z+=.10f)foreach(float side in new[]{-.22f,0,.22f})
                {
                    Vector3 p=new Vector3(.4f+side,f.bridgeFloor.bounds.max.y+.025f,z);
                    bool shaded=Physics.RaycastAll(p+BeachLighting.ToSun*.035f,BeachLighting.ToSun,15,BeachWorld.PhysicalMask,QueryTriggerInteraction.Ignore)
                        .Any(h=>h.collider.transform.IsChildOf(f.bridge)||h.collider.name.Contains("천막"));
                    Require(shaded,"Physical canopy shade remains connected at the changed landing seam");report.shadeSamples++;
                }
            }
            finally{f.bridge.position=initial;Physics.SyncTransforms();}
            // Reproduce an unready material preview, then run the actual latched
            // payload path and ensure it restores the acquired opaque rock.
            var rock=f.rock;rock.InitializePhysics();rock.placement.PreviewUntilSettled=true;rock.placement.Released();
            Require(rock.renderers.Any(r=>r.sharedMaterials.Any(m=>m.shader.name=="Parallax/PlacementGhost")),"Material fixture begins as a placement preview");
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(BeachCounterweightFinale).GetField("loadLatched",flags).SetValue(f,true);
            typeof(BeachCounterweightFinale).GetField("carrierPosition",flags).SetValue(f,f.cradle.InverseTransformPoint(rock.transform.position));
            typeof(BeachCounterweightFinale).GetField("carrierRotation",flags).SetValue(f,Quaternion.Inverse(f.cradle.rotation)*rock.transform.rotation);
            typeof(BeachCounterweightFinale).GetMethod("ApplyMechanism",flags).Invoke(f,new object[]{.45f,true,false});
            Require(!rock.placement.PreviewUntilSettled&&rock.renderers.All(r=>r.sharedMaterials.All(m=>m.shader.name!="Parallax/PlacementGhost")),"Latched descending rock retains original opaque material");
        }
    }
}