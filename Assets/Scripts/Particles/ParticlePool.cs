using UnityEngine;
using UnityEngine.Rendering;

public class ParticlePool : MonoBehaviour
{
    [Header("Общие")]
    public bool particlesEnabled = true;

    [Range(16, 1023)]
    public int maxAlive = 240;

    public Shader particleShader;

    [Header("Физика")]
    public bool physics = true;
    public bool groundCollision = true;
    public float gravity = -9.81f;

    [Range(0f, 1f)]
    public float bounce = 0.35f;

    [Range(0f, 1f)]
    public float groundFriction = 0.55f;

    [Range(0f, 3f)]
    public float airDrag = 0.2f;

    public float sleepSpeed = 0.3f;

    [Header("Вид")]
    [Tooltip("Общий множитель размера всех частиц")]
    [Range(0.25f, 4f)]
    public float sizeMultiplier = 1f;

    [Range(0f, 1f)]
    public float sizeJitter = 0.35f;

    [Range(0f, 1f)]
    public float lifeJitter = 0.25f;

    [Range(0.05f, 1f)]
    public float shrinkAtEnd = 0.3f;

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

    private struct ParticleData
    {
        public Vector3 position;
        public Vector3 velocity;
        public float size;
        public float life;
        public float maxLife;
        public Color color;
        public bool isAlive;
        public bool isResting;
    }

    private Terrain _terrain;
    private Mesh _quad;
    private Material _material;
    private MaterialPropertyBlock _propertyBlock;
    private ParticleData[] _pool;
    private Matrix4x4[] _matrices;
    private Vector4[] _colors;
    private int _cursor;
    private int _aliveCount;

    public int AliveCount => _aliveCount;

    // --- Инициализация ---

    public void Initialize(Terrain terrain)
    {
        _terrain = terrain;
        BuildQuad();
        BuildMaterial();
        Allocate(maxAlive);
        _propertyBlock = new MaterialPropertyBlock();
    }

    private void OnDestroy()
    {
        if (_quad) Destroy(_quad);
        if (_material) Destroy(_material);
    }

    private void BuildQuad()
    {
        if (_quad) return;
        _quad = new Mesh { name = "ParticleQuad" };
        _quad.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f)
        };
        _quad.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        _quad.RecalculateBounds();
    }

    private void BuildMaterial()
    {
        if (_material) return;
        Shader shader = particleShader != null ? particleShader : Shader.Find("Custom/VRParticle");

        if (shader == null)
        {
            Debug.LogError("ParticlePool: не найден шейдер Custom/VRParticle. Назначь Particle Shader в инспекторе.");
            enabled = false;

            return;
        }

        _material = new Material(shader);
        _material.enableInstancing = true;
    }

    private void Allocate(int count)
    {
        count = Mathf.Clamp(count, 16, 1023);
        _pool = new ParticleData[count];
        _matrices = new Matrix4x4[count];
        _colors = new Vector4[count];
        _cursor = 0;
        _aliveCount = 0;
    }

    // --- Эмиссия ---

    public void EmitDeform(Vector3 position, Color color)
    {
        Emit(position, deformCount, color, deformSize, deformLife, deformSpeed, 0.7f);
    }

    public void EmitPaint(Vector3 position, Color color)
    {
        Emit(position, paintCount, color, paintSize, paintLife, paintSpeed, 0.5f);
    }

    public void EmitWater(Vector3 position)
    {
        Emit(position, waterCount, waterColor, waterSize, waterLife, waterSpeed, 0.9f);
    }

    public void Emit(Vector3 origin, int count, Color color, float size,
        float life, float speed, float upBias)
    {
        if (!particlesEnabled || count <= 0 || _pool == null) return;
        size *= sizeMultiplier;

        for (int i = 0; i < count; i++)
        {
            int index = _cursor;
            _cursor = (_cursor + 1) % _pool.Length;
            ParticleData particle = _pool[index];
            particle.isAlive = true;
            particle.isResting = false;
            particle.position = origin + Random.insideUnitSphere * (size * 0.8f);
            Vector3 direction = Random.onUnitSphere;
            direction.y = Mathf.Abs(direction.y) * upBias + 0.25f;
            particle.velocity = direction.normalized * (speed * Random.Range(0.6f, 1.35f));
            particle.size = size * Random.Range(1f - sizeJitter, 1f + sizeJitter);
            particle.maxLife = Mathf.Max(0.05f, life * Random.Range(1f - lifeJitter, 1f + lifeJitter));
            particle.life = particle.maxLife;
            particle.color = color;
            _pool[index] = particle;
        }
    }

    public void ClearAll()
    {
        if (_pool == null) return;

        for (int i = 0; i < _pool.Length; i++)
        {
            _pool[i].isAlive = false;
        }

        _aliveCount = 0;
    }

    // --- Симуляция и отрисовка ---

    private void Update()
    {
        if (_pool == null || _material == null) return;

        if (_pool.Length != Mathf.Clamp(maxAlive, 16, 1023)) Allocate(maxAlive);

        if (!particlesEnabled)
        {
            if (_aliveCount > 0) ClearAll();

            return;
        }

        float deltaTime = Time.deltaTime;
        float gravityStep = gravity * deltaTime;
        float dragFactor = Mathf.Max(0f, 1f - airDrag * deltaTime);
        float terrainY = _terrain != null ? _terrain.transform.position.y : 0f;
        bool isGroundCollisionActive = physics && groundCollision && _terrain != null;
        _aliveCount = 0;

        for (int i = 0; i < _pool.Length; i++)
        {
            ParticleData particle = _pool[i];

            if (!particle.isAlive) continue;

            particle.life -= deltaTime;

            if (particle.life <= 0f)
            {
                particle.isAlive = false;
                _pool[i] = particle;
                continue;
            }

            if (!particle.isResting)
            {
                if (physics)
                {
                    particle.velocity.y += gravityStep;
                    particle.velocity *= dragFactor;
                }

                particle.position += particle.velocity * deltaTime;

                if (isGroundCollisionActive)
                {
                    float groundY = _terrain.SampleHeight(particle.position) + terrainY;
                    float radius = particle.size * 0.5f;

                    if (particle.position.y <= groundY + radius)
                    {
                        particle.position.y = groundY + radius;

                        if (bounce > 0f && Mathf.Abs(particle.velocity.y) > sleepSpeed)
                        {
                            particle.velocity.y = -particle.velocity.y * bounce;
                            particle.velocity.x *= 1f - groundFriction;
                            particle.velocity.z *= 1f - groundFriction;
                        }
                        else
                        {
                            particle.velocity = Vector3.zero;
                            particle.isResting = true;
                        }
                    }
                }
            }

            float lifeRatio = particle.life / particle.maxLife;
            float scale = lifeRatio < shrinkAtEnd
                ? particle.size * Mathf.SmoothStep(0f, 1f, lifeRatio / shrinkAtEnd)
                : particle.size;
            _matrices[_aliveCount] = Matrix4x4.TRS(particle.position, Quaternion.identity, Vector3.one * scale);
            _colors[_aliveCount] = particle.color;
            _aliveCount++;
            _pool[i] = particle;
        }

        if (_aliveCount == 0) return;

        _propertyBlock.SetVectorArray("_Color", _colors);
        Graphics.DrawMeshInstanced(
            _quad, 0, _material, _matrices, _aliveCount, _propertyBlock,
            ShadowCastingMode.Off, false, gameObject.layer, null,
            LightProbeUsage.Off);
    }

    // --- Утилиты ---

    // Средний цвет текстуры. Работает и с нечитаемыми (non-readable) текстурами.
    public static Color AverageTextureColor(Texture texture, Color fallback)
    {
        if (texture == null) return fallback;
        RenderTexture renderTexture = RenderTexture.GetTemporary(
            16, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previousActive = RenderTexture.active;
        Texture2D temporary = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        Graphics.Blit(texture, renderTexture);
        RenderTexture.active = renderTexture;
        temporary.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
        RenderTexture.active = previousActive;
        RenderTexture.ReleaseTemporary(renderTexture);
        Color32[] pixels = temporary.GetPixels32();
        Object.Destroy(temporary);
        long redSum = 0;
        long greenSum = 0;
        long blueSum = 0;
        int count = 0;

        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].a < 8) continue;

            redSum += pixels[i].r;
            greenSum += pixels[i].g;
            blueSum += pixels[i].b;
            count++;
        }

        if (count == 0) return fallback;

        Color color = new Color(redSum / (255f * count), greenSum / (255f * count), blueSum / (255f * count), 1f);

        return QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
    }

    // --- Пресеты ---

    [ContextMenu("Пресет: основной")]
    private void PresetMid()
    {
        particlesEnabled = true;
        maxAlive = 240;
        physics = true;
        groundCollision = true;
        gravity = -9.81f;
        bounce = 0.35f;
        groundFriction = 0.55f;
        airDrag = 0.2f;
        sleepSpeed = 0.3f;
        sizeMultiplier = 1f;
        sizeJitter = 0.35f;
        lifeJitter = 0.25f;
        shrinkAtEnd = 0.3f;
        deformCount = 5;
        deformSize = 0.11f;
        deformLife = 1.1f;
        deformSpeed = 1.8f;
        paintCount = 6;
        paintSize = 0.085f;
        paintLife = 0.9f;
        paintSpeed = 1.4f;
        waterCount = 4;
        waterSize = 0.10f;
        waterLife = 0.8f;
        waterSpeed = 1.6f;
    }

    [ContextMenu("Пресет: максимум качества")]
    private void PresetHigh()
    {
        PresetMid();
        maxAlive = 600;
        deformCount = 10;
        paintCount = 12;
        waterCount = 8;
        deformLife = 1.5f;
        paintLife = 1.2f;
        deformSize = 0.14f;
        paintSize = 0.10f;
        waterSize = 0.12f;
    }

    [ContextMenu("Пресет: слабый ПК")]
    private void PresetLow()
    {
        PresetMid();
        maxAlive = 120;
        deformCount = 3;
        paintCount = 3;
        waterCount = 2;
        deformLife = 0.8f;
        paintLife = 0.7f;
        waterLife = 0.6f;
        deformSize = 0.10f;
        paintSize = 0.08f;
        waterSize = 0.09f;
        groundCollision = false;
    }
}