using System;
using UnityEngine;

namespace ShadeLink.Gallery
{
    // Uses the same bronze texture and bundled typefaces as the artwork labels.
    // Decorative only: plaques never add a gameplay collision surface.
    public sealed class GalleryMuseumPlaque : MonoBehaviour
    {
        public string title, body;
        public Vector2 dimensions;
        public static Transform Create(Transform parent, string name, Vector3 at,
            Vector2 size, string title, string body = null,
            float titleSize = .12f, float bodySize = .075f,
            GalleryConceptArchitecture.Palette palette = null)
        {
            if (parent == null || size.x <= .12f || size.y <= .08f)
                throw new ArgumentException("A museum plaque needs a parent and usable dimensions.");
            var p = palette ?? ExistingPalette();
            var root = new GameObject(name).transform;
            root.SetParent(parent, false); root.localPosition = at;
            var plaque = root.gameObject.AddComponent<GalleryMuseumPlaque>();
            plaque.title = title ?? ""; plaque.body = body ?? ""; plaque.dimensions = size;
            GalleryConceptArchitecture.Block(root, "Cut bronze plaque rim", new Vector3(0,0,.004f),
                new Vector3(size.x+.024f,size.y+.024f,.026f), p.plaqueEdge, .007f);
            GalleryConceptArchitecture.Block(root, "Satin brushed bronze inscription face", new Vector3(0,0,-.007f),
                new Vector3(size.x,size.y,.018f), p.plaque, .004f);
            bool hasTitle = !string.IsNullOrEmpty(title), hasBody = !string.IsNullOrEmpty(body);
            if (hasTitle) Letter(root, title, hasBody ? size.y*.24f : 0,
                Mathf.Min(titleSize,size.y/(Mathf.Max(1,title.Split('\n').Length)*1.35f)), size.x-.12f, true);
            if (hasBody)
            {
                if (hasTitle) GalleryConceptArchitecture.Block(root, "Engraved inscription divider",
                    new Vector3(0, size.y*.015f, -.019f), new Vector3(size.x-.16f,.0025f,.001f), p.plaqueLetter,.0003f);
                Letter(root,body,hasTitle ? -size.y*.23f : 0,
                    Mathf.Min(bodySize,size.y/(Mathf.Max(1,body.Split('\n').Length)*1.4f)),size.x-.12f,false);
            }
            return root;
        }
        static void Letter(Transform root,string caption,float y,float size,float width,bool title)
        {
            var child = new GameObject(title ? "Museum plaque title" : "Museum plaque body");
            child.transform.SetParent(root,false); child.transform.localPosition = new Vector3(0,y,-.022f);
            var label = child.AddComponent<GalleryLabel>();
            label.caption=caption; label.size=size; label.maximumWidth=width;
            label.color=title ? new Color(.96f,.87f,.68f) : new Color(.90f,.81f,.65f);
            label.fontOverride=Resources.Load<Font>("MuseumTypography/NanumMyeongjo-"+(title?"Bold":"Regular"));
            if(label.fontOverride==null)throw new InvalidOperationException("Bundled museum inscription font missing.");
        }
        static GalleryConceptArchitecture.Palette ExistingPalette()
        {
            var p=new GalleryConceptArchitecture.Palette { assets=GalleryWorld.Materials };
            foreach(var material in GalleryWorld.Materials)
            {
                if(material==null)continue;
                if(material.name=="Museum plaque · satin brushed bronze")p.plaque=material;
                else if(material.name=="Museum plaque · cut bronze bevel")p.plaqueEdge=material;
                else if(material.name=="Museum plaque · ivory inlay")p.plaqueLetter=material;
            }
            if(p.plaque==null||p.plaqueEdge==null||p.plaqueLetter==null)
                GalleryConceptArchitecture.PlaqueMaterials(p);
            return p;
        }
    }
}
