using UnityEngine;
using UnityEngine.Rendering;

public class ParticlePool : MonoBehaviour
{
    [Header("Общие")]
    public bool particlesEnabled = true;
    [Range(16, 1023)] public int maxAlive = 240;
    public Shader particleShader;

    [Header("Физика")]
    public bool physics = true;
    public bool groundCollision = true;
    public float gravity = -9.81f;
    [Range(0f, 1f)] public float bounce = 0.35f;
    [Range(0f, 1f)] public float groundFriction = 0.55f;
    [Range(0f, 3f)] public float airDrag = 0.2f;
    public float sleepSpeed = 0.3f;

    [Header("Вид")]
    [Tooltip("Общий множитель размера всех частиц")]
    [Range(0.25f, 4f)] public float sizeMultiplier = 1f;
    [Range(0f, 1f)] public float sizeJitter = 0.35f;
    [Range(0f, 1f)] public float lifeJitter = 0.25f;
    [Range(0.05f, 1f)] public float shrinkAtEnd = 0.3f;

    [Header("Копание / насыпь")]
    public int deformCount = 5;
    public float deformSize = 0.11f;
    public float deformLife = 1.1f;
    public float deformSpeed = 1.8f;

    [Header("Покраска")]
    public int paintCount = 6;
    public float paintSize = 0.085f;
    public float paintLife = 0.9f;
    public float paintSpeed = 1.4f;

    [Header("Вода")]
    public int waterCount = 4;
    public float waterSize = 0.10f;
    public float waterLife = 0.8f;
    public float waterSpeed = 1.6f;
    public Color waterColor = new Color(0.45f, 0.65f, 0.85f);

    struct P
    {
        public Vector3 pos, vel;
        public float size, life, maxLife;
        public Color color;
        public bool alive, resting;
    }

    Terrain terrain;
    Mesh quad;
    Material mat;
    MaterialPropertyBlock mpb;
    P[] pool;
    Matrix4x4[] matrices;
    Vector4[] colors;
    int cursor;
    int aliveCount;

    public int AliveCount => aliveCount;

    // ================= Инициализация =================

    public void Initialize(Terrain t)
    {
        terrain = t;
        BuildQuad();
        BuildMaterial();
        Allocate(maxAlive);
        mpb = new MaterialPropertyBlock();
    }

    void OnDestroy()
    {
        if (quad) Destroy(quad);
        if (mat) Destroy(mat);
    }

    void BuildQuad()
    {
        if (quad) return;
        quad = new Mesh { name = "ParticleQuad" };
        quad.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f)
        };
        quad.uv = new[]
        {
            new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(1f, 1f), new Vector2(0f, 1f)
        };
        quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        quad.RecalculateBounds();
    }

    void BuildMaterial()
    {
        if (mat) return;
        Shader s = particleShader != null ? particleShader : Shader.Find("Custom/VRParticle");
        if (s == null)
        {
            Debug.LogError("ParticlePool: не найден шейдер Custom/VRParticle. Назначь Particle Shader в инспекторе.");
            enabled = false;
            return;
        }
        mat = new Material(s);
        mat.enableInstancing = true;
    }

    void Allocate(int n)
    {
        n = Mathf.Clamp(n, 16, 1023);
        pool = new P[n];
        matrices = new Matrix4x4[n];
        colors = new Vector4[n];
        cursor = 0;
        aliveCount = 0;
    }

    // ================= Эмиссия =================

    public void EmitDeform(Vector3 pos, Color color)
    {
        Emit(pos, deformCount, color, deformSize, deformLife, deformSpeed, 0.7f);
    }

    public void EmitPaint(Vector3 pos, Color color)
    {
        Emit(pos, paintCount, color, paintSize, paintLife, paintSpeed, 0.5f);
    }

    public void EmitWater(Vector3 pos)
    {
        Emit(pos, waterCount, waterColor, waterSize, waterLife, waterSpeed, 0.9f);
    }

    public void Emit(Vector3 origin, int count, Color color, float size,
                     float life, float speed, float upBias)
    {
        if (!particlesEnabled || count <= 0 || pool == null) return;

        size *= sizeMultiplier;

        for (int i = 0; i < count; i++)
        {
            int idx = cursor;
            cursor = (cursor + 1) % pool.Length;

            P p = pool[idx];
            p.alive = true;
            p.resting = false;
            p.pos = origin + Random.insideUnitSphere * (size * 0.8f);

            Vector3 dir = Random.onUnitSphere;
            dir.y = Mathf.Abs(dir.y) * upBias + 0.25f;
            p.vel = dir.normalized * (speed * Random.Range(0.6f, 1.35f));

            p.size = size * Random.Range(1f - sizeJitter, 1f + sizeJitter);
            p.maxLife = Mathf.Max(0.05f, life * Random.Range(1f - lifeJitter, 1f + lifeJitter));
            p.life = p.maxLife;
            p.color = color;

            pool[idx] = p;
        }
    }

    public void ClearAll()
    {
        if (pool == null) return;
        for (int i = 0; i < pool.Length; i++) pool[i].alive = false;
        aliveCount = 0;
    }

    // ================= Симуляция и отрисовка =================

    void Update()
    {
        if (pool == null || mat == null) return;
        if (pool.Length != Mathf.Clamp(maxAlive, 16, 1023)) Allocate(maxAlive);

        if (!particlesEnabled)
        {
            if (aliveCount > 0) ClearAll();
            return;
        }

        float dt = Time.deltaTime;
        float g = gravity * dt;
        float dragK = Mathf.Max(0f, 1f - airDrag * dt);
        float terrainY = terrain != null ? terrain.transform.position.y : 0f;
        bool useGround = physics && groundCollision && terrain != null;

        aliveCount = 0;

        for (int i = 0; i < pool.Length; i++)
        {
            P p = pool[i];
            if (!p.alive) continue;

            p.life -= dt;
            if (p.life <= 0f) { p.alive = false; pool[i] = p; continue; }

            if (!p.resting)
            {
                if (physics)
                {
                    p.vel.y += g;
                    p.vel *= dragK;
                }
                p.pos += p.vel * dt;

                if (useGround)
                {
                    float gy = terrain.SampleHeight(p.pos) + terrainY;
                    float r = p.size * 0.5f;
                    if (p.pos.y <= gy + r)
                    {
                        p.pos.y = gy + r;
                        if (bounce > 0f && Mathf.Abs(p.vel.y) > sleepSpeed)
                        {
                            p.vel.y = -p.vel.y * bounce;
                            p.vel.x *= 1f - groundFriction;
                            p.vel.z *= 1f - groundFriction;
                        }
                        else
                        {
                            p.vel = Vector3.zero;
                            p.resting = true;
                        }
                    }
                }
            }

            float t = p.life / p.maxLife;
            float s = t < shrinkAtEnd
                ? p.size * Mathf.SmoothStep(0f, 1f, t / shrinkAtEnd)
                : p.size;

            matrices[aliveCount] = Matrix4x4.TRS(p.pos, Quaternion.identity, Vector3.one * s);
            colors[aliveCount] = p.color;
            aliveCount++;

            pool[i] = p;
        }

        if (aliveCount == 0) return;

        mpb.SetVectorArray("_Color", colors);
        Graphics.DrawMeshInstanced(
            quad, 0, mat, matrices, aliveCount, mpb,
            ShadowCastingMode.Off, false, gameObject.layer, null,
            LightProbeUsage.Off);
    }

    // ================= Утилиты =================

    // Средний цвет текстуры. Работает и с нечитаемыми (non-readable) текстурами.
    public static Color AverageTextureColor(Texture tex, Color fallback)
    {
        if (tex == null) return fallback;

        RenderTexture rt = RenderTexture.GetTemporary(
            16, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture prev = RenderTexture.active;
        Texture2D tmp = new Texture2D(16, 16, TextureFormat.RGBA32, false);

        Graphics.Blit(tex, rt);
        RenderTexture.active = rt;
        tmp.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);

        Color32[] px = tmp.GetPixels32();
        Object.Destroy(tmp);

        long r = 0, g = 0, b = 0;
        int n = 0;
        for (int i = 0; i < px.Length; i++)
        {
            if (px[i].a < 8) continue;
            r += px[i].r; g += px[i].g; b += px[i].b; n++;
        }
        if (n == 0) return fallback;

        Color c = new Color(r / (255f * n), g / (255f * n), b / (255f * n), 1f);
        return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
    }

    // ================= Пресеты =================

    [ContextMenu("Пресет: основной")]
    void PresetMid()
    {
        particlesEnabled = true;
        maxAlive = 240;

        physics = true; groundCollision = true;
        gravity = -9.81f; bounce = 0.35f; groundFriction = 0.55f; airDrag = 0.2f;
        sleepSpeed = 0.3f;

        sizeMultiplier = 1f;
        sizeJitter = 0.35f; lifeJitter = 0.25f; shrinkAtEnd = 0.3f;

        deformCount = 5; deformSize = 0.11f; deformLife = 1.1f; deformSpeed = 1.8f;
        paintCount = 6; paintSize = 0.085f; paintLife = 0.9f; paintSpeed = 1.4f;
        waterCount = 4; waterSize = 0.10f; waterLife = 0.8f; waterSpeed = 1.6f;
    }

    [ContextMenu("Пресет: максимум качества")]
    void PresetHigh()
    {
        PresetMid();
        maxAlive = 600;
        deformCount = 10; paintCount = 12; waterCount = 8;
        deformLife = 1.5f; paintLife = 1.2f;
        deformSize = 0.14f; paintSize = 0.10f; waterSize = 0.12f;
    }

    [ContextMenu("Пресет: слабый ПК")]
    void PresetLow()
    {
        PresetMid();
        maxAlive = 120;
        deformCount = 3; paintCount = 3; waterCount = 2;
        deformLife = 0.8f; paintLife = 0.7f; waterLife = 0.6f;
        deformSize = 0.10f; paintSize = 0.08f; waterSize = 0.09f;
        groundCollision = false;
    }
}