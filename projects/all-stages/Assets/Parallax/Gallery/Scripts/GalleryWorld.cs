using System.Collections.Generic;
using UnityEngine;

namespace ShadeLink.Gallery
{
    public static class GalleryWorld
    {
        public const float Width = 28, Length = 54;
        public static readonly Vector3 OrcusDemoStart = new Vector3(0,4.2f,49.0f);
        public static readonly Vector3[] Checkpoints = { new Vector3(0,0,4.2f), new Vector3(0,0,16.5f), new Vector3(0,0,29), new Vector3(0,0,43.1f) };
        public static readonly string[] Titles = { "01  명화가 만드는 그늘", "02  빛을 꺾는 거울", "03  시점과 그림자의 전시", "04  오르쿠스의 입 안으로" };
        public static readonly List<Material> Materials = new List<Material>();
    }
}
