using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShadeLink.Beach
{
    // Shared physical wood/paint language for the beach's environmental labels.
    // Decorative boards have no colliders or puzzle-shadow proxies, so the
    // new lettering never obstructs walking, placement, or shadow matching.
    public static class BeachWoodSign
    {
        static Material timber,metal;
        public static Font BoldFont=>Resources.Load<Font>("HelpHudFonts/NotoSansKR-Bold");
        public static Font BodyFont=>Resources.Load<Font>("HelpHudFonts/NotoSansKR-Regular");
        static Material Timber()
        {
            if(timber!=null)return timber;
            timber=new Material(Shader.Find("Parallax/BeachSurface")){name="Beach sign · weathered timber",color=new Color(.52f,.34f,.19f)};
            timber.SetFloat("_Glossiness",.24f);BeachWorld.Materials.Add(timber);return timber;
        }
        static Material Metal()
        {
            if(metal!=null)return metal;
            metal=new Material(Shader.Find("Parallax/BeachSurface")){name="Beach sign · iron fasteners",color=new Color(.18f,.19f,.17f)};
            metal.SetFloat("_Metallic",.65f);metal.SetFloat("_Glossiness",.25f);BeachWorld.Materials.Add(metal);return metal;
        }
        static GameObject Part(string name,Transform parent,Vector3 at,Vector3 size,Material material)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=at;go.transform.localScale=size;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            var r=go.GetComponent<Renderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;return go;
        }
        static BeachLabel Words(Transform parent,string text,Vector3 at,float size,float width,float height,bool title)
        {
            var go=new GameObject(title?"목재 표지 제목":"목재 표지 설명");go.transform.SetParent(parent,false);go.transform.localPosition=at;
            var label=go.AddComponent<BeachLabel>();label.caption=text;label.size=size;label.color=new Color(.98f,.93f,.78f);
            label.fontOverride=title?BoldFont:BodyFont;
            if(label.fontOverride==null)throw new InvalidOperationException("Bundled Noto Sans KR beach sign font is missing.");
            label.maximumWidth=width;label.maximumHeight=height;return label;
        }
        public static Transform Build(Transform parent,string name,string title,string body,Vector3 at,Quaternion rotation,
            float width,float height,float titleSize=.15f,float bodySize=.10f,float postHeight=0)
        {
            var sign=new GameObject("목재 안내판 · "+name).transform;sign.SetParent(parent,false);sign.localPosition=at;sign.localRotation=rotation;
            Part("날씨에 바랜 목재판",sign,Vector3.zero,new Vector3(width,height,.085f),Timber());
            // Shallow end grain and two dark seams retain the simple authored
            // timber shape while the existing BeachWoodAssets PBR adds grain.
            foreach(float y in new[]{-height*.5f+.025f,height*.5f-.025f})
                Part("목재판 가장자리",sign,new Vector3(0,y,-.046f),new Vector3(width-.03f,.012f,.008f),Metal());
            foreach(float x in new[]{-width*.5f+.07f,width*.5f-.07f})foreach(float y in new[]{-height*.5f+.065f,height*.5f-.065f})
            {
                var pin=GameObject.CreatePrimitive(PrimitiveType.Sphere);pin.name="목재판 고정 못";pin.transform.SetParent(sign,false);pin.transform.localPosition=new Vector3(x,y,-.053f);pin.transform.localScale=new Vector3(.035f,.035f,.015f);
                UnityEngine.Object.DestroyImmediate(pin.GetComponent<Collider>());var r=pin.GetComponent<Renderer>();r.sharedMaterial=Metal();r.shadowCastingMode=ShadowCastingMode.Off;
            }
            if(postHeight>0)foreach(float x in new[]{-width*.36f,width*.36f})
                Part("목재 안내판 지지대",sign,new Vector3(x,height*.5f+.035f-postHeight*.5f,.062f),new Vector3(.075f,postHeight,.075f),Timber());
            bool hasBody=!string.IsNullOrWhiteSpace(body);
            Words(sign,title,new Vector3(0,hasBody?height*.20f:0,-.055f),titleSize,width-.23f,hasBody?height*.38f:height-.12f,true);
            if(hasBody)Words(sign,body,new Vector3(0,-height*.20f,-.055f),bodySize,width-.23f,height*.37f,false);
            return sign;
        }
    }
}