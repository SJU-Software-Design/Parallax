using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ShadeLink.Beach;

namespace ShadeLink.Editor
{
    // Checks the final prepared art/physics meshes after the umbrella C asset
    // replacement. No screen capture, simulation, input, or saved scene change.
    public static class BeachWorkshopFollowupChecks
    {
        [Serializable] sealed class PlacementProbe
        {
            public string piece,reason;public float scale,zoneNear,zoneFar;public bool allowed;
            public Vector3 position,boundsMin,boundsMax;public string[] overlaps,groundRayHits,supportHits,preSupportOverlaps;
            public float supportY,centreGroundY;public bool preSupportAllowed;
        }
        [Serializable] sealed class SignTextEvidence
        {
            public string caption;public Vector3 boardLocalMin,boardLocalMax;public Color color;
            public float frontGap;
        }
        [Serializable] sealed class Report
        {
            public bool passed;public string failure;public int shadeSamples,receiverRays,standingChecks,largePieceChecks,umbrellaPlacements,stepContactsResolved;
            public int signLabels,signRegressionCases;public List<SignTextEvidence> signText=new List<SignTextEvidence>();
            public List<string> checks=new List<string>();public List<string> rejectedCandidates=new List<string>();
            public PlacementProbe priorSouthFixture;public List<PlacementProbe> placementProbes=new List<PlacementProbe>();
        }
        static Report report;
        static void Require(bool pass,string message)
        {if(!pass)throw new InvalidOperationException(message);report.checks.Add(message);}
        [MenuItem("Parallax/검증/제작소 후속 그늘 검사")]
        public static void RunPrepared()
        {
            if(!Application.isBatchMode||Application.isPlaying)
                throw new InvalidOperationException("RunPrepared must use an isolated non-playing batch editor.");
            report=new Report();const string scene="Assets/Parallax/Beach/Scenes/Beach.unity";
            string output="D:/ParallaxWork/Builds/Validation/DetailPolishFollowup_20261128/beach-workshop-followup.json";
            var args=Environment.GetCommandLineArgs();for(int i=0;i+1<args.Length;i++)if(args[i]=="-beach-workshop-report")output=args[i+1];
            bool backfaces=Physics.queriesHitBackfaces;
            try
            {
                EditorSceneManager.OpenScene(scene,OpenSceneMode.Single);Physics.queriesHitBackfaces=true;Physics.SyncTransforms();
                var game=UnityEngine.Object.FindFirstObjectByType<BeachGame>();Require(game!=null&&game.shadowHarbor!=null,"Prepared workshop is available");
                Check(game);report.passed=true;
                Debug.Log("BEACH_WORKSHOP_FOLLOWUP_PASS shade="+report.shadeSamples+" receiver="+report.receiverRays+" placements="+report.umbrellaPlacements);
            }
            catch(Exception error){report.failure=error.ToString();throw;}
            finally
            {
                Physics.queriesHitBackfaces=backfaces;Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
                EditorSceneManager.OpenScene(scene,OpenSceneMode.Single);
            }
        }
        static bool LitByRoof(Vector3 point,MeshCollider[] roofs)
        {var ray=new Ray(point+BeachLighting.ToSun*.035f,BeachLighting.ToSun);return roofs.Any(c=>c.Raycast(ray,out _,100));}
        static void Check(BeachGame game)
        {
            var harbor=game.shadowHarbor;CheckWorkshopSign(harbor);
            var labels=harbor.GetComponentsInChildren<BeachLabel>(true);
            Require(!labels.Any(l=>l.caption=="A · 선체"||l.caption=="B · 차양"),"Both former part labels are absent");
            Require(!harbor.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="목재 안내판 · 선체 부품 표찰"||t.name=="목재 안내판 · 차양 부품 표찰"),"Both timber part signs are absent");
            Require(harbor.Pieces.Length==2&&harbor.Pieces.All(p=>p!=null&&p.gameObject.activeInHierarchy&&p.GetComponentsInChildren<MeshFilter>().Any(m=>m.sharedMesh!=null)),"Real hull and canopy pieces remain playable");
            var shelters=harbor.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Beach resort parasol · 그림자 제작소 작업 쉼터")).ToArray();
            Require(shelters.Length==3,"Three supported resort canopies serve the workspace");
            Require(shelters.All(t=>Mathf.Abs(t.position.y-6.2f)<.002f),"Art preparation preserves the authored 6.2m canopy peak");
            var roofs=shelters.SelectMany(s=>s.GetComponentsInChildren<MeshCollider>()).Where(c=>c.enabled&&c.gameObject.activeInHierarchy).ToArray();
            Require(roofs.Length>=3,"Prepared real umbrella fabric and support colliders exist");
            foreach(var shelter in shelters)
            {
                var cloth=shelter.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="ToonTastic Umbrella C shelter canopy");
                Require(cloth.enabled&&cloth.shadowCastingMode==ShadowCastingMode.TwoSided,"Acquired visible fabric casts the real working shade");
                Require(cloth.bounds.min.y>5.35f,"Enlarged piece headroom clears the cloth edge");
            }
            // Original native route points plus the previously exposed B-side.
            var work=new List<Vector3>();foreach(float x in new[]{0f,2f,4f,6f,8f,9.5f,10.4f,12f})work.Add(new Vector3(x,.105f,49.3f));
            foreach(var p in new[]{new Vector3(10.6f,.025f,50.2f),new Vector3(11.9f,.025f,50.2f),new Vector3(12.6f,.025f,49.8f),new Vector3(12.6f,.025f,50.2f),new Vector3(7.4f,.025f,50.2f)})work.Add(p);
            foreach(var p in work){Require(LitByRoof(p,roofs),"Real fabric shades working point "+p);report.shadeSamples++;}
            foreach(float x in new[]{0f,2f,4f,6f,8f,9.5f,10.4f,12f})
            {
                Vector3 feet=new Vector3(x,.105f,49.3f);
                var blockers=Physics.OverlapCapsule(feet+Vector3.up*.31f,feet+Vector3.up*1.51f,.29f,BeachWorld.PhysicalMask,QueryTriggerInteraction.Ignore)
                    .Where(c=>c!=game.controller).ToArray();
                Require(blockers.Length==0,"Operator approach remains clear at x="+x+(blockers.Length==0?string.Empty:" obstacle="+blockers[0].name));report.standingChecks++;
            }
            foreach(var sample in harbor.samples)
            {
                Vector3 p=harbor.target.TransformPoint(new Vector3(sample.point.x,sample.point.y,0));
                Require(!LitByRoof(p,roofs),"Fixed work shade does not blanket a receiver probe at "+sample.point);report.receiverRays++;
            }
            // Diagnose the old synthetic row separately: 49.2 lies south of the
            // pieces' actual starting feet at 50.2. A yawed large B extends into
            // the previous zone there, even though the real home volume is free.
            var bPiece=harbor.Pieces[1];
            Vector3 diagnosticPosition=bPiece.transform.position,diagnosticScale=bPiece.transform.localScale;
            try
            {
                bPiece.transform.localScale=Vector3.one*1.65f;bPiece.transform.position=new Vector3(bPiece.homePosition.x,0,49.2f);Physics.SyncTransforms();
                bPiece.transform.position+=Vector3.up*(.086f-bPiece.WorldBounds.min.y);Physics.SyncTransforms();
                report.priorSouthFixture=Probe(game,bPiece);
            }
            finally{bPiece.transform.position=diagnosticPosition;bPiece.transform.localScale=diagnosticScale;Physics.SyncTransforms();}
            // Verify the actual newly authored home working areas at both a
            // useful enlarged size and the full authored 1.9 maximum, with real
            // side/front movement space. Do not reduce size or relax zone rules.
            foreach(var piece in harbor.Pieces)
            {
                Vector3 savedPosition=piece.transform.position,savedScale=piece.transform.localScale;Quaternion savedRotation=piece.transform.rotation;
                try
                {
                    foreach(float scale in new[]{1.65f,1.9f})foreach(var offset in new[]{Vector3.zero,new Vector3(-.3f,0,-.2f),new Vector3(.3f,0,.2f)})
                    {
                        Vector3 centre=new Vector3(piece.homePosition.x,0,piece.homePosition.z)+offset;
                        float floor=GroundAt(centre);
                        piece.transform.localScale=Vector3.one*scale;piece.transform.position=centre;Physics.SyncTransforms();
                        piece.transform.position+=Vector3.up*(floor+.006f-piece.WorldBounds.min.y);Physics.SyncTransforms();
                        var beforeSupport=Probe(game,piece);var support=PlaceOnFootprintSupport(piece);
                        var result=Probe(game,piece);result.centreGroundY=floor;result.supportY=support.height;result.supportHits=support.hits.ToArray();
                        result.preSupportAllowed=beforeSupport.allowed;result.preSupportOverlaps=beforeSupport.overlaps;report.placementProbes.Add(result);
                        if(!beforeSupport.allowed&&result.allowed&&support.height>floor+.01f)report.stepContactsResolved++;
                        Require(Mathf.Abs(piece.WorldBounds.min.y-support.height-.006f)<.0005f,"Actual lowest feet clear the measured highest support by 6mm");
                        Require(result.allowed,"Large source fits its real home work area: "+piece.title+" scale="+scale+
                            " centre="+centre+" bounds="+result.boundsMin+".."+result.boundsMax+
                            " zone="+result.zoneNear+".."+result.zoneFar+" reason="+result.reason+" overlaps="+string.Join("; ",result.overlaps));report.largePieceChecks++;
                    }
                }
                finally{piece.transform.SetPositionAndRotation(savedPosition,savedRotation);piece.transform.localScale=savedScale;Physics.SyncTransforms();}
            }
            Require(report.stepContactsResolved>0,"Measured foot support resolves the real boardwalk-edge overlap without changing placement rules");
            // The existing movable umbrella can also be placed on the actual
            // B-side sand with normal zone/volume validation; no rule is bypassed.
            var umbrella=game.props.Single(p=>p.title=="03 · 제작대 파라솔");
            Vector3 oldPosition=umbrella.transform.position,oldScale=umbrella.transform.localScale;Quaternion oldRotation=umbrella.transform.rotation;
            try
            {
                foreach(float scale in new[]{.8f,1f})
                {
                    umbrella.transform.localScale=Vector3.one*scale;umbrella.transform.SetPositionAndRotation(new Vector3(12f,0,50f),Quaternion.identity);Physics.SyncTransforms();
                    float floor=GroundAt(umbrella.transform.position);umbrella.transform.position+=Vector3.up*(floor+.006f-umbrella.WorldBounds.min.y);Physics.SyncTransforms();
                    var beforeSupport=Probe(game,umbrella);var support=PlaceOnFootprintSupport(umbrella);
                    var umbrellaProbe=Probe(game,umbrella);umbrellaProbe.centreGroundY=floor;umbrellaProbe.supportY=support.height;umbrellaProbe.supportHits=support.hits.ToArray();
                    umbrellaProbe.preSupportAllowed=beforeSupport.allowed;umbrellaProbe.preSupportOverlaps=beforeSupport.overlaps;
                    report.placementProbes.Add(umbrellaProbe);bool allowed=umbrellaProbe.allowed;string reason=umbrellaProbe.reason;
                    if(!allowed)report.rejectedCandidates.Add("scale="+scale+" reason="+reason);
                    Require(allowed,"Movable umbrella fits B-side ground using ordinary placement, scale="+scale+" bounds="+umbrellaProbe.boundsMin+".."+umbrellaProbe.boundsMax+" reason="+reason);report.umbrellaPlacements++;
                }
            }
            finally{umbrella.transform.SetPositionAndRotation(oldPosition,oldRotation);umbrella.transform.localScale=oldScale;Physics.SyncTransforms();}
        }
        static Bounds LetterBoundsInBoard(Renderer letters,Transform board)
        {
            Bounds local=letters.localBounds,result=new Bounds();bool first=true;
            foreach(float x in new[]{local.min.x,local.max.x})foreach(float y in new[]{local.min.y,local.max.y})foreach(float z in new[]{local.min.z,local.max.z})
            {
                Vector3 point=board.InverseTransformPoint(letters.transform.TransformPoint(new Vector3(x,y,z)));
                if(first){result=new Bounds(point,Vector3.zero);first=false;}else result.Encapsulate(point);
            }
            return result;
        }
        static bool FitsWoodFace(Renderer letters,Transform board)
        {
            Bounds ink=LetterBoundsInBoard(letters,board),face=board.GetComponent<MeshFilter>().sharedMesh.bounds;
            Vector3 scale=board.lossyScale;
            float marginX=.03f/Mathf.Abs(scale.x),marginY=.03f/Mathf.Abs(scale.y);
            // All real glyph corners must sit inside the board and just in
            // front of its negative-Z face, rather than floating behind/above it.
            float nearestGap=(face.min.z-ink.max.z)*Mathf.Abs(scale.z);
            float furthestGap=(face.min.z-ink.min.z)*Mathf.Abs(scale.z);
            return ink.size.x>0&&ink.size.y>0&&ink.min.x>=face.min.x+marginX&&ink.max.x<=face.max.x-marginX
                &&ink.min.y>=face.min.y+marginY&&ink.max.y<=face.max.y-marginY
                &&nearestGap>=.004f&&furthestGap<=.030f;
        }
        static bool CreamInk(BeachLabel label)
        {
            Color expected=new Color(.98f,.93f,.78f);
            var mesh=label.GetComponent<TextMesh>();if(mesh==null)return false;
            // TextMesh may quantize its rendered vertex color to 8-bit channels.
            const float tolerance=1f/255f+.0001f;
            return new[]{label.color,mesh.color}.All(c=>Mathf.Abs(c.r-expected.r)<tolerance&&Mathf.Abs(c.g-expected.g)<tolerance
                &&Mathf.Abs(c.b-expected.b)<tolerance&&Mathf.Abs(c.a-expected.a)<tolerance);
        }
        static void CheckWorkshopSign(BeachShadowHarbor harbor)
        {
            var signs=harbor.target.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="목재 안내판 · 그림자 배 제작소").ToArray();
            Require(signs.Length==1,"Prepared workshop keeps one nested timber instruction sign");
            var sign=signs[0];var board=sign.Find("날씨에 바랜 목재판");
            Require(board!=null&&board.GetComponent<MeshFilter>()!=null&&board.GetComponent<MeshFilter>().sharedMesh!=null,
                "Workshop lettering has an actual prepared timber face");
            var title=sign.GetComponentsInChildren<BeachLabel>(true).Single(l=>l.caption=="그림자 배 제작소");
            var body=sign.GetComponentsInChildren<BeachLabel>(true).Single(l=>l.caption=="선체와 차양 그림자를 맞춰\n배를 완성하세요");
            var start=typeof(BeachLabel).GetMethod("Start",BindingFlags.Instance|BindingFlags.NonPublic);
            foreach(var label in new[]{title,body})if(label.GetComponent<TextMesh>()==null)start.Invoke(label,null);
            foreach(var label in new[]{title,body})
            {
                var mesh=label.GetComponent<TextMesh>();var renderer=label.GetComponent<Renderer>();
                Require(mesh!=null&&renderer!=null,"Workshop sign creates real glyph geometry");
                Font expected=label==title?BeachWoodSign.BoldFont:BeachWoodSign.BodyFont;
                Require(expected!=null&&label.fontOverride==expected&&mesh.font==expected,"Prepared workshop retains its bundled title/body Hangul font");
                Require(CreamInk(label),"Prepared workshop label and glyphs retain the selected cream paint");
                Require(Vector3.Dot(label.transform.forward,board.forward)>.999f,"Workshop glyphs face the timber front");
                Bounds bounds=LetterBoundsInBoard(renderer,board);Bounds face=board.GetComponent<MeshFilter>().sharedMesh.bounds;
                report.signText.Add(new SignTextEvidence{caption=label.caption,boardLocalMin=bounds.min,boardLocalMax=bounds.max,color=label.color,
                    frontGap=(face.min.z-bounds.max.z)*Mathf.Abs(board.lossyScale.z)});
                Require(FitsWoodFace(renderer,board),"All prepared glyph corners fit inside and in front of the workshop wood face: "+label.caption.Replace('\n',' '));
                report.signLabels++;
            }
            Require(LetterBoundsInBoard(title.GetComponent<Renderer>(),board).min.y>LetterBoundsInBoard(body.GetComponent<Renderer>(),board).max.y,
                "Workshop title and instruction have separate nonoverlapping rows");
            // Reproduce the audited stale editor overrides. The same geometric
            // and paint predicates must reject them, then restore the real sign.
            Vector3 saved=title.transform.localPosition;
            try
            {
                title.transform.localPosition=new Vector3(0,1.99f,.11f);
                Require(!FitsWoodFace(title.GetComponent<Renderer>(),board),"Regression fixture rejects the old table-relative title outside its nested sign");report.signRegressionCases++;
                title.transform.localPosition=new Vector3(saved.x,saved.y,.11f);
                Require(!FitsWoodFace(title.GetComponent<Renderer>(),board),"Regression fixture rejects lettering behind the wood board");report.signRegressionCases++;
            }
            finally{title.transform.localPosition=saved;}
            Color labelColor=body.color,meshColor=body.GetComponent<TextMesh>().color;
            try
            {
                body.color=body.GetComponent<TextMesh>().color=new Color(.12f,.28f,.29f);
                Require(!CreamInk(body),"Regression fixture rejects the old dark teal instruction override");report.signRegressionCases++;
            }
            finally{body.color=labelColor;body.GetComponent<TextMesh>().color=meshColor;}
        }
        sealed class SupportSurface{public float height=float.NegativeInfinity;public List<string> hits=new List<string>();}
        static SupportSurface PlaceOnFootprintSupport(BeachProp piece)
        {
            var support=new SupportSurface();float bottom=piece.WorldBounds.min.y;
            foreach(var part in piece.parts)
            {
                if(part==null||!part.enabled||part.isTrigger||part.bounds.min.y>bottom+.015f)continue;
                Vector3 scale=part.transform.lossyScale;
                Vector3 half=Vector3.Scale(part.size,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)))*.5f;
                // The fixture pieces are yawed upright. Sweep each real lowest
                // foot's own oriented XZ rectangle, not the whole silhouette or
                // just the prop centre, down onto actual horizontal static tops.
                Vector3 centre=part.transform.TransformPoint(part.center);centre.y=.8f;
                Quaternion yaw=Quaternion.Euler(0,part.transform.eulerAngles.y,0);
                foreach(var hit in Physics.BoxCastAll(centre,new Vector3(Mathf.Max(.001f,half.x),.002f,Mathf.Max(.001f,half.z)),Vector3.down,yaw,2,BeachWorld.PhysicalMask,QueryTriggerInteraction.Ignore))
                {
                    if(hit.normal.y<.95f||hit.collider.GetComponentInParent<BeachProp>()!=null||hit.collider.GetComponent<CharacterController>()!=null)continue;
                    support.height=Mathf.Max(support.height,hit.point.y);
                    support.hits.Add(part.name+" -> "+hit.collider.name+" y="+hit.point.y+" point="+hit.point);
                }
            }
            Require(!float.IsNegativeInfinity(support.height),"Real horizontal support exists beneath the lowest foot footprints");
            piece.transform.position+=Vector3.up*(support.height+.006f-bottom);Physics.SyncTransforms();return support;
        }
        static PlacementProbe Probe(BeachGame game,BeachProp piece)
        {
            bool allowed=game.ValidPlacement(piece,out var reason);var bounds=piece.WorldBounds;
            var overlaps=new List<string>();
            foreach(var part in piece.parts)
            {
                Vector3 half=Vector3.Scale(part.size,part.transform.lossyScale)*.5f;
                half=new Vector3(Mathf.Abs(half.x),Mathf.Abs(half.y),Mathf.Abs(half.z));
                foreach(var other in Physics.OverlapBox(part.transform.TransformPoint(part.center),Vector3.Max(Vector3.one*.001f,half-Vector3.one*.001f),part.transform.rotation,BeachWorld.PhysicalMask,QueryTriggerInteraction.Ignore))
                {
                    var owner=other.GetComponentInParent<BeachProp>();if(owner==piece)continue;
                    overlaps.Add(part.name+" -> "+(other.transform.parent!=null?other.transform.parent.name+"/":string.Empty)+other.name+
                        " ["+other.GetType().Name+"] owner="+(owner!=null?owner.title:"static")+" bounds="+other.bounds.min+".."+other.bounds.max);
                }
            }
            var groundHits=Physics.RaycastAll(new Vector3(bounds.center.x,1,bounds.center.z),Vector3.down,2,BeachWorld.PhysicalMask,QueryTriggerInteraction.Ignore)
                .Where(h=>h.normal.y>.7f&&h.collider.GetComponentInParent<BeachProp>()==null&&h.collider.GetComponent<CharacterController>()==null)
                .OrderBy(h=>h.distance).Select(h=>h.collider.name+" y="+h.point.y+" bounds="+h.collider.bounds.min+".."+h.collider.bounds.max).ToArray();
            return new PlacementProbe{piece=piece.title,scale=piece.transform.localScale.x,position=piece.transform.position,
                boundsMin=bounds.min,boundsMax=bounds.max,zoneNear=BeachWorld.ZoneNear[piece.zone],zoneFar=BeachWorld.ZoneFar[piece.zone],allowed=allowed,reason=reason,
                overlaps=overlaps.Distinct().ToArray(),groundRayHits=groundHits};
        }
        static float GroundAt(Vector3 point)
        {
            var hits=Physics.RaycastAll(new Vector3(point.x,1,point.z),Vector3.down,2,BeachWorld.PhysicalMask,QueryTriggerInteraction.Ignore)
                .Where(h=>h.normal.y>.7f&&h.collider.GetComponentInParent<BeachProp>()==null&&h.collider.GetComponent<CharacterController>()==null).OrderBy(h=>h.distance).ToArray();
            Require(hits.Length>0,"Real ground exists in the enlarged piece working area");return hits[0].point.y;
        }
    }
}