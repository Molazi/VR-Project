using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class GameManager : MonoBehaviour
{
    // ========== Water ==========
    [Header("Water")]
    public Material waterMaterial;
    public float waterPourRate = 14f; // м³/с при удержании Grip
    private WaterSystem waterSystem;
    private float nextWaterParticleTime;

    // ========== Tools ==========
    public UIStyleConfig uiStyle;
    public float maxDistance = 80f;
    public enum ToolMode { Dig, Raise, Paint, Water, Placement }
    public ToolMode currentMode = ToolMode.Dig;
    public float strength = 0.02f;
    public float brushSize = 2.5f;
    public float smoothingStrength = 0.3f;
    public float minTerrainHeight = 10f;
    public float maxTerrainHeight = 190f;
    public int paintLayer = 0;
    public float paintStrength = 0.5f;
    public float actionInterval = 0.05f;

    // ========== Target Terrain ==========
    public Terrain targetTerrain;
    public MaterialProfileLibraryAsset materialLibraryAsset;
    private MaterialProfileLibrary materialLibrary;

    // ========== Object Placement ==========
    public GameObject placementPrefab;
    public Vector3 placementScale = Vector3.one;
    public float placementSink = 0.75f;
    public float placementIndicatorRadius = 0.5f;
    [Header("Каталог объектов")]
    [Tooltip("Папка внутри Resources. PlacementAssets → Assets/Resources/PlacementAssets")]
    public string placementResourcesFolder = "PlacementAssets";
    [Range(64, 256)] public int placementPreviewSize = 128;
    [Header("Посадка на неровный террейн")]
    [Tooltip("Сетка проб высоты по площади основания (n×n)")]
    [Range(2, 9)] public int placementSampleGrid = 5;
    [Tooltip("0 — сесть на высшую точку основания (без проникновения), 1 — на среднюю (плотнее к земле)")]
    [Range(0f, 1f)] public float placementSeatBlend = 0.95f;

    private readonly List<GameObject> placementCatalog = new();
    private readonly List<Button> placementButtons = new();
    private readonly List<Image> placementPreviews = new();
    private readonly List<Texture2D> createdTextures = new();
    private int placementIndex;
    private int placementPage;
    private Button previousObjectsButton, nextObjectsButton;
    private TMP_Text placementNameText;

    // ========== Частицы ==========
    // Все настройки частиц — в компоненте ParticlePool на этом же объекте.
    private ParticlePool particles;
    private Color[] layerColors;

    // ========== Луч ==========
    [Header("Ray Settings")]
    public float rayDownAngle = 20f;

    [Header("Laser Visual")]
    public Color laserColor = Color.red;
    public Color digRingColor = new Color(1f, 0.45f, 0f);
    public Color raiseRingColor = new Color(0.15f, 1f, 0.3f);
    public Color paintRingColor = new Color(0.7f, 0.3f, 1f);
    public float laserWidth = 0.02f;

    // ========== Activation (Grip) ==========
    public InputActionProperty activateAction;
    public InputActionProperty toggleUIAction;
    public InputActionProperty undoAction;
    public InputActionProperty redoAction;
    public InputActionProperty brushBiggerAction;
    public InputActionProperty brushSmallerAction;
    public InputActionProperty strengthUpAction;
    public InputActionProperty strengthDownAction;
    public float brushButtonStep = 0.5f;
    public float strengthButtonStep = 0.1f;
    public float brushButtonHoldDelay = 0.35f;
    public float brushButtonHoldRate = 0.12f;
    private float brushBiggerNextTime;
    private float brushSmallerNextTime;
    private float strengthUpNextTime;
    private float strengthDownNextTime;

    // ========== Высотные слои ==========
    [Header("Высотные слои текстур")]
    public int grassLayerIndex = 0;
    public int soilLayerIndex = 1;
    public int rockLayerIndex = 2;
    public float rockHeight = 50f;
    public float soilHeight = 100f;

    // ========== UI ==========
    private GameObject uiRoot;
    private bool uiActive = false;
    private TMP_Text strengthText;
    private TMP_Text brushSizeText;
    private TMP_Text paintLayerText;
    private TMP_Text paintStrengthText;
    private Button digButton, raiseButton, paintButton, waterButton;
    private Slider strengthSlider, brushSizeSlider, paintStrengthSlider;
    private Button clearWaterButton;
    private Button removeLastWaterButton;
    private Button placementButton;
    private GameObject defaultPlacementPrefab;
    private readonly List<Button> layerButtons = new();
    private Button previousLayersButton, nextLayersButton;
    private int layerPage;
    private TMP_Text radiusValueText, strengthValueText, paintValueText;
    private TMP_Text toolNameText, toolDescriptionText, paintSectionText;
    private GameObject infoCard, paintCard, paintParametersCard;
    private Image digUnderline, raiseUnderline, waterUnderline, paintUnderline, placementUnderline;
    private TMP_Text placementTitleText, placementHelpText;
    private Sprite roundedUISprite;
    private Texture2D roundedUITexture;
    private Sprite handleSprite;
    private Texture2D handleTexture;
    private readonly List<Sprite> createdSprites = new();
    private ToolMode styledMode = (ToolMode)(-1);
    private Slider waterRateSlider;
    private TMP_Text waterRateText, waterRateValueText;
    private Slider reliefSlider;
    private TMP_Text reliefText, reliefValueText;
    private Button autoPaintButton;
    private TMP_Text autoPaintLabel;
    private Button exposeSoilButton;
    private TMP_Text exposeSoilLabel;

    [Header("Menu on Left Controller")]
    [Tooltip("Необязательно: левый контроллер. Если не задан, будет найден в сцене.")]
    public Transform leftMenuAnchor;
    public Vector3 wristMenuOffset = new Vector3(0f, 0.22f, 0.12f);
    public Vector3 wristMenuEulerAngles = new Vector3(-25f, 0f, 0f);
    public Vector3 wristMenuScale = new Vector3(0.0012f, 0.0012f, 0.0012f);

    [Header("Menu Fallback")]
    public float uiDistance = 1.8f;
    public Vector3 uiScale = new Vector3(0.004f, 0.004f, 0.004f);

    private LineRenderer laserLine;
    private Transform rightController;
    private Transform cachedLeftMenuAnchor;
    private float leftMenuSearchTime = -1f;

    [Header("Brush Hint")]
    public bool showBrushHint = true;
    public float brushHintHeight = 0.15f;
    public float brushHintFontSize = 0.15f;
    public float brushHintMinAboveTerrain = 0.6f;
    public Vector3 brushHintControllerOffset = new Vector3(0f, 0.06f, 0f);
    private TextMeshPro brushHint;
    private string lastHintText = "";
    private ToolMode lastHintMode = (ToolMode)(-1);
    private float lastHintBrush = float.NaN;
    private float lastHintStrength = float.NaN;
    private float lastHintPaint = float.NaN;
    private float lastHintWaterRate = float.NaN;
    private int lastHintLayer = int.MinValue;

    private float[,] originalHeights;
    private float[,,] originalAlphamaps;
    private TerrainData currentTerrainData;
    private readonly ActionHistory actionHistory = new();
    private TerrainAction activeTerrainAction;

    [Header("Deformation")]
    [Tooltip("Скорость копания/насыпи в м/с при силе 100%")]
    public float maxDeformMetersPerSecond = 25f;
    private float terrainStepAccum;
    private float terrainStepSeconds;
    [Tooltip("Подстраивать частоту штрихов под замеренную стоимость")]
    public bool adaptiveStrokeRate = true;
    [Range(0.05f, 0.5f)] public float deformTimeShare = 0.25f;
    [Range(0.05f, 0.25f)] public float maxStrokeInterval = 0.15f;
    [Tooltip("Порог изменения веса слоя, ниже которого шейпер не нужен")]
    [Range(0.0005f, 0.02f)] public float soilChangeThreshold = 0.003f;
    private float lastStrokeMs;
    private readonly System.Diagnostics.Stopwatch strokeWatch = new System.Diagnostics.Stopwatch();

    [Header("Material Shaping")]
    [Range(0f, 2f)] public float reliefIntensity = 1f;
    [Range(1f, 8f)] public float weightSharpness = 3f;
    [Range(0.05f, 1f)] public float paintShapeBlend = 0.35f;
    public bool autoPaintByHeight = false;

    [Header("Вскопанная земля")]
    public bool exposeSoilOnDeform = true;
    [Range(0f, 1f)] public float digSoilAmount = 0.9f;
    [Range(0f, 1f)] public float raiseSoilAmount = 1f;
    [Range(1f, 2f)] public float soilHaloMultiplier = 1.15f;
    [Range(0.05f, 1f)] public float soilBlend = 0.45f;

    float DeformWorkRadius => exposeSoilOnDeform ? brushSize * soilHaloMultiplier : brushSize;

    void Awake()
    {
        if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
        if (targetTerrain != null) currentTerrainData = targetTerrain.terrainData;
        EnsureTerrainHeight();

        waterSystem = gameObject.AddComponent<WaterSystem>();
        if (targetTerrain != null)
            waterSystem.Initialize(targetTerrain, ResolveWaterMaterial(), actionHistory);

        particles = GetComponent<ParticlePool>();
        if (particles == null) particles = gameObject.AddComponent<ParticlePool>();
        particles.Initialize(targetTerrain);

        if (materialLibraryAsset != null) materialLibrary = materialLibraryAsset.library;
        if (materialLibrary == null || materialLibrary.profiles == null || materialLibrary.profiles.Count == 0)
            materialLibrary = MaterialProfileLibrary.CreateDefault();

        LoadPlacementCatalog();

        CreateUI();
        if (uiRoot != null) uiRoot.SetActive(false);
        CreateLaser();
        CreateBrushHint();
    }

    // Конвертация высоты террейна в 200 м с сохранением мирового рельефа.
    void EnsureTerrainHeight()
    {
        if (currentTerrainData == null) return;
        const float target = 200f;
        if (Mathf.Approximately(currentTerrainData.size.y, target)) return;

        int res = currentTerrainData.heightmapResolution;
        float[,] h = currentTerrainData.GetHeights(0, 0, res, res);
        float scale = currentTerrainData.size.y / target;
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
                h[y, x] = Mathf.Clamp01(h[y, x] * scale);

        currentTerrainData.size = new Vector3(currentTerrainData.size.x, target, currentTerrainData.size.z);
        currentTerrainData.SetHeights(0, 0, h);
        currentTerrainData.SyncHeightmap();
    }

    Material ResolveWaterMaterial()
    {
        if (waterMaterial != null) return waterMaterial;
        Shader s = Shader.Find("Custom/VRWater");
        if (s == null)
        {
            Debug.LogError("Назначь Water Material (шейдер Custom/VRWater) в инспекторе GameManager.");
            return null;
        }
        return waterMaterial = new Material(s);
    }

    void Start()
    {
        if (currentTerrainData != null)
        {
            int res = currentTerrainData.heightmapResolution;
            originalHeights = currentTerrainData.GetHeights(0, 0, res, res);
            int alphaRes = currentTerrainData.alphamapResolution;
            originalAlphamaps = currentTerrainData.GetAlphamaps(0, 0, alphaRes, alphaRes);
        }

        CacheLayerColors();
        ResetTerrainToOriginal();
    }

    // Средний цвет каждой текстуры слоя — для окраски частиц.
    void CacheLayerColors()
    {
        if (targetTerrain == null || targetTerrain.terrainData == null) return;
        TerrainLayer[] layers = targetTerrain.terrainData.terrainLayers;
        layerColors = new Color[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            Texture2D tex = layers[i] ? layers[i].diffuseTexture : null;
            layerColors[i] = ParticlePool.AverageTextureColor(tex, new Color(0.6f, 0.5f, 0.4f));
        }
    }

    Color LayerColor(int index)
    {
        if (layerColors != null && index >= 0 && index < layerColors.Length)
            return layerColors[index];
        return new Color(0.6f, 0.5f, 0.4f);
    }

    int DominantLayer(Vector3 worldPos)
    {
        if (!targetTerrain) return 0;
        TerrainData d = targetTerrain.terrainData;
        Vector3 lp = worldPos - targetTerrain.transform.position;
        int x = Mathf.Clamp(Mathf.RoundToInt(lp.x / d.size.x * (d.alphamapWidth - 1)), 0, d.alphamapWidth - 1);
        int y = Mathf.Clamp(Mathf.RoundToInt(lp.z / d.size.z * (d.alphamapHeight - 1)), 0, d.alphamapHeight - 1);
        float[,,] a = d.GetAlphamaps(x, y, 1, 1);
        int best = 0;
        float bw = -1f;
        for (int l = 0; l < d.alphamapLayers; l++)
            if (a[0, 0, l] > bw) { bw = a[0, 0, l]; best = l; }
        return best;
    }

    void OnDestroy()
    {
        ResetTerrainToOriginal();
        if (uiRoot) Destroy(uiRoot);
        if (roundedUISprite) Destroy(roundedUISprite);
        if (roundedUITexture) Destroy(roundedUITexture);
        if (handleSprite) Destroy(handleSprite);
        if (handleTexture) Destroy(handleTexture);
        for (int i = 0; i < createdSprites.Count; i++)
            if (createdSprites[i]) Destroy(createdSprites[i]);
        createdSprites.Clear();

        for (int i = 0; i < createdTextures.Count; i++)
            if (createdTextures[i]) Destroy(createdTextures[i]);
        createdTextures.Clear();

        if (defaultPlacementPrefab) Destroy(defaultPlacementPrefab);
    }

    void ResetTerrainToOriginal()
    {
        TerrainNoiseCache.Clear();
        waterSystem?.ClearAllImmediate();
        particles?.ClearAll();
        if (currentTerrainData == null || originalHeights == null) return;
        currentTerrainData.SetHeights(0, 0, originalHeights);
        if (originalAlphamaps != null) currentTerrainData.SetAlphamaps(0, 0, originalAlphamaps);
        currentTerrainData.SyncHeightmap();
    }

    [ContextMenu("Обновить кэш шума материалов")]
    void RefreshNoiseCache() => TerrainNoiseCache.Clear();


    void CreateLaser()
    {
        GameObject obj = new GameObject("Laser");
        obj.transform.SetParent(transform);
        laserLine = obj.AddComponent<LineRenderer>();
        laserLine.startWidth = laserWidth;
        laserLine.endWidth = laserWidth;
        Material laserMaterial = new Material(Shader.Find("Sprites/Default"));
        laserMaterial.SetInt("_ZTest", 8);
        laserMaterial.renderQueue = 4000;
        laserLine.material = laserMaterial;
        laserLine.startColor = laserColor;
        laserLine.endColor = laserColor;
        laserLine.positionCount = 2;
        laserLine.enabled = false;
    }

    void CreateBrushHint()
    {
        GameObject obj = new GameObject("BrushHint");
        obj.transform.SetParent(transform);
        brushHint = obj.AddComponent<TextMeshPro>();
        brushHint.fontSize = brushHintFontSize;
        brushHint.rectTransform.sizeDelta = new Vector2(1.2f, 0.25f);
        brushHint.alignment = TextAlignmentOptions.Center;
        brushHint.color = Color.white;
        brushHint.outlineWidth = 0.15f;
        brushHint.outlineColor = Color.black;

        Material hintMaterial = new Material(brushHint.fontSharedMaterial);
        hintMaterial.SetInt("_ZTest", 8);
        hintMaterial.SetInt("_ZTestMode", 8);
        hintMaterial.SetInt("unity_GUIZTestMode", 8);
        hintMaterial.renderQueue = 4000;
        hintMaterial.DisableKeyword("UNDERLAY_ON");
        brushHint.fontMaterial = hintMaterial;

        MeshRenderer hintRenderer = obj.GetComponent<MeshRenderer>();
        hintRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        hintRenderer.receiveShadows = false;
        hintRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        hintRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        obj.SetActive(false);
    }

    void UpdateBrushHint(Vector3 brushCenter, bool brushVisible)
    {
        if (!brushHint) return;
        bool show = showBrushHint;
        brushHint.gameObject.SetActive(show);
        if (!show) return;

        bool changed = currentMode != lastHintMode ||
                       !Mathf.Approximately(brushSize, lastHintBrush) ||
                       !Mathf.Approximately(strength, lastHintStrength) ||
                       !Mathf.Approximately(paintStrength, lastHintPaint) ||
                       !Mathf.Approximately(waterPourRate, lastHintWaterRate) ||
                       paintLayer != lastHintLayer;

        Transform controller = GetRightController();
        if (controller != null)
        {
            brushHint.transform.SetParent(controller, false);
            brushHint.transform.localPosition = brushHintControllerOffset;
            Camera camera = Camera.main;
            if (camera && (brushHint.transform.position - camera.transform.position).sqrMagnitude > 0.0001f)
                brushHint.transform.rotation = Quaternion.LookRotation(brushHint.transform.position - camera.transform.position, camera.transform.up);
            else brushHint.transform.localRotation = Quaternion.identity;
        }
        else if (Camera.main != null)
        {
            brushHint.transform.SetParent(null);
            Camera cam = Camera.main;
            brushHint.transform.position = cam.transform.position + cam.transform.forward * 1.2f + cam.transform.up * -0.3f;
            brushHint.transform.rotation = Quaternion.LookRotation(brushHint.transform.position - cam.transform.position);
        }
        else
        {
            brushHint.transform.SetParent(transform);
            brushHint.transform.position = GetBrushHintPosition(brushCenter);
        }

        if (!changed && lastHintText != "") return;

        string text = currentMode switch
        {
            ToolMode.Dig => $"Копание  •  Кисть {brushSize:F1} м  •  Сила {strength:F3}",
            ToolMode.Raise => $"Насыпь  •  Кисть {brushSize:F1} м  •  Сила {strength:F3}",
            ToolMode.Paint => $"Краска  •  Кисть {brushSize:F1} м  •  {paintStrength:F2}  •  {GetLayerName(paintLayer)}",
            ToolMode.Water => $"Вода  •  Удерживайте Grip  •  {waterPourRate:F0} м³/с",
            ToolMode.Placement => "Размещение  •  Нажмите для установки",
            _ => ""
        };

        brushHint.text = text;
        lastHintText = text;
        lastHintMode = currentMode;
        lastHintBrush = brushSize;
        lastHintStrength = strength;
        lastHintPaint = paintStrength;
        lastHintWaterRate = waterPourRate;
        lastHintLayer = paintLayer;
    }

    Vector3 GetBrushHintPosition(Vector3 brushCenter)
    {
        float groundY = brushCenter.y;
        if (targetTerrain != null) groundY = targetTerrain.SampleHeight(brushCenter) + targetTerrain.transform.position.y;
        float hintY = Mathf.Max(brushCenter.y + brushHintHeight, groundY + brushHintMinAboveTerrain);
        return new Vector3(brushCenter.x, hintY, brushCenter.z);
    }

    void Update()
    {
        if (toggleUIAction.action != null && toggleUIAction.action.WasPressedThisFrame()) ToggleUI();

        bool grip = activateAction.action != null && activateAction.action.IsPressed();
        bool just = activateAction.action != null && activateAction.action.WasPressedThisFrame();

        UpdateLaser(grip);
        HandleBrushButtons();

        if (!uiActive)
        {
            Transform controller = GetRightController();
            if (currentMode == ToolMode.Placement)
            {
                if (just && controller != null) ExecuteAction(controller);
            }
            else if (currentMode == ToolMode.Water)
            {
                if (just) waterSystem.BeginSession();
                if (grip && controller != null && TryGetTerrainHit(controller, out Vector3 wp))
                {
                    waterSystem.Pour(wp, waterPourRate * Time.deltaTime);
                    if (Time.time >= nextWaterParticleTime)
                    {
                        nextWaterParticleTime = Time.time + 0.25f;
                        if (particles != null) particles.EmitWater(wp);
                    }
                }
            }
            else if (grip && controller != null)
            {
                terrainStepAccum += Time.deltaTime;

                float interval = actionInterval;
                if (adaptiveStrokeRate && lastStrokeMs > 0.1f)
                {
                    float budgeted = lastStrokeMs * 0.001f / Mathf.Max(0.05f, deformTimeShare);
                    interval = Mathf.Clamp(budgeted, actionInterval, maxStrokeInterval);
                }

                if (terrainStepAccum >= interval)
                {
                    terrainStepSeconds = Mathf.Min(terrainStepAccum, 0.3f);
                    terrainStepAccum = 0f;
                    if (activeTerrainAction == null) activeTerrainAction = new TerrainAction(waterSystem);

                    strokeWatch.Restart();
                    ExecuteAction(controller);
                    strokeWatch.Stop();
                    float ms = (float)strokeWatch.Elapsed.TotalMilliseconds;
                    lastStrokeMs = lastStrokeMs <= 0f ? ms : Mathf.Lerp(lastStrokeMs, ms, 0.4f);
                }
            }
        }

        if (!grip) CompleteActiveActions();
        if (uiActive && uiRoot != null) UpdateMenuAnchor();
        if (undoAction.action != null && undoAction.action.WasPressedThisFrame()) actionHistory.Undo();
        if (redoAction.action != null && redoAction.action.WasPressedThisFrame()) actionHistory.Redo();
        UpdateUI();
    }

    bool TryGetTerrainHit(Transform ctrl, out Vector3 point)
    {
        Vector3 dir = Quaternion.AngleAxis(rayDownAngle, ctrl.right) * ctrl.forward;
        int mask = 1 << LayerMask.NameToLayer("Terrain");
        if (mask == 0) mask = -1;
        if (Physics.Raycast(new Ray(ctrl.position, dir), out RaycastHit hit, maxDistance, mask)
            && hit.collider.GetComponent<Terrain>())
        {
            point = hit.point;
            return true;
        }
        point = default;
        return false;
    }

    void HandleBrushButtons()
    {
        if (ApplyBrushButton(brushBiggerAction, ref brushBiggerNextTime)) ChangeBrushSize(brushButtonStep);
        if (ApplyBrushButton(brushSmallerAction, ref brushSmallerNextTime)) ChangeBrushSize(-brushButtonStep);
        if (ApplyBrushButton(strengthUpAction, ref strengthUpNextTime)) ChangeStrength(strengthButtonStep);
        if (ApplyBrushButton(strengthDownAction, ref strengthDownNextTime)) ChangeStrength(-strengthButtonStep);
    }

    bool ApplyBrushButton(InputActionProperty property, ref float nextTime)
    {
        if (property.action == null) return false;
        if (property.action.WasPressedThisFrame()) { nextTime = Time.time + brushButtonHoldDelay; return true; }
        if (property.action.IsPressed() && Time.time >= nextTime) { nextTime = Time.time + brushButtonHoldRate; return true; }
        return false;
    }

    void ChangeBrushSize(float delta)
    {
        brushSize = Mathf.Clamp(brushSize + delta, 0.1f, 10f);
        if (brushSizeSlider) brushSizeSlider.SetValueWithoutNotify(brushSize);
    }

    void ChangeStrength(float delta)
    {
        if (currentMode == ToolMode.Paint)
        {
            paintStrength = Mathf.Clamp(paintStrength + delta, 0f, 2f);
            if (paintStrengthSlider) paintStrengthSlider.SetValueWithoutNotify(paintStrength);
        }
        else
        {
            strength = Mathf.Clamp(strength + delta * 0.05f, 0.001f, 0.05f);
            if (strengthSlider) strengthSlider.SetValueWithoutNotify(strength);
        }
    }

    void UpdateLaser(bool pressed)
    {
        if (!laserLine) return;
        Transform controller = GetRightController();
        if (!controller) { laserLine.enabled = false; UpdateBrushHint(Vector3.zero, false); return; }

        Vector3 direction = Quaternion.AngleAxis(rayDownAngle, controller.right) * controller.forward;
        Ray ray = new Ray(controller.position, direction);
        int mask = 1 << LayerMask.NameToLayer("Terrain");
        if (mask == 0) mask = -1;

        if (!Physics.Raycast(ray, out RaycastHit hit, maxDistance, mask))
        {
            laserLine.enabled = false;
            UpdateBrushHint(Vector3.zero, false);
            return;
        }

        if (currentMode == ToolMode.Water) { DrawBrushIndicator(hit.point, 0.6f); return; }
        if (currentMode == ToolMode.Placement) { DrawBrushIndicator(hit.point, placementIndicatorRadius); return; }
        DrawBrushIndicator(hit.point);
    }

    void DrawBrushIndicator(Vector3 center, float radius = -1f)
    {
        Terrain terrain = targetTerrain;
        if (!terrain) { laserLine.enabled = false; return; }

        const int segments = 48;
        const float heightOffset = 0.1f;

        laserLine.enabled = true;
        laserLine.useWorldSpace = true;
        laserLine.loop = true;
        laserLine.positionCount = segments;
        laserLine.widthMultiplier = 2f;

        Color ringColor = currentMode switch
        {
            ToolMode.Dig => digRingColor,
            ToolMode.Raise => raiseRingColor,
            ToolMode.Paint => paintRingColor,
            ToolMode.Water => new Color(0.2f, 0.6f, 1f),
            ToolMode.Placement => new Color(1f, 0.8f, 0.2f),
            _ => laserColor
        };
        laserLine.startColor = ringColor;
        laserLine.endColor = ringColor;

        float indicatorRadius = radius > 0f ? radius : brushSize;
        for (int i = 0; i < segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            float x = center.x + Mathf.Cos(angle) * indicatorRadius;
            float z = center.z + Mathf.Sin(angle) * indicatorRadius;
            Vector3 position = new Vector3(x, 0f, z);
            float terrainHeight = terrain.SampleHeight(position) + terrain.transform.position.y;
            position.y = terrainHeight + heightOffset;
            laserLine.SetPosition(i, position);
        }

        UpdateBrushHint(center, true);
    }

    Transform GetRightController()
    {
        if (rightController && rightController.gameObject.activeInHierarchy &&
            (rightController.name == "RightHand Controller" || rightController.name == "Right Controller"))
            return rightController;

        rightController = null;
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (t.name == "RightHand Controller" || t.name == "Right Controller") { rightController = t; break; }
        }
        return rightController;
    }

    void ToggleUI()
    {
        if (!uiRoot) return;
        uiActive = !uiActive;
        if (uiActive)
        {
            CompleteActiveActions();
            terrainStepAccum = 0f;
            UpdateMenuAnchor();
            uiRoot.SetActive(true);
        }
        else { uiRoot.SetActive(false); uiRoot.transform.SetParent(null); }
    }

    void UpdateMenuAnchor()
    {
        Transform controller = FindLeftMenuAnchor();
        Camera camera = Camera.main;
        Transform parent = controller ? controller : (camera ? camera.transform : null);
        if (uiRoot.transform.parent != parent) uiRoot.transform.SetParent(parent, false);

        Vector3 position = controller ? wristMenuOffset : (camera ? new Vector3(0, 0, uiDistance) : new Vector3(0, 2, 1.5f));
        Quaternion rotation = controller ? Quaternion.Euler(wristMenuEulerAngles) : (camera ? Quaternion.identity : Quaternion.Euler(0, 180, 0));
        Vector3 scale = controller ? wristMenuScale : uiScale;

        if (uiRoot.transform.localPosition != position) uiRoot.transform.localPosition = position;
        if (uiRoot.transform.localRotation != rotation) uiRoot.transform.localRotation = rotation;
        if (uiRoot.transform.localScale != scale) uiRoot.transform.localScale = scale;
    }

    Transform FindLeftMenuAnchor()
    {
        if (leftMenuAnchor && leftMenuAnchor.gameObject.activeInHierarchy) return leftMenuAnchor;
        if (cachedLeftMenuAnchor && cachedLeftMenuAnchor.gameObject.activeInHierarchy) return cachedLeftMenuAnchor;
        cachedLeftMenuAnchor = null;
        if (Time.unscaledTime - leftMenuSearchTime < 1f) return null;
        leftMenuSearchTime = Time.unscaledTime;

        string[] names = { "Left Controller", "LeftController", "Left Hand Controller", "LeftHand Controller" };
        foreach (string name in names)
        {
            GameObject found = GameObject.Find(name);
            if (found) return cachedLeftMenuAnchor = found.transform;
        }
        return null;
    }

    void ExecuteAction(Transform ctrl)
    {
        if (!targetTerrain) return;
        if (TryGetTerrainHit(ctrl, out Vector3 point)) PerformAction(point);
    }

    void ApplyDeformTool(Vector3 worldPos, float signedStrength)
    {
        activeTerrainAction.Record(targetTerrain, worldPos, DeformWorkRadius, () => DeformTerrain(worldPos, signedStrength));
        if (particles != null) particles.EmitDeform(worldPos, LayerColor(DominantLayer(worldPos)));
    }

    void DeformTerrain(Vector3 worldPos, float signedStrength)
    {
        TerrainDeformer.Deform(targetTerrain, worldPos, signedStrength, brushSize, minTerrainHeight, maxTerrainHeight, smoothingStrength);
        if (exposeSoilOnDeform) ApplyDeformSoil(worldPos, signedStrength);
        else if (autoPaintByHeight) waterSystem?.NotifyTerrainChanged(AutoPaintByHeight(worldPos));
        waterSystem?.NotifyTerrainChanged(GetHeightmapRect(worldPos, DeformWorkRadius));
    }

    RectInt GetHeightmapRect(Vector3 worldPos, float radiusMeters)
    {
        TerrainData d = targetTerrain.terrainData;
        Vector3 lp = worldPos - targetTerrain.transform.position;
        int r = d.heightmapResolution;
        int cx = Mathf.RoundToInt(lp.x / d.size.x * (r - 1));
        int cz = Mathf.RoundToInt(lp.z / d.size.z * (r - 1));
        int rad = Mathf.Clamp(Mathf.CeilToInt(radiusMeters / d.size.x * (r - 1)), 1, r / 2);
        int x0 = Mathf.Max(0, cx - rad), x1 = Mathf.Min(r - 1, cx + rad);
        int z0 = Mathf.Max(0, cz - rad), z1 = Mathf.Min(r - 1, cz + rad);
        return new RectInt(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
    }

    RectInt GetAlphaBoundsForPaint(Vector3 worldPos, float brushSize)
    {
        TerrainData data = targetTerrain.terrainData;
        Vector3 lp = worldPos - targetTerrain.transform.position;
        int w = data.alphamapWidth, h = data.alphamapHeight;
        int cx = Mathf.RoundToInt(lp.x / data.size.x * (w - 1));
        int cy = Mathf.RoundToInt(lp.z / data.size.z * (h - 1));
        int rad = Mathf.Clamp(Mathf.CeilToInt(brushSize / data.size.x * w), 1, Mathf.Max(1, w / 2));
        int x0 = Mathf.Max(0, cx - rad), x1 = Mathf.Min(w - 1, cx + rad);
        int y0 = Mathf.Max(0, cy - rad), y1 = Mathf.Min(h - 1, cy + rad);
        return new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    void PerformAction(Vector3 worldPos)
    {
        switch (currentMode)
        {
            case ToolMode.Dig:
            case ToolMode.Raise:
                {
                    float sign = currentMode == ToolMode.Dig ? -1f : 1f;
                    float mps = (strength / 0.05f) * maxDeformMetersPerSecond;
                    float delta = sign * mps * terrainStepSeconds / targetTerrain.terrainData.size.y;
                    ApplyDeformTool(worldPos, delta);
                    break;
                }

            case ToolMode.Paint:
                {
                    Vector3 wp = worldPos;
                    activeTerrainAction.Record(targetTerrain, wp, brushSize, () =>
                    {
                        TerrainData data = targetTerrain.terrainData;
                        RectInt bounds = GetAlphaBoundsForPaint(wp, brushSize);
                        float[,,] oldAlphas = data.GetAlphamaps(bounds.x, bounds.y, bounds.width, bounds.height);
                        TerrainDeformer.PaintTexture(targetTerrain, wp, brushSize, paintStrength, paintLayer);
                        float[,,] newAlphas = data.GetAlphamaps(bounds.x, bounds.y, bounds.width, bounds.height);
                        RectInt hr = TerrainMaterialShaper.ApplyMaterialShape(
                            targetTerrain, bounds, oldAlphas, newAlphas, materialLibrary.profiles,
                            reliefIntensity, weightSharpness, paintShapeBlend);
                        if (hr.width > 0 && hr.height > 0) waterSystem?.NotifyTerrainChanged(hr);
                    });
                    if (particles != null) particles.EmitPaint(wp, LayerColor(paintLayer));
                    break;
                }

            case ToolMode.Placement:
                PlaceObject(worldPos);
                break;
        }
    }

    void PlaceObject(Vector3 worldPos)
    {
        if (!placementPrefab) { Debug.LogWarning("Назначьте Placement Prefab."); return; }
        CompleteActiveActions();

        GameObject instance = Instantiate(placementPrefab, worldPos, placementPrefab.transform.rotation);
        instance.SetActive(true);
        instance.transform.localScale = placementScale;

        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);

            float groundY = SampleFootprintGround(bounds, worldPos.y);
            instance.transform.position += Vector3.up * (groundY - bounds.min.y);
        }

        instance.transform.position += Vector3.down * placementSink;
        actionHistory.Add(new PlacementAction(placementPrefab, instance));
    }

    // Высота посадки по всей площади основания. Берётся из heightmap,
    // а не из коллайдера, поэтому актуальна сразу после деформации.
    float SampleFootprintGround(Bounds bounds, float fallbackY)
    {
        Terrain t = targetTerrain;
        if (t == null) return fallbackY;

        float terrainY = t.transform.position.y;
        int n = Mathf.Clamp(placementSampleGrid, 2, 9);
        float maxY = float.NegativeInfinity;
        float sum = 0f;
        int count = 0;

        for (int iz = 0; iz < n; iz++)
        {
            float z = Mathf.Lerp(bounds.min.z, bounds.max.z, iz / (float)(n - 1));
            for (int ix = 0; ix < n; ix++)
            {
                float x = Mathf.Lerp(bounds.min.x, bounds.max.x, ix / (float)(n - 1));
                float y = t.SampleHeight(new Vector3(x, 0f, z)) + terrainY;
                if (y > maxY) maxY = y;
                sum += y;
                count++;
            }
        }

        if (count == 0) return fallbackY;
        float avg = sum / count;
        return Mathf.Lerp(maxY, avg, Mathf.Clamp01(placementSeatBlend));
    }

    GameObject CreateDefaultPlacementPrefab()
    {
        GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        rock.name = "Камень";
        rock.SetActive(false);
        rock.transform.SetParent(transform, false);

        Mesh mesh = rock.GetComponent<MeshFilter>().mesh;
        Vector3[] vertices = mesh.vertices;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 v = vertices[i];
            float irregularity = 0.86f + 0.22f * Mathf.PerlinNoise(v.x * 4f + 5f, v.z * 4f + v.y * 2f + 5f);
            vertices[i] = Vector3.Scale(v * irregularity, new Vector3(1.1f, 0.7f, 0.95f));
        }
        mesh.vertices = vertices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        rock.GetComponent<Renderer>().material.color = new Color(0.38f, 0.40f, 0.37f);
        return rock;
    }
    void LoadPlacementCatalog()
    {
        placementCatalog.Clear();

        if (!string.IsNullOrEmpty(placementResourcesFolder))
        {
            GameObject[] loaded = Resources.LoadAll<GameObject>(placementResourcesFolder);
            if (loaded != null)
                foreach (GameObject go in loaded)
                    if (go != null) placementCatalog.Add(go);
            placementCatalog.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        }

        // Назначенный вручную префаб — первым, если его нет в папке
        if (placementPrefab != null && !placementCatalog.Contains(placementPrefab))
            placementCatalog.Insert(0, placementPrefab);

        // Папка пуста — остаётся процедурный камень
        if (placementCatalog.Count == 0)
        {
            if (!placementPrefab) placementPrefab = defaultPlacementPrefab = CreateDefaultPlacementPrefab();
            if (placementPrefab) placementCatalog.Add(placementPrefab);
        }

        placementIndex = 0;
        placementPage = 0;
        if (placementCatalog.Count > 0) placementPrefab = placementCatalog[0];
    }

    Sprite CreatePrefabPreview(GameObject prefab, int size, int slot)
    {
        if (prefab == null) return null;

        // Каждый слот в своей точке, чтобы инстансы не попадали в чужой кадр
        Vector3 origin = new Vector3(slot * 200f, -5000f, 0f);
        GameObject inst = Instantiate(prefab);
        inst.SetActive(true);
        inst.transform.position = origin;
        inst.transform.rotation = Quaternion.identity;

        Renderer[] rs = inst.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) { Destroy(inst); return null; }
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        float radius = Mathf.Max(b.extents.magnitude, 0.01f);

        GameObject camGo = new GameObject("PlacementPreviewCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.enabled = false;
        cam.stereoTargetEye = StereoTargetEyeMask.None;   // важно для XR
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.fieldOfView = 35f;
        cam.allowHDR = false;
        cam.allowMSAA = false;

        float dist = radius / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.2f;
        cam.nearClipPlane = Mathf.Max(0.01f, dist - radius * 2f);
        cam.farClipPlane = dist + radius * 2f;
        Vector3 dir = new Vector3(-0.55f, -0.45f, 0.7f).normalized;
        cam.transform.position = b.center - dir * dist;
        cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

        RenderTexture rt = RenderTexture.GetTemporary(
            size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture prev = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);

        Destroy(camGo);
        Destroy(inst);

        createdTextures.Add(tex);
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
    }

    void SelectPlacement(int index)
    {
        if (index < 0 || index >= placementCatalog.Count) return;
        placementIndex = index;
        placementPrefab = placementCatalog[index];
        UpdateUI();
    }
    // =========================================================
    // ВОДА — фасад к WaterSystem
    // =========================================================
    void ClearAllWater() => waterSystem.ClearAll();
    void RemoveLastWater() => waterSystem.RemoveLast();

    RectInt AutoPaintByHeight(Vector3 worldPos)
    {
        if (!targetTerrain) return default;
        TerrainData data = targetTerrain.terrainData;

        RectInt b = GetAlphaBoundsForPaint(worldPos, brushSize);
        int x0 = b.x, y0 = b.y, bw = b.width, bh = b.height;
        if (bw <= 0 || bh <= 0) return default;

        float[,,] oldAlphas = data.GetAlphamaps(x0, y0, bw, bh);
        float[,,] alphas = data.GetAlphamaps(x0, y0, bw, bh);
        float[,] heights = data.GetHeights(x0, y0, bw, bh);

        float rockRel = rockHeight / data.size.y;
        float soilRel = soilHeight / data.size.y;
        float blendRange = 5f / data.size.y;

        for (int y = 0; y < bh; y++)
            for (int x = 0; x < bw; x++)
            {
                float hgt = heights[y, x];
                float wRock = 0f, wSoil = 0f, wGrass = 0f;
                if (hgt <= rockRel - blendRange) wRock = 1f;
                else if (hgt < rockRel + blendRange) { float t = (hgt - (rockRel - blendRange)) / (blendRange * 2f); wRock = 1f - t; wSoil = t; }
                else if (hgt <= soilRel - blendRange) wSoil = 1f;
                else if (hgt < soilRel + blendRange) { float t = (hgt - (soilRel - blendRange)) / (blendRange * 2f); wSoil = 1f - t; wGrass = t; }
                else wGrass = 1f;

                for (int l = 0; l < data.alphamapLayers; l++)
                {
                    if (l == rockLayerIndex) alphas[y, x, l] = wRock;
                    else if (l == soilLayerIndex) alphas[y, x, l] = wSoil;
                    else if (l == grassLayerIndex) alphas[y, x, l] = wGrass;
                    else alphas[y, x, l] = 0f;
                }
            }

        data.SetAlphamaps(x0, y0, alphas);
        RectInt shaped = TerrainMaterialShaper.ApplyMaterialShape(targetTerrain, new RectInt(x0, y0, bw, bh),
            oldAlphas, alphas, materialLibrary.profiles, reliefIntensity, weightSharpness, 1f);
        return shaped.width > 0 ? shaped : GetHeightmapRect(worldPos, brushSize);
    }

    void ApplyDeformSoil(Vector3 worldPos, float signedStrength)
    {
        if (!targetTerrain) return;
        TerrainData data = targetTerrain.terrainData;
        int layers = data.alphamapLayers;
        if (soilLayerIndex < 0 || soilLayerIndex >= layers) return;

        float radius = brushSize * soilHaloMultiplier;
        float amount = signedStrength < 0f ? digSoilAmount : raiseSoilAmount;

        RectInt b = GetAlphaBoundsForPaint(worldPos, radius);
        if (b.width <= 0 || b.height <= 0) return;

        float[,,] oldA = data.GetAlphamaps(b.x, b.y, b.width, b.height);
        float[,,] newA = (float[,,])oldA.Clone();

        Vector3 lp = worldPos - targetTerrain.transform.position;
        float cx = lp.x / data.size.x * (data.alphamapWidth - 1);
        float cy = lp.z / data.size.z * (data.alphamapHeight - 1);
        float rad = Mathf.Max(1e-3f, radius / data.size.x * (data.alphamapWidth - 1));
        float rad2 = rad * rad;

        int x0 = Mathf.Max(b.x, Mathf.FloorToInt(cx - rad));
        int x1 = Mathf.Min(b.x + b.width - 1, Mathf.CeilToInt(cx + rad));
        int y0 = Mathf.Max(b.y, Mathf.FloorToInt(cy - rad));
        int y1 = Mathf.Min(b.y + b.height - 1, Mathf.CeilToInt(cy + rad));

        int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
        float maxDelta = 0f;

        for (int gy = y0; gy <= y1; gy++)
        {
            float dz = gy - cy;
            for (int gx = x0; gx <= x1; gx++)
            {
                float dx = gx - cx;
                float d2 = dx * dx + dz * dz;
                if (d2 > rad2) continue;

                int lx = gx - b.x, ly = gy - b.y;
                float t = 1f - Mathf.Sqrt(d2) / rad;
                float k = soilBlend * Mathf.SmoothStep(0f, 1f, t);
                if (k <= 0f) continue;

                float w = newA[ly, lx, soilLayerIndex];
                float others = 0f;
                for (int l = 0; l < layers; l++)
                    if (l != soilLayerIndex) others += newA[ly, lx, l];

                float nw = Mathf.Lerp(w, amount, k);
                float delta = nw - w;
                if (Mathf.Abs(delta) <= 1e-5f) continue;
                if (delta < 0f && others <= 1e-5f) continue;

                float newOthers = Mathf.Max(0f, 1f - nw);
                float scale = others > 1e-5f ? newOthers / others : 0f;
                for (int l = 0; l < layers; l++)
                    if (l != soilLayerIndex) newA[ly, lx, l] *= scale;
                newA[ly, lx, soilLayerIndex] = nw;

                float ad = Mathf.Abs(delta);
                if (ad > maxDelta) maxDelta = ad;
                if (ad > soilChangeThreshold)
                {
                    if (lx < minX) minX = lx;
                    if (lx > maxX) maxX = lx;
                    if (ly < minY) minY = ly;
                    if (ly > maxY) maxY = ly;
                }
            }
        }

        // Грунт уже насыщен — альфы и шейпер не трогаем вообще
        if (maxDelta <= 1e-5f) return;

        data.SetAlphamaps(b.x, b.y, newA);

        // Изменения ниже порога — рельеф пересчитывать не нужно
        if (maxX < minX || maxY < minY) return;

        const int pad = 2;
        int sx = Mathf.Max(0, minX - pad);
        int sy = Mathf.Max(0, minY - pad);
        int sw = Mathf.Min(b.width - sx, maxX - minX + 1 + pad * 2);
        int sh = Mathf.Min(b.height - sy, maxY - minY + 1 + pad * 2);
        if (sw <= 0 || sh <= 0) return;

        float[,,] oldSub = new float[sh, sw, layers];
        float[,,] newSub = new float[sh, sw, layers];
        for (int y = 0; y < sh; y++)
            for (int x = 0; x < sw; x++)
                for (int l = 0; l < layers; l++)
                {
                    oldSub[y, x, l] = oldA[sy + y, sx + x, l];
                    newSub[y, x, l] = newA[sy + y, sx + x, l];
                }

        RectInt hr = TerrainMaterialShaper.ApplyMaterialShape(
            targetTerrain, new RectInt(b.x + sx, b.y + sy, sw, sh),
            oldSub, newSub, materialLibrary.profiles,
            reliefIntensity, weightSharpness, paintShapeBlend);
        if (hr.width > 0 && hr.height > 0) waterSystem?.NotifyTerrainChanged(hr);
    }

    string GetLayerName(int idx)
    {
        if (targetTerrain && targetTerrain.terrainData && idx >= 0 && idx < targetTerrain.terrainData.terrainLayers.Length)
        {
            TerrainLayer layer = targetTerrain.terrainData.terrainLayers[idx];
            if (layer) return layer.name;
        }
        return "Нет покрытия";
    }

    void CompleteActiveActions()
    {
        waterSystem?.EndSession();
        if (activeTerrainAction != null)
        {
            activeTerrainAction.Complete();
            if (activeTerrainAction.HasChanges) actionHistory.Add(activeTerrainAction);
            activeTerrainAction = null;
        }
    }

    // =========================================================
    // UI
    // =========================================================
    static readonly Color PanelColor = new Color32(13, 21, 25, 255);
    static readonly Color ButtonColor = new Color32(37, 54, 57, 255);
    static readonly Color TrackColor = new Color32(61, 80, 80, 255);
    static readonly Color AccentColor = new Color32(112, 227, 177, 255);
    static readonly Color MutedColor = new Color32(174, 195, 188, 255);

    void CreateUI()
    {
        uiRoot = new GameObject("FixedUI", typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
        uiRoot.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        uiRoot.GetComponent<RectTransform>().sizeDelta = new Vector2(800, 500);
        uiRoot.layer = LayerMask.NameToLayer("UI");

        CreateRoundedUISprite();

        Image frame = MakeImage("PanelFrame", uiRoot.transform, Vector2.zero, new Vector2(800, 500), new Color32(64, 102, 88, 255));
        ApplyRounded(frame);
        Image panel = MakeImage("Panel", uiRoot.transform, new Vector2(2, 2), new Vector2(796, 496), PanelColor);
        ApplyRounded(panel);

        Image accent = MakeImage("HeaderAccent", uiRoot.transform, new Vector2(25, 19), new Vector2(5, 42), AccentColor);
        accent.raycastTarget = false;
        TMP_Text heading = MakeText("Heading", "Рельеф и вода", new Vector2(43, 13), new Vector2(360, 38), 29);
        heading.fontStyle = FontStyles.Bold;
        TMP_Text subtitle = MakeText("Subtitle", "МАСТЕРСКАЯ ЛАНДШАФТА", new Vector2(44, 49), new Vector2(370, 21), 15);
        subtitle.color = MutedColor;

        Image mainCard = MakeImage("Workspace", uiRoot.transform, new Vector2(24, 86), new Vector2(504, 305), new Color32(24, 37, 40, 255));
        ApplyRounded(mainCard); mainCard.raycastTarget = false;

        Image details = MakeImage("ToolDetails", uiRoot.transform, new Vector2(540, 86), new Vector2(236, 305), new Color32(29, 49, 46, 255));
        ApplyRounded(details); details.raycastTarget = false; infoCard = details.gameObject;

        Image surfaces = MakeImage("SurfaceCard", uiRoot.transform, new Vector2(24, 86), new Vector2(405, 305), new Color32(24, 37, 40, 255));
        ApplyRounded(surfaces); surfaces.raycastTarget = false; paintCard = surfaces.gameObject;

        Image settings = MakeImage("PaintSettingsCard", uiRoot.transform, new Vector2(441, 86), new Vector2(335, 305), new Color32(29, 49, 46, 255));
        ApplyRounded(settings); settings.raycastTarget = false; paintParametersCard = settings.gameObject;

        Image separator = MakeImage("NavigationDivider", uiRoot.transform, new Vector2(24, 409), new Vector2(752, 1), new Color32(52, 75, 69, 255));
        separator.raycastTarget = false;

        TMP_Text infoCaption = MakeText("InfoCaption", "ИНСТРУМЕНТ", new Vector2(560, 108), new Vector2(190, 25), 15);
        infoCaption.color = AccentColor;
        infoCaption.transform.SetParent(infoCard.transform, true);

        toolNameText = MakeText("ToolName", "", new Vector2(560, 140), new Vector2(190, 55), 27);
        toolNameText.fontStyle = FontStyles.Bold;
        toolNameText.transform.SetParent(infoCard.transform, true);

        toolDescriptionText = MakeText("ToolDescription", "", new Vector2(560, 210), new Vector2(185, 110), 19);
        toolDescriptionText.color = MutedColor;
        toolDescriptionText.transform.SetParent(infoCard.transform, true);

        paintSectionText = MakeText("PaintSection", "ВЫБЕРИТЕ ПОКРЫТИЕ", new Vector2(46, 105), new Vector2(350, 26), 16);
        paintSectionText.color = AccentColor;

        brushSizeText = MakeText("Radius", "Радиус", new Vector2(20, 28), new Vector2(180, 36), 27);
        radiusValueText = MakeText("RadiusValue", "", new Vector2(710, 85), new Vector2(75, 30), 21);
        brushSizeSlider = MakeSlider("RadiusSlider", new Vector2(20, 89), new Vector2(680, 28), 0.1f, 10f, brushSize);
        brushSizeSlider.onValueChanged.AddListener(v => brushSize = v);

        strengthText = MakeText("Strength", "Сила", new Vector2(20, 185), new Vector2(180, 36), 27);
        strengthValueText = MakeText("StrengthValue", "", new Vector2(710, 240), new Vector2(75, 30), 21);
        strengthSlider = MakeSlider("StrengthSlider", new Vector2(20, 244), new Vector2(680, 28), 0.001f, 0.05f, strength);
        strengthSlider.onValueChanged.AddListener(v => strength = v);

        paintStrengthText = MakeText("PaintStrength", "Сила", new Vector2(20, 220), new Vector2(180, 36), 27);
        paintValueText = MakeText("PaintValue", "", new Vector2(440, 265), new Vector2(75, 30), 21);
        paintStrengthSlider = MakeSlider("PaintSlider", new Vector2(20, 269), new Vector2(410, 28), 0f, 2f, paintStrength);
        paintStrengthSlider.onValueChanged.AddListener(v => paintStrength = v);

        reliefText = MakeText("Relief", "Рельеф", new Vector2(465, 274), new Vector2(180, 36), 27);
        reliefValueText = MakeText("ReliefValue", "", new Vector2(678, 278), new Vector2(75, 30), 21);
        reliefSlider = MakeSlider("ReliefSlider", new Vector2(465, 314), new Vector2(284, 28), 0f, 2f, reliefIntensity);
        reliefSlider.onValueChanged.AddListener(v => reliefIntensity = v);

        autoPaintButton = MakeButton("AutoPaint", "Авто-текстура по высоте: ВЫКЛ", new Vector2(46, 340), new Vector2(356, 40));
        autoPaintButton.onClick.AddListener(() => { autoPaintByHeight = !autoPaintByHeight; UpdateUI(); });
        autoPaintLabel = autoPaintButton.GetComponentInChildren<TMP_Text>();
        if (autoPaintLabel) autoPaintLabel.fontSize = 20;

        exposeSoilButton = MakeButton("ExposeSoil", "Вскопанная земля: ВКЛ", new Vector2(48, 340), new Vector2(456, 50));
        exposeSoilButton.onClick.AddListener(() => { exposeSoilOnDeform = !exposeSoilOnDeform; UpdateUI(); });
        exposeSoilLabel = exposeSoilButton.GetComponentInChildren<TMP_Text>();

        digButton = MakeModeButton("Dig", "Копать", ToolMode.Dig, out digUnderline);
        raiseButton = MakeModeButton("Raise", "Насыпать", ToolMode.Raise, out raiseUnderline);
        waterButton = MakeModeButton("Water", "Вода", ToolMode.Water, out waterUnderline);
        paintButton = MakeModeButton("Paint", "Покраска", ToolMode.Paint, out paintUnderline);
        placementButton = MakeModeButton("Placement", "Объекты", ToolMode.Placement, out placementUnderline);

        placementTitleText = MakeText("PlacementSection", "ВЫБЕРИТЕ ОБЪЕКТ", new Vector2(46, 105), new Vector2(350, 26), 16);
        placementTitleText.color = AccentColor;
        placementHelpText = MakeText("PlacementHelp", "Наведите на поверхность и нажмите Grip", new Vector2(46, 348), new Vector2(450, 26), 17);
        placementHelpText.color = MutedColor;

        for (int i = 0; i < placementCatalog.Count; i++)
        {
            int index = i;
            Button button = MakeButton("Object" + i, "", new Vector2(46 + (i % 4) * 91, 142 + ((i % 8) / 4) * 82), new Vector2(76, 68));
            button.onClick.AddListener(() => SelectPlacement(index));

            Image preview = MakeImage("Preview", button.transform, new Vector2(4, 4), new Vector2(68, 60), ButtonColor);
            preview.raycastTarget = false;
            preview.preserveAspect = true;

            Sprite sprite = CreatePrefabPreview(placementCatalog[i], placementPreviewSize, i);
            if (sprite != null)
            {
                createdSprites.Add(sprite);
                preview.sprite = sprite;
                preview.color = Color.white;
            }
            else
            {
                TMP_Text fallback = MakeText("ObjName" + i, placementCatalog[i].name, Vector2.zero, new Vector2(76, 68), 13);
                fallback.transform.SetParent(button.transform, false);
                fallback.rectTransform.anchorMin = Vector2.zero;
                fallback.rectTransform.anchorMax = Vector2.one;
                fallback.rectTransform.offsetMin = fallback.rectTransform.offsetMax = Vector2.zero;
                fallback.alignment = TextAlignmentOptions.Center;
            }

            placementButtons.Add(button);
            placementPreviews.Add(preview);
        }


        previousObjectsButton = MakeButton("PreviousObjects", "◀", new Vector2(307, 297), new Vector2(43, 32));
        nextObjectsButton = MakeButton("NextObjects", "▶", new Vector2(358, 297), new Vector2(43, 32));
        previousObjectsButton.onClick.AddListener(() => { placementPage = Mathf.Max(0, placementPage - 1); UpdateUI(); });
        nextObjectsButton.onClick.AddListener(() => { placementPage = Mathf.Min((placementButtons.Count - 1) / 8, placementPage + 1); UpdateUI(); });

        placementNameText = MakeText("SelectedObject", "", new Vector2(46, 300), new Vector2(250, 26), 18);
        placementNameText.color = MutedColor;
        waterRateText = MakeText("WaterRate", "Скорость", new Vector2(48, 112), new Vector2(200, 36), 27);
        waterRateValueText = MakeText("WaterRateValue", "", new Vector2(400, 116), new Vector2(110, 30), 21);
        waterRateSlider = MakeSlider("WaterRateSlider", new Vector2(48, 160), new Vector2(448, 28), 1f, 80f, waterPourRate);
        waterRateSlider.onValueChanged.AddListener(v => waterPourRate = v);

        removeLastWaterButton = MakeButton("RemoveLastWater", "Отменить последнюю воду", new Vector2(48, 215), new Vector2(456, 62));
        removeLastWaterButton.onClick.AddListener(RemoveLastWater);
        clearWaterButton = MakeButton("ClearWater", "Удалить всю воду", new Vector2(48, 292), new Vector2(456, 62));
        clearWaterButton.onClick.AddListener(ClearAllWater);

        TerrainLayer[] layers = targetTerrain && targetTerrain.terrainData ? targetTerrain.terrainData.terrainLayers : System.Array.Empty<TerrainLayer>();
        for (int i = 0; i < layers.Length; i++)
        {
            int index = i;
            Button button = MakeButton("Layer" + i, "", new Vector2(46 + (i % 4) * 91, 142 + ((i % 8) / 4) * 82), new Vector2(76, 68));
            button.onClick.AddListener(() => paintLayer = index);

            Image preview = MakeImage("Preview", button.transform, new Vector2(4, 4), new Vector2(68, 60), ButtonColor);
            preview.raycastTarget = false;
            if (layers[i] && layers[i].diffuseTexture)
            {
                Texture2D texture = layers[i].diffuseTexture;
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                createdSprites.Add(sprite);
                preview.sprite = sprite;
                preview.color = Color.white;
            }
            layerButtons.Add(button);
        }

        previousLayersButton = MakeButton("PreviousLayers", "◀", new Vector2(307, 297), new Vector2(43, 32));
        nextLayersButton = MakeButton("NextLayers", "▶", new Vector2(358, 297), new Vector2(43, 32));
        previousLayersButton.onClick.AddListener(() => { layerPage = Mathf.Max(0, layerPage - 1); UpdateUI(); });
        nextLayersButton.onClick.AddListener(() => { layerPage = Mathf.Min((layerButtons.Count - 1) / 8, layerPage + 1); UpdateUI(); });

        paintLayerText = MakeText("SelectedLayer", "", new Vector2(46, 300), new Vector2(250, 26), 18);
        paintLayerText.color = MutedColor;

        AssignLayerRecursively(uiRoot, uiRoot.layer);
        UpdateUI();
    }

    void CreateRoundedUISprite()
    {
        const int size = 64;
        const float radius = 15f;
        roundedUITexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        roundedUITexture.name = "Rounded UI";
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(Mathf.Abs(x - 31.5f) - (31.5f - radius), 0f);
                float dy = Mathf.Max(Mathf.Abs(y - 31.5f) - (31.5f - radius), 0f);
                float alpha = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                roundedUITexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        roundedUITexture.Apply();
        roundedUISprite = Sprite.Create(roundedUITexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));
    }

    Sprite GetHandleSprite()
    {
        if (handleSprite) return handleSprite;
        handleTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        handleTexture.name = "Slider Handle";
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
                handleTexture.SetPixel(x, y, new Vector2(x - 15.5f, y - 15.5f).sqrMagnitude <= 240f ? Color.white : Color.clear);
        handleTexture.Apply();
        handleSprite = Sprite.Create(handleTexture, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f));
        return handleSprite;
    }

    void ApplyRounded(Image image)
    {
        image.sprite = roundedUISprite;
        image.type = Image.Type.Sliced;
    }

    Image MakeImage(string name, Transform parent, Vector2 position, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(position.x, -position.y);
        rect.sizeDelta = size;
        Image image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    TMP_Text MakeText(string name, string value, Vector2 position, Vector2 size, float fontSize)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(uiRoot.transform, false);
        TMP_Text text = go.GetComponent<TMP_Text>();
        text.rectTransform.anchorMin = text.rectTransform.anchorMax = text.rectTransform.pivot = new Vector2(0, 1);
        text.rectTransform.anchoredPosition = new Vector2(position.x, -position.y);
        text.rectTransform.sizeDelta = size;
        text.text = value;
        text.fontSize = fontSize;
        text.color = Color.white;
        text.raycastTarget = false;
        if (uiStyle && uiStyle.mainFont) text.font = uiStyle.mainFont;
        return text;
    }

    Button MakeButton(string name, string label, Vector2 position, Vector2 size)
    {
        Image image = MakeImage(name, uiRoot.transform, position, size, ButtonColor);
        ApplyRounded(image);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        SetButtonColors(button, ButtonColor);

        TMP_Text text = MakeText(name + "Label", label, Vector2.zero, size, 22);
        text.transform.SetParent(image.transform, false);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        text.alignment = TextAlignmentOptions.Center;
        return button;
    }

    void SetButtonColors(Button button, Color normal)
    {
        ColorBlock colors = button.colors;
        colors.normalColor = normal;
        colors.highlightedColor = Color.Lerp(normal, AccentColor, 0.24f);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = Color.Lerp(normal, AccentColor, 0.40f);
        colors.disabledColor = new Color32(39, 48, 49, 150);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.12f;
        button.colors = colors;
    }

    Button MakeModeButton(string name, string label, ToolMode mode, out Image underline)
    {
        Button button = MakeButton(name, label, Vector2.zero, new Vector2(142, 54));
        button.onClick.AddListener(() => { CompleteActiveActions(); currentMode = mode; UpdateUI(); });
        underline = MakeImage("Selected", button.transform, new Vector2(17, 54), new Vector2(108, 4), AccentColor);
        underline.raycastTarget = false;
        return button;
    }

    Slider MakeSlider(string name, Vector2 position, Vector2 size, float min, float max, float value)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(uiRoot.transform, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(position.x, -position.y);
        rect.sizeDelta = size;

        Image track = MakeImage("TrackHitArea", go.transform, Vector2.zero, size, new Color(0, 0, 0, 0));
        track.raycastTarget = true;
        track.rectTransform.anchorMin = new Vector2(0, 0.5f);
        track.rectTransform.anchorMax = new Vector2(1, 0.5f);
        track.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        track.rectTransform.anchoredPosition = Vector2.zero;
        track.rectTransform.sizeDelta = new Vector2(0, 48);

        Image bar = MakeImage("Track", track.transform, Vector2.zero, Vector2.zero, TrackColor);
        bar.raycastTarget = false;
        ApplyRounded(bar);
        bar.rectTransform.anchorMin = new Vector2(0, 0.5f);
        bar.rectTransform.anchorMax = new Vector2(1, 0.5f);
        bar.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        bar.rectTransform.anchoredPosition = Vector2.zero;
        bar.rectTransform.sizeDelta = new Vector2(-24, 6);

        GameObject fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(go.transform, false);
        RectTransform fillAreaRect = fillArea.GetComponent<RectTransform>();
        fillAreaRect.anchorMin = new Vector2(0, 0.5f);
        fillAreaRect.anchorMax = new Vector2(1, 0.5f);
        fillAreaRect.pivot = new Vector2(0.5f, 0.5f);
        fillAreaRect.anchoredPosition = Vector2.zero;
        fillAreaRect.sizeDelta = new Vector2(-24, 6);

        Image fill = MakeImage("Fill", fillArea.transform, Vector2.zero, Vector2.zero, AccentColor);
        fill.raycastTarget = false;
        ApplyRounded(fill);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        fill.rectTransform.anchoredPosition = Vector2.zero;

        GameObject handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        RectTransform handleAreaRect = handleArea.GetComponent<RectTransform>();
        handleAreaRect.anchorMin = new Vector2(0, 0.5f);
        handleAreaRect.anchorMax = new Vector2(1, 0.5f);
        handleAreaRect.pivot = new Vector2(0.5f, 0.5f);
        handleAreaRect.anchoredPosition = Vector2.zero;
        handleAreaRect.sizeDelta = new Vector2(0, 0);

        Image handle = MakeImage("Handle", handleArea.transform, Vector2.zero, new Vector2(24, 24), AccentColor);
        handle.raycastTarget = false;
        handle.sprite = GetHandleSprite();
        handle.rectTransform.anchorMin = handle.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        handle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        handle.rectTransform.anchoredPosition = Vector2.zero;

        Slider slider = go.GetComponent<Slider>();
        slider.minValue = min; slider.maxValue = max;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = track;
        slider.value = value;
        return slider;
    }

    void AssignLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform) AssignLayerRecursively(child.gameObject, layer);
    }

    void UpdateUI()
    {
        if (!brushSizeSlider) return;

        bool paint = currentMode == ToolMode.Paint;
        bool water = currentMode == ToolMode.Water;
        bool terrain = currentMode == ToolMode.Dig || currentMode == ToolMode.Raise;

        infoCard.SetActive(!paint);
        paintCard.SetActive(paint);
        paintParametersCard.SetActive(paint);
        paintSectionText.gameObject.SetActive(paint);

        toolNameText.text = currentMode switch
        {
            ToolMode.Dig => "Копать",
            ToolMode.Raise => "Насыпать",
            ToolMode.Water => "Вода",
            ToolMode.Placement => "Объекты",
            _ => "Покрытие"
        };
        toolDescriptionText.text = currentMode switch
        {
            ToolMode.Dig => "Создавайте углубления и формируйте берега.",
            ToolMode.Raise => "Поднимайте поверхность и создавайте возвышенности.",
            ToolMode.Water => $"Луж: {waterSystem.BodyCount}/{waterSystem.maxBodies} • Вода: {waterSystem.TotalVolume:F0} м³",
            ToolMode.Placement => "Размещайте объекты на поверхности.",
            _ => ""
        };

        Button[] modes = { digButton, raiseButton, waterButton, paintButton, placementButton };
        Image[] underlines = { digUnderline, raiseUnderline, waterUnderline, paintUnderline, placementUnderline };
        ToolMode[] values = { ToolMode.Dig, ToolMode.Raise, ToolMode.Water, ToolMode.Paint, ToolMode.Placement };
        for (int i = 0; i < modes.Length; i++)
        {
            modes[i].GetComponent<RectTransform>().anchoredPosition = new Vector2(24 + i * 152, -428);
            underlines[i].gameObject.SetActive(currentMode == values[i]);
            if (styledMode != currentMode)
                SetButtonColors(modes[i], currentMode == values[i] ? new Color32(38, 73, 60, 255) : ButtonColor);
        }
        styledMode = currentMode;

        brushSizeText.gameObject.SetActive(terrain || paint);
        brushSizeSlider.gameObject.SetActive(terrain || paint);
        radiusValueText.gameObject.SetActive(terrain || paint);
        brushSizeText.rectTransform.anchoredPosition = new Vector2(paint ? 465 : 48, paint ? -110 : -118);
        brushSizeSlider.GetComponent<RectTransform>().anchoredPosition = new Vector2(paint ? 465 : 48, paint ? -150 : -158);
        brushSizeSlider.GetComponent<RectTransform>().sizeDelta = new Vector2(paint ? 284 : 448, 28);
        radiusValueText.rectTransform.anchoredPosition = new Vector2(paint ? 678 : 420, paint ? -114 : -122);

        strengthText.gameObject.SetActive(terrain);
        strengthText.rectTransform.anchoredPosition = new Vector2(48, -200);
        strengthSlider.gameObject.SetActive(terrain);
        strengthSlider.GetComponent<RectTransform>().anchoredPosition = new Vector2(48, -240);
        strengthSlider.GetComponent<RectTransform>().sizeDelta = new Vector2(448, 28);
        strengthValueText.gameObject.SetActive(terrain);
        strengthValueText.rectTransform.anchoredPosition = new Vector2(420, -210);

        paintStrengthText.gameObject.SetActive(paint);
        paintStrengthText.rectTransform.anchoredPosition = new Vector2(465, -192);
        paintStrengthSlider.gameObject.SetActive(paint);
        paintStrengthSlider.GetComponent<RectTransform>().anchoredPosition = new Vector2(465, -232);
        paintStrengthSlider.GetComponent<RectTransform>().sizeDelta = new Vector2(284, 28);
        paintValueText.gameObject.SetActive(paint);
        paintValueText.rectTransform.anchoredPosition = new Vector2(678, -196);
        paintLayerText.gameObject.SetActive(paint);

        waterRateText.gameObject.SetActive(water);
        waterRateValueText.gameObject.SetActive(water);
        waterRateSlider.gameObject.SetActive(water);
        removeLastWaterButton.gameObject.SetActive(water);
        clearWaterButton.gameObject.SetActive(water);

        bool pagedLayers = paint && layerButtons.Count > 8;
        previousLayersButton.gameObject.SetActive(pagedLayers);
        nextLayersButton.gameObject.SetActive(pagedLayers);
        previousLayersButton.interactable = layerPage > 0;
        nextLayersButton.interactable = (layerPage + 1) * 8 < layerButtons.Count;

        bool placement = currentMode == ToolMode.Placement;
        placementTitleText.gameObject.SetActive(placement);
        placementHelpText.gameObject.SetActive(placement);
        if (placementNameText) placementNameText.gameObject.SetActive(placement);

        bool pagedObjects = placement && placementButtons.Count > 8;
        if (previousObjectsButton)
        {
            previousObjectsButton.gameObject.SetActive(pagedObjects);
            previousObjectsButton.interactable = placementPage > 0;
        }
        if (nextObjectsButton)
        {
            nextObjectsButton.gameObject.SetActive(pagedObjects);
            nextObjectsButton.interactable = (placementPage + 1) * 8 < placementButtons.Count;
        }

        for (int i = 0; i < placementButtons.Count; i++)
        {
            placementButtons[i].gameObject.SetActive(placement && i / 8 == placementPage);
            placementButtons[i].GetComponent<Image>().color = i == placementIndex ? AccentColor : TrackColor;
        }

        if (placementNameText && placementCatalog.Count > 0 &&
            placementIndex >= 0 && placementIndex < placementCatalog.Count)
            placementNameText.text = placementCatalog[placementIndex].name;

        bool hasWater = waterSystem != null && waterSystem.BodyCount > 0;
        removeLastWaterButton.interactable = hasWater;
        clearWaterButton.interactable = hasWater;

        brushSizeSlider.SetValueWithoutNotify(brushSize);
        strengthSlider.SetValueWithoutNotify(strength);
        paintStrengthSlider.SetValueWithoutNotify(paintStrength);
        radiusValueText.text = $"{brushSize:F1} м";
        strengthValueText.text = $"{Mathf.RoundToInt(Mathf.InverseLerp(0.001f, 0.05f, strength) * 100)}%";
        paintValueText.text = $"{Mathf.RoundToInt(Mathf.InverseLerp(0f, 2f, paintStrength) * 100)}%";

        reliefText.gameObject.SetActive(paint);
        reliefValueText.gameObject.SetActive(paint);
        reliefSlider.gameObject.SetActive(paint);
        autoPaintButton.gameObject.SetActive(paint);

        waterRateSlider.SetValueWithoutNotify(waterPourRate);
        waterRateValueText.text = $"{waterPourRate:F1} м³/с";
        waterRateValueText.color = MutedColor;
        radiusValueText.color = strengthValueText.color = paintValueText.color = MutedColor;

        reliefSlider.SetValueWithoutNotify(reliefIntensity);
        reliefValueText.text = $"{reliefIntensity:F2}";
        reliefValueText.color = MutedColor;

        if (autoPaintLabel) autoPaintLabel.text = autoPaintByHeight ? "Авто-текстура по высоте: ВКЛ" : "Авто-текстура по высоте: ВЫКЛ";
        SetButtonColors(autoPaintButton, autoPaintByHeight ? new Color32(38, 73, 60, 255) : ButtonColor);

        paintLayerText.text = GetLayerName(paintLayer);
        for (int i = 0; i < layerButtons.Count; i++)
        {
            layerButtons[i].gameObject.SetActive(paint && i / 8 == layerPage);
            layerButtons[i].GetComponent<Image>().color = i == paintLayer ? AccentColor : TrackColor;
        }

        exposeSoilButton.gameObject.SetActive(terrain);
        if (exposeSoilLabel) exposeSoilLabel.text = exposeSoilOnDeform ? "Вскопанная земля: ВКЛ" : "Вскопанная земля: ВЫКЛ";
        SetButtonColors(exposeSoilButton, exposeSoilOnDeform ? new Color32(38, 73, 60, 255) : ButtonColor);
    }

}