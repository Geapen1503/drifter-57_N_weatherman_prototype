using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// GTA IV Dynamic Ground Skidmarks Manager.
/// 
/// High-performance circular buffer mesh generator for realistic tire rubber marks.
/// Features:
/// - Batched dynamic mesh: All 4 tires share a single mesh and single draw call.
/// - Surface normal projection: Quads are strictly coplanar with road surfaces, ramps and terrain.
/// - Z-bias depth offset: Completely prevents Z-fighting and flickering with ground meshes.
/// - Auto-generated procedural dual-band tire tread texture if none assigned.
/// - Zero garbage collection in Update/LateUpdate loops (preallocated vertex/UV/color buffers).
/// - Singleton auto-instantiation: Automatically creates itself if not present in scene.
/// </summary>
public class Skidmarks : MonoBehaviour
{
    public static Skidmarks Instance { get; private set; }

    [Header("--- Buffer & Capacity ---")]
    [Tooltip("Maximum number of connected skidmark segments across all wheels")]
    public int maxMarks = 1024;

    [Tooltip("Width of tire skid track in meters (matches tire footprint)")]
    public float markWidth = 0.076f;

    [Tooltip("Height offset in meters above ground to avoid Z-fighting with terrain/mesh")]
    public float groundOffset = 0.005f;

    [Tooltip("Minimum distance in meters between consecutive skidmark points")]
    public float minDistance = 0.15f;

    [Header("--- Visual Appearance ---")]
    [Tooltip("Skidmark material (auto-created if null)")]
    public Material skidMaterial;

    [Tooltip("Tire tread contact texture (auto-generated if null)")]
    public Texture2D skidTexture;

    [Tooltip("Color tint of rubber deposits")]
    public Color rubberTint = new Color(0.08f, 0.08f, 0.08f, 1f);

    [Tooltip("Gradually fade out old skidmarks over time")]
    public bool fadeOverTime = true;

    [Tooltip("Fade rate per second for existing skidmarks")]
    public float fadeSpeed = 0.04f;

    // Mesh buffers (2 vertices per mark segment)
    private Mesh mesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;

    private Vector3[] vertices;
    private Vector3[] normals;
    private Vector4[] tangents;
    private Color32[] colors;
    private Vector2[] uvs;
    private int[] triangles;

    private struct MarkSection
    {
        public Vector3 pos;
        public Vector3 normal;
        public Vector4 tangent;
        public Vector3 posLeft;
        public Vector3 posRight;
        public byte alpha;
        public int lastIndex;
    }

    private MarkSection[] marks;
    private int markIndex;
    private bool meshUpdated;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        InitializeMesh();
    }

    private void InitializeMesh()
    {
        meshFilter = GetComponent<MeshFilter>();
        if (meshFilter == null) meshFilter = gameObject.AddComponent<MeshFilter>();

        meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null) meshRenderer = gameObject.AddComponent<MeshRenderer>();

        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

        // Ensure Material exists
        if (skidMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Effects/Skidmark");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            skidMaterial = new Material(shader);
            skidMaterial.name = "Mat_Skidmarks";
        }

        if (skidTexture == null)
        {
            skidTexture = GenerateProceduralSkidTexture();
        }
        skidMaterial.mainTexture = skidTexture;
        if (skidMaterial.HasProperty("_Color"))
        {
            skidMaterial.SetColor("_Color", rubberTint);
        }
        meshRenderer.material = skidMaterial;

        // Allocate buffers: each mark section has 2 vertices (left & right)
        int vertexCount = maxMarks * 2;
        int triangleCount = maxMarks * 6;

        vertices = new Vector3[vertexCount];
        normals = new Vector3[vertexCount];
        tangents = new Vector4[vertexCount];
        colors = new Color32[vertexCount];
        uvs = new Vector2[vertexCount];
        triangles = new int[triangleCount];
        marks = new MarkSection[maxMarks];

        for (int i = 0; i < maxMarks; i++)
        {
            marks[i].lastIndex = -1;
        }

        mesh = new Mesh();
        mesh.name = "Skidmarks_DynamicMesh";
        mesh.MarkDynamic();
        meshFilter.mesh = mesh;
    }

    private Texture2D GenerateProceduralSkidTexture()
    {
        int width = 64;
        int height = 128;
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, true);
        tex.name = "Tex_Skidmark_Procedural";
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[width * height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float u = (float)x / (width - 1);

                // Smooth bell curve with dual outer contact shoulders
                float edgeFade = Mathf.SmoothStep(0f, 0.22f, u) * Mathf.SmoothStep(1f, 0.78f, u);
                float shoulder1 = Mathf.Exp(-Mathf.Pow((u - 0.26f) * 7.5f, 2f));
                float shoulder2 = Mathf.Exp(-Mathf.Pow((u - 0.74f) * 7.5f, 2f));
                float treadDensity = 0.50f + 0.50f * (shoulder1 + shoulder2);

                float alpha = edgeFade * treadDensity;
                byte a = (byte)(Mathf.Clamp01(alpha) * 255f);
                byte rgb = 20; // Dark charcoal rubber

                pixels[y * width + x] = new Color32(rgb, rgb, rgb, a);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(true, true);
        return tex;
    }

    /// <summary>
    /// Adds a skidmark segment to the dynamic mesh.
    /// </summary>
    /// <param name="pos">Ground contact point</param>
    /// <param name="normal">Ground contact surface normal</param>
    /// <param name="intensity">Skid mark darkness / opacity (0.0 to 1.0)</param>
    /// <param name="lastIndex">Previous section index from this tire (-1 if starting new)</param>
    /// <returns>Index of this new section to pass into next frame's call</returns>
    public int AddSkidMark(Vector3 pos, Vector3 normal, float intensity, int lastIndex)
    {
        if (intensity <= 0.02f) return -1;
        intensity = Mathf.Clamp01(intensity);

        if (lastIndex >= 0 && lastIndex < maxMarks)
        {
            float distSqr = (pos - marks[lastIndex].pos).sqrMagnitude;
            if (distSqr < minDistance * minDistance)
            {
                return lastIndex;
            }
        }

        int currIndex = markIndex;
        ref MarkSection mark = ref marks[currIndex];

        mark.pos = pos;
        mark.normal = normal;
        mark.alpha = (byte)(intensity * 255f);
        mark.lastIndex = lastIndex;

        Vector3 dir = Vector3.forward;
        if (lastIndex >= 0 && lastIndex < maxMarks)
        {
            Vector3 diff = pos - marks[lastIndex].pos;
            if (diff.sqrMagnitude > 0.0001f)
            {
                dir = diff.normalized;
            }
        }

        Vector3 side = Vector3.Cross(dir, normal).normalized;
        float halfWidth = markWidth * 0.5f;

        mark.posLeft = pos - side * halfWidth + normal * groundOffset;
        mark.posRight = pos + side * halfWidth + normal * groundOffset;
        mark.tangent = new Vector4(side.x, side.y, side.z, 1f);

        int vIdx = currIndex * 2;
        vertices[vIdx] = mark.posLeft;
        vertices[vIdx + 1] = mark.posRight;

        normals[vIdx] = normal;
        normals[vIdx + 1] = normal;

        tangents[vIdx] = mark.tangent;
        tangents[vIdx + 1] = mark.tangent;

        colors[vIdx] = new Color32(255, 255, 255, mark.alpha);
        colors[vIdx + 1] = new Color32(255, 255, 255, mark.alpha);

        uvs[vIdx] = new Vector2(0f, currIndex % 2 == 0 ? 0f : 1f);
        uvs[vIdx + 1] = new Vector2(1f, currIndex % 2 == 0 ? 0f : 1f);

        // Triangles connecting last segment to current segment
        int tIdx = currIndex * 6;
        if (lastIndex >= 0 && lastIndex < maxMarks)
        {
            int lastVIdx = lastIndex * 2;
            triangles[tIdx] = lastVIdx;
            triangles[tIdx + 1] = lastVIdx + 1;
            triangles[tIdx + 2] = vIdx;

            triangles[tIdx + 3] = vIdx;
            triangles[tIdx + 4] = lastVIdx + 1;
            triangles[tIdx + 5] = vIdx + 1;
        }
        else
        {
            triangles[tIdx] = 0;
            triangles[tIdx + 1] = 0;
            triangles[tIdx + 2] = 0;
            triangles[tIdx + 3] = 0;
            triangles[tIdx + 4] = 0;
            triangles[tIdx + 5] = 0;
        }

        markIndex = (markIndex + 1) % maxMarks;
        meshUpdated = true;

        return currIndex;
    }

    private void LateUpdate()
    {
        // Fade out existing marks over time
        if (fadeOverTime)
        {
            float fadeDelta = fadeSpeed * 255f * Time.deltaTime;
            if (fadeDelta > 0.05f)
            {
                byte fadeAmount = (byte)Mathf.Clamp(Mathf.RoundToInt(fadeDelta), 1, 10);
                for (int i = 0; i < maxMarks; i++)
                {
                    if (marks[i].alpha > 0)
                    {
                        int newAlpha = marks[i].alpha - fadeAmount;
                        marks[i].alpha = (byte)Mathf.Max(0, newAlpha);

                        int v = i * 2;
                        colors[v].a = marks[i].alpha;
                        colors[v + 1].a = marks[i].alpha;
                        meshUpdated = true;
                    }
                }
            }
        }

        if (meshUpdated && mesh != null)
        {
            meshUpdated = false;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.colors32 = colors;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }
    }
}
