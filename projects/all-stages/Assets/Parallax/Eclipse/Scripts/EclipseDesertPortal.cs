using UnityEngine;
using UnityEngine.Rendering;

namespace ShadeLink.Eclipse
{
    // The same destination is used for the live window and for traversal.
    [DefaultExecutionOrder(100)]
    public sealed class EclipseDesertPortal : MonoBehaviour
    {
        const int PreviewLayer = 28;
        const float WindowHeight = 2.75f;
        static readonly Vector3 Origin = new Vector3(5000, -1000, 5000);
        Camera source, preview;
        GameObject stage, cameraObject, window;
        RenderTexture target;
        Material terrainMaterial, planetMaterial, skyMaterial, windowMaterial;
        Mesh duneMesh, planetMesh;
        MeshCollider ground;
        bool removedPreviewLayer, layerConfigured, entered;
        Color originalBackground;
        CameraClearFlags originalClearFlags;
        public bool Ready => enabled && source != null && window != null && ground != null;
        public bool ReachedEnding(Vector3 position) => entered && position.z >= Origin.z + 30f;

        public void Configure(Camera sourceCamera)
        {
            source = sourceCamera;
            var terrainShader = Resources.Load<Shader>("Eclipse/Selected/EclipseDesertVertex");
            var windowShader = Resources.Load<Shader>("Eclipse/Selected/EclipseDesertWindow");
            if (source == null || terrainShader == null || windowShader == null)
            {
                Debug.LogWarning("ECLIPSE_DESERT_PORTAL: missing camera or shaders; using white opening.");
                enabled = false;
                return;
            }
            stage = new GameObject("EXIT / render-only white desert");
            stage.transform.position = Origin;
            stage.layer = PreviewLayer;
            var skyShader = Resources.Load<Shader>("Eclipse/Selected/EclipseDesertSky");
            if (skyShader != null)
            {
                skyMaterial = new Material(skyShader) { name = "EXIT / mint and peach sky" };
                var sky = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sky.name = "EXIT / distant gradient sky";
                sky.layer = PreviewLayer;
                sky.transform.SetParent(stage.transform, false);
                sky.transform.localScale = Vector3.one * 1500f;
                var skyCollider = sky.GetComponent<Collider>();
                if (skyCollider != null) { skyCollider.enabled = false; Destroy(skyCollider); }
                var skyRenderer = sky.GetComponent<Renderer>();
                skyRenderer.sharedMaterial = skyMaterial;
                skyRenderer.shadowCastingMode = ShadowCastingMode.Off;
                skyRenderer.receiveShadows = false;
            }
            else Debug.LogWarning("ECLIPSE_DESERT_PORTAL: sky shader missing; using solid mint sky.");
            terrainMaterial = new Material(terrainShader) { name = "EXIT / pastel desert" };
            var sand = Resources.Load<Texture2D>("Eclipse/Selected/Ground092A_Sand");
            if (sand != null)
            {
                sand.wrapMode = TextureWrapMode.Repeat;
                sand.anisoLevel = 8;
                terrainMaterial.SetTexture("_SandTex", sand);
            }
            else Debug.LogWarning("ECLIPSE_DESERT_PORTAL: sand texture missing; using plain dunes.");
            planetMaterial = new Material(terrainShader) { name = "EXIT / pearly moon" };
            planetMaterial.SetFloat("_SurfaceType", 1);
            duneMesh = MakeDunes();
            ground = AddMesh("White dunes", duneMesh).AddComponent<MeshCollider>();
            ground.sharedMesh = duneMesh;
            ground.enabled = false;
            planetMesh = MakePlanet();
            AddMesh("Distant pale planet", planetMesh).GetComponent<Renderer>().sharedMaterial = planetMaterial;

            cameraObject = new GameObject("EXIT / desert preview camera");
            preview = cameraObject.AddComponent<Camera>();
            preview.enabled = false;
            preview.clearFlags = CameraClearFlags.SolidColor;
            preview.backgroundColor = new Color(.68f, .84f, .84f, 1);
            preview.cullingMask = 1 << PreviewLayer;
            preview.nearClipPlane = .045f;
            preview.farClipPlane = 1200;
            preview.allowHDR = false;
            preview.allowMSAA = false;
            preview.renderingPath = RenderingPath.Forward;
            preview.useOcclusionCulling = false;
            target = new RenderTexture(256, 768, 24, RenderTextureFormat.ARGB32)
            {
                name = "EXIT / live desert view", filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp, antiAliasing = 1
            };
            target.Create();
            if (!target.IsCreated())
            {
                Debug.LogWarning("ECLIPSE_DESERT_PORTAL: render texture unavailable; using white opening.");
                enabled = false;
                return;
            }
            preview.targetTexture = target;
            windowMaterial = new Material(windowShader) { name = "EXIT / desert window", mainTexture = target };
            window = GameObject.CreatePrimitive(PrimitiveType.Quad);
            window.name = "EXIT / non-colliding desert window";
            window.transform.SetParent(transform, false);
            window.transform.localPosition = new Vector3(EclipseFinaleWorld.DoorX,
                EclipseFinaleWorld.DoorBottom + EclipseFinaleWorld.DoorHeight * .5f, -.003f);
            window.transform.localScale = new Vector3(EclipseFinaleWorld.DoorWidth, EclipseFinaleWorld.DoorHeight, 1);
            var col = window.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }
            var renderer = window.GetComponent<Renderer>();
            renderer.sharedMaterial = windowMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            removedPreviewLayer = (source.cullingMask & (1 << PreviewLayer)) != 0;
            layerConfigured = true;
            source.cullingMask &= ~(1 << PreviewLayer);
            RenderWindow();
            var white = transform.Find("White void / no collision");
            if (white != null) white.gameObject.SetActive(false);
        }

        GameObject AddMesh(string name, Mesh mesh)
        {
            var node = new GameObject(name);
            node.layer = PreviewLayer;
            node.transform.SetParent(stage.transform, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = terrainMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return node;
        }

        public Vector3 Enter()
        {
            entered = true;
            originalBackground = source.backgroundColor;
            originalClearFlags = source.clearFlags;
            source.clearFlags = CameraClearFlags.SolidColor;
            source.backgroundColor = preview.backgroundColor;
            source.cullingMask |= 1 << PreviewLayer;
            ground.enabled = true;
            window.SetActive(false);
            // Keep the opening centered on the path; the sign remains standing behind the player.
            transform.SetPositionAndRotation(Origin + new Vector3(-EclipseFinaleWorld.DoorX * transform.localScale.x, -.25f, 0), Quaternion.identity);
            Physics.SyncTransforms();
            return Origin + new Vector3(0, .3f, 2.5f);
        }

        public void ResetToPreview()
        {
            if (!entered) return;
            entered = false;
            source.backgroundColor = originalBackground;
            source.clearFlags = originalClearFlags;
            source.cullingMask &= ~(1 << PreviewLayer);
            ground.enabled = false;
            window.SetActive(true);
        }

        static Mesh MakeDunes()
        {
            const int nx = 100, nz = 120;
            var vertices = new Vector3[(nx + 1) * (nz + 1)];
            var colors = new Color[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[nx * nz * 6];
            int ti = 0;
            for (int z = 0; z <= nz; z++)
            for (int x = 0; x <= nx; x++)
            {
                float px = (x / (float)nx - .5f) * 180f;
                float pz = -50f + z / (float)nz * 250f;
                float fade = Mathf.SmoothStep(0, 1, Mathf.Clamp01(pz / 12f));
                float h = -.25f + fade * (1.5f * Mathf.Sin(px * .055f + pz * .15f) +
                    .9f * Mathf.Sin(px * .12f - pz * .075f) + .3f * Mathf.Sin(px * .24f + pz * .21f));
                int i = z * (nx + 1) + x;
                vertices[i] = new Vector3(px, h, pz);
                uv[i] = new Vector2(px, pz);
                float tone = Mathf.Clamp01(.88f + .055f * Mathf.Cos(px * .055f + pz * .15f) + h * .014f);
                colors[i] = new Color(tone * .91f, tone * .97f, tone, 1);
                if (x == nx || z == nz) continue;
                int a = i, b = i + nx + 1;
                triangles[ti++] = a; triangles[ti++] = b; triangles[ti++] = a + 1;
                triangles[ti++] = a + 1; triangles[ti++] = b; triangles[ti++] = b + 1;
            }
            var mesh = new Mesh { name = "EXIT / soft white dunes", vertices = vertices, colors = colors, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh MakePlanet()
        {
            const int segments = 96;
            var vertices = new Vector3[segments + 2];
            var colors = new Color[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 3];
            // A distant, oversized disc keeps the moon near the horizon with
            // much less apparent movement as the player crosses the desert.
            Vector3 center = new Vector3(0, 90, 360);
            vertices[0] = center;
            uv[0] = new Vector2(.5f, .5f);
            colors[0] = new Color(.83f, .92f, .91f, 1);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                vertices[i + 1] = center + new Vector3(Mathf.Cos(angle) * 108, Mathf.Sin(angle) * 108, 0);
                uv[i + 1] = new Vector2(.5f + .5f * Mathf.Cos(angle), .5f + .5f * Mathf.Sin(angle));
                float light = .5f + .5f * Mathf.Sin(angle);
                colors[i + 1] = Color.Lerp(new Color(.75f, .87f, .87f), new Color(.95f, .98f, .97f), light * .65f);
                if (i == segments) continue;
                triangles[i * 3] = 0; triangles[i * 3 + 1] = i + 1; triangles[i * 3 + 2] = i + 2;
            }
            var mesh = new Mesh { name = "EXIT / distant pale planet", vertices = vertices, colors = colors, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        void LateUpdate()
        {
            if (entered || source == null || preview == null || target == null) return;
            if (Vector3.Distance(source.transform.position, transform.position) < 60) RenderWindow();
        }

        void RenderWindow()
        {
            float ratio = WindowHeight / EclipseFinaleWorld.DoorHeight;
            Vector3 localEye = transform.InverseTransformPoint(source.transform.position);
            Vector3 eye = Origin + new Vector3((localEye.x - EclipseFinaleWorld.DoorX) * ratio,
                (localEye.y - EclipseFinaleWorld.DoorBottom) * ratio, Mathf.Min(localEye.z * ratio, -.12f));
            preview.transform.SetPositionAndRotation(eye, Quaternion.identity);
            float distance = Origin.z - eye.z, near = preview.nearClipPlane;
            float halfWidth = EclipseFinaleWorld.DoorWidth * ratio * .5f;
            float left = (Origin.x - halfWidth - eye.x) * near / distance;
            float right = (Origin.x + halfWidth - eye.x) * near / distance;
            float bottom = (Origin.y - eye.y) * near / distance;
            float top = (Origin.y + WindowHeight - eye.y) * near / distance;
            preview.projectionMatrix = Matrix4x4.Frustum(left, right, bottom, top, near, preview.farClipPlane);
            preview.Render();
        }

        void OnDestroy()
        {
            if (source != null)
            {
                if (entered) { source.backgroundColor = originalBackground; source.clearFlags = originalClearFlags; }
                if (layerConfigured)
                {
                    if (removedPreviewLayer) source.cullingMask |= 1 << PreviewLayer;
                    else source.cullingMask &= ~(1 << PreviewLayer);
                }
            }
            if (preview != null) preview.targetTexture = null;
            if (target != null) { target.Release(); Destroy(target); }
            if (stage != null) Destroy(stage);
            if (cameraObject != null) Destroy(cameraObject);
            if (terrainMaterial != null) Destroy(terrainMaterial);
            if (planetMaterial != null) Destroy(planetMaterial);
            if (skyMaterial != null) Destroy(skyMaterial);
            if (windowMaterial != null) Destroy(windowMaterial);
            if (duneMesh != null) Destroy(duneMesh);
            if (planetMesh != null) Destroy(planetMesh);
        }
    }
}
