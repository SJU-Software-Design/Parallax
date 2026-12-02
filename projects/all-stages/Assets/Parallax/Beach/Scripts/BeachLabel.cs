using UnityEngine;

namespace ShadeLink.Beach
{
    public sealed class BeachLabel : MonoBehaviour
    {
        public string caption;
        public float size=.22f;
        public Color color=Color.white;
        public FontStyle style=FontStyle.Normal;
        public Font fontOverride;
        public float maximumWidth,maximumHeight;
        Material ownedMaterial;
        void Start()
        {
            var font=fontOverride!=null?fontOverride:FindFirstObjectByType<BeachGame>().font;
            font.RequestCharactersInTexture(caption??string.Empty,96,style);
            var text=gameObject.AddComponent<TextMesh>();text.text=caption;text.font=font;text.fontSize=96;
            text.characterSize=size/10;text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;text.color=color;text.fontStyle=style;
            text.lineSpacing=1.12f;
            Bounds bounds=GetComponent<Renderer>().localBounds;float fit=1;
            if(maximumWidth>0&&bounds.size.x>maximumWidth)fit=Mathf.Min(fit,maximumWidth/bounds.size.x);
            if(maximumHeight>0&&bounds.size.y>maximumHeight)fit=Mathf.Min(fit,maximumHeight/bounds.size.y);
            text.characterSize*=fit;
            ownedMaterial=new Material(Shader.Find("ShadeLink/WorldText"));ownedMaterial.mainTexture=font.material.mainTexture;
            var renderer=GetComponent<MeshRenderer>();renderer.sharedMaterial=ownedMaterial;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            Font.textureRebuilt+=UpdateFont;
        }
        void UpdateFont(Font font)
        {
            // An inactive label initialized by an Editor fixture may never receive
            // OnDestroy. A retained font callback must release its own resources.
            if(this==null){ReleaseFontResources();return;}
            var mesh=GetComponent<TextMesh>();if(mesh!=null&&font==mesh.font&&ownedMaterial!=null)ownedMaterial.mainTexture=font.material.mainTexture;
        }
        void OnDestroy(){ReleaseFontResources();}
        void ReleaseFontResources()
        {
            Font.textureRebuilt-=UpdateFont;
            var material=ownedMaterial;ownedMaterial=null;
            if(material!=null){if(Application.isPlaying)Destroy(material);else DestroyImmediate(material);}
        }
    }
}