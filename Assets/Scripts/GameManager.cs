using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class GameManager : MonoBehaviour
{
    public enum ToolMode { Dig, Raise, Paint, Water, Placement }
    public enum CollisionMode { Auto, MeshConvex, MeshExact, BoxOnly, None }

    // ========== Water ==========
    [Header("Water")]
    public Material waterMaterial;
    public float waterPourRate = 14f;
    private WaterSystem waterSystem;
    private float nextWaterParticleTime;

    // ========== Tools ==========
    public UIStyleConfig uiStyle;
    public float maxDistance = 80f;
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

    // ========== Placement ==========
    public GameObject placementPrefab;
    public Vector3 placementScale = Vector3.one;
    public float placementSink = 1f;
    public float placementIndicatorRadius = 0.5f;

    [Header("Каталог объектов")]
    public string placementResourcesFolder = "PlacementAssets";
    [Range(64, 256)] public int placementPreviewSize = 128;

    [Header("Посадка объекта")]
    public bool placementScaleIsMultiplier = true;
    public bool placementSinkRelative = true;
    [Range(0f, 0.5f)] public float placementSinkFraction = 0.08f;
    [Range(2, 9)] public int placementSampleGrid = 5;
    [Range(0f, 1f)] public float placementSeatBlend = 0.65f;
    public float placementYOffset = 0f;
    public bool placementDebugLog = false;

    [Header("Коллизия ассетов")]
    public CollisionMode placementCollision = CollisionMode.Auto;
    public int convexVertexBudget = 20000;
    public bool collisionForceRebuild = false;
    public bool collisionDebugLog = false;
    public bool placementForceLayer = true;
    public string placementLayerName = "Default";

    [Header("Поворот и предпросмотр")]
    [Range(0f, 360f)] public float placementYaw = 0f;
    public float placementYawStep = 15f;
    public bool placementGhost = true;
    [Range(0.05f, 0.9f)] public float ghostAlpha = 0.35f;
    public Color ghostTint = new Color32(112, 227, 177, 255);
    public InputActionProperty rotateLeftAction;
    public InputActionProperty rotateRightAction;
    private float rotateLeftNextTime, rotateRightNextTime;

    [Header("Наклон по рельефу")]
    public bool placementAlignToTerrain = true;
    [Range(0f, 1f)] public float placementAlignStrength = 1f;
    [Tooltip("Дополнительное заглубление на склоне:补偿 нижнего угла, ушедшего вниз по склону")]
    [Range(0f, 1f)] public float placementSlopeSink = 0.5f;

    [Header("Индикатор")]
    [Range(12, 128)] public int placementOutlinePoints = 64;
    public bool placementShowDimensions = true;
    [Range(0.005f, 0.1f)] public float ringCacheStep = 0.02f;

    // Опорные метрики ассета в yaw-ориентации — общие для превью и установки
    private GameObject metricsPrefab;
    private Vector3 metricsScale = new Vector3(float.NaN, 0f, 0f);
    private float metricsYaw = float.NaN;
    private bool metricsValid;
    private float metricsBottomOffset;
    private Vector3 metricsSize;
    private Vector2 metricsCenterXZ;

    private readonly List<Vector2> placementFootprint = new();
    private GameObject footprintPrefab;
    private Vector3 footprintScale = new Vector3(float.NaN, 0f, 0f);
    private float footprintYaw = float.NaN;
    private Vector2 placementFootprintSize;
    private float placementAssetHeight;
    private int lastHintPlacement = int.MinValue;

    private readonly List<GameObject> placementCatalog = new();
    private readonly List<Button> placementButtons = new();
    private readonly List<Image> placementButtonImages = new();
    private readonly List<Texture2D> createdTextures = new();
    private int placementIndex, placementPage;
    private Button previousObjectsButton, nextObjectsButton;
    private Image[] prevObjectsBars, nextObjectsBars, prevLayersBars, nextLayersBars;
    private TMP_Text placementNameText, placementRotateLabel, placementYawValue;
    private Slider placementYawSlider;
    private Button placementYawReset, placementAlignButton;
    private TMP_Text placementAlignLabel;
    private static readonly List<Vector3> placementVtx = new List<Vector3>(8192);

    private GameObject ghostInstance, ghostSource;
    private Vector3 ghostScale = new Vector3(float.NaN, 0f, 0f);
    private readonly List<Material> ghostMaterials = new();
    private Material ghostTemplate;

    private const int RingSegments = 48;
    private readonly float[] ringHeights = new float[RingSegments];
    private Vector2 ringCacheCenter = new Vector2(float.NaN, float.NaN);
    private float ringCacheRadius = float.NaN;
    private int ringCacheVersion = -1;
    private readonly List<float> outlineHeights = new();
    private Vector2 outlineCacheCenter = new Vector2(float.NaN, float.NaN);
    private int outlineCacheVersion = -1, outlineCacheCount = -1;
    private int terrainVersion;

    // ========== Частицы ==========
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

    // ========== Activation ==========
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
    private float brushBiggerNextTime, brushSmallerNextTime, strengthUpNextTime, strengthDownNextTime;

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
    private TMP_Text strengthText, brushSizeText, paintLayerText, paintStrengthText;
    private Button digButton, raiseButton, paintButton, waterButton, placementButton;
    private Image[] modeImages;
    private Slider strengthSlider, brushSizeSlider, paintStrengthSlider;
    private Button clearWaterButton, removeLastWaterButton;
    private GameObject defaultPlacementPrefab;
    private readonly List<Button> layerButtons = new();
    private readonly List<Image> layerButtonImages = new();
    private Button previousLayersButton, nextLayersButton;
    private int layerPage;
    private TMP_Text radiusValueText, strengthValueText, paintValueText;
    private TMP_Text toolNameText, toolDescriptionText, paintSectionText;
    private GameObject infoCard, paintCard, paintParametersCard;
    private Image digUnderline, raiseUnderline, waterUnderline, paintUnderline, placementUnderline;
    private TMP_Text placementTitleText;
    private Sprite roundedUISprite, handleSprite;
    private Texture2D roundedUITexture, handleTexture;
    private readonly List<Sprite> createdSprites = new();
    private ToolMode styledMode = (ToolMode)(-1);
    private Slider waterRateSlider, reliefSlider;
    private TMP_Text waterRateText, waterRateValueText, reliefText, reliefValueText;
    private Button autoPaintButton, exposeSoilButton;
    private TMP_Text autoPaintLabel, exposeSoilLabel;
    private Image autoPaintImage, exposeSoilImage;

    [Header("Menu on Left Controller")]
    public Transform leftMenuAnchor;
    public Vector3 wristMenuOffset = new Vector3(0f, 0.22f, 0.12f);
    public Vector3 wristMenuEulerAngles = new Vector3(-25f, 0f, 0f);
    public Vector3 wristMenuScale = new Vector3(0.0012f, 0.0012f, 0.0012f);

    [Header("Menu Fallback")]
    public float uiDistance = 1.8f;
    public Vector3 uiScale = new Vector3(0.004f, 0.004f, 0.004f);

    private LineRenderer laserLine;
    private Transform rightController, cachedLeftMenuAnchor;
    private float leftMenuSearchTime = -1f;

    [Header("Brush Hint")]
    public bool showBrushHint = true;
    public bool hideHintWhenMenuOpen = true;
    public float brushHintHeight = 0.15f;
    public float brushHintFontSize = 0.15f;
    public float brushHintMinAboveTerrain = 0.6f;
    public Vector3 brushHintControllerOffset = new Vector3(0f, 0.06f, 0f);
    private TextMeshPro brushHint;
    private string lastHintText = "";
    private ToolMode lastHintMode = (ToolMode)(-1);
    private float lastHintBrush = float.NaN, lastHintStrength = float.NaN, lastHintPaint = float.NaN,
                  lastHintWaterRate = float.NaN, lastHintYaw = float.NaN;
    private int lastHintLayer = int.MinValue;

    private float[,] originalHeights;
    private float[,,] originalAlphamaps;
    private TerrainData currentTerrainData;
    private readonly ActionHistory actionHistory = new();
    private TerrainAction activeTerrainAction;

    [Header("Deformation")]
    public float maxDeformMetersPerSecond = 25f;
    private float terrainStepAccum, terrainStepSeconds;

    [Header("Material Shaping")]
    [Range(0f, 2f)] public float reliefIntensity = 1f;
    [Range(1f, 8f)] public float weightSharpness = 3f;
    [Range(0.05f, 1f)] public float paintShapeBlend = 0.35f;
    public bool autoPaintByHeight = false;

    [Header("Вскопанная земля")]
    public bool exposeSoilOnDeform = true;
    [Range(0f, 1f)] public float digSoilAmount = 0.9f;
    [Range(0f, 1f)] public float raiseSoilAmount = 1f;
    [Range(1f, 2f)] public float soilHaloMultiplier = 1.4f;
    [Range(0.05f, 1f)] public float soilBlend = 0.45f;

    float DeformWorkRadius => exposeSoilOnDeform ? brushSize * soilHaloMultiplier : brushSize;

    Vector3 PlacementScale() => placementScaleIsMultiplier
        ? Vector3.Scale(placementPrefab.transform.localScale, placementScale)
        : placementScale;

    Quaternion YawRotation() =>
        Quaternion.Euler(0f, placementYaw, 0f) * placementPrefab.transform.rotation;

    // =========================================================
    // Инициализация
    // =========================================================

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
        terrainVersion++;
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
        if (layerColors != null && index >= 0 && index < layerColors.Length) return layerColors[index];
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
        int best = 0; float bw = -1f;
        for (int l = 0; l < d.alphamapLayers; l++)
            if (a[0, 0, l] > bw) { bw = a[0, 0, l]; best = l; }
        return best;
    }

    void OnDestroy()
    {
        ResetTerrainToOriginal();
        DestroyGhost();
        if (ghostTemplate) Destroy(ghostTemplate);
        if (uiRoot) Destroy(uiRoot);
        if (roundedUISprite) Destroy(roundedUISprite);
        if (roundedUITexture) Destroy(roundedUITexture);
        if (handleSprite) Destroy(handleSprite);
        if (handleTexture) Destroy(handleTexture);
        for (int i = 0; i < createdSprites.Count; i++) if (createdSprites[i]) Destroy(createdSprites[i]);
        createdSprites.Clear();
        for (int i = 0; i < createdTextures.Count; i++) if (createdTextures[i]) Destroy(createdTextures[i]);
        createdTextures.Clear();
        if (defaultPlacementPrefab) Destroy(defaultPlacementPrefab);
    }

    void ResetTerrainToOriginal()
    {
        waterSystem?.ClearAllImmediate();
        particles?.ClearAll();
        if (currentTerrainData == null || originalHeights == null) return;
        currentTerrainData.SetHeights(0, 0, originalHeights);
        if (originalAlphamaps != null) currentTerrainData.SetAlphamaps(0, 0, originalAlphamaps);
        currentTerrainData.SyncHeightmap();
        terrainVersion++;
    }

    // =========================================================
    // Луч и подсказка
    // =========================================================

    void CreateLaser()
    {
        GameObject obj = new GameObject("Laser");
        obj.transform.SetParent(transform);
        laserLine = obj.AddComponent<LineRenderer>();
        laserLine.startWidth = laserWidth;
        laserLine.endWidth = laserWidth;
        Material m = new Material(Shader.Find("Sprites/Default"));
        m.SetInt("_ZTest", 8);
        m.renderQueue = 4000;
        laserLine.material = m;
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

        Material hm = new Material(brushHint.fontSharedMaterial);
        hm.SetInt("_ZTest", 8);
        hm.SetInt("_ZTestMode", 8);
        hm.SetInt("unity_GUIZTestMode", 8);
        hm.renderQueue = 4000;
        hm.DisableKeyword("UNDERLAY_ON");
        brushHint.fontMaterial = hm;

        MeshRenderer r = obj.GetComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        obj.SetActive(false);
    }

    void UpdateBrushHint(Vector3 brushCenter, bool brushVisible)
    {
        if (!brushHint) return;
        bool show = showBrushHint && !(hideHintWhenMenuOpen && uiActive);
        brushHint.gameObject.SetActive(show);
        if (!show) return;

        bool changed = currentMode != lastHintMode ||
                       !Mathf.Approximately(brushSize, lastHintBrush) ||
                       !Mathf.Approximately(strength, lastHintStrength) ||
                       !Mathf.Approximately(paintStrength, lastHintPaint) ||
                       !Mathf.Approximately(waterPourRate, lastHintWaterRate) ||
                       !Mathf.Approximately(placementYaw, lastHintYaw) ||
                       paintLayer != lastHintLayer ||
                       placementIndex != lastHintPlacement;

        Transform controller = GetRightController();
        if (controller != null)
        {
            brushHint.transform.SetParent(controller, false);
            brushHint.transform.localPosition = brushHintControllerOffset;
            Camera cam = Camera.main;
            if (cam && (brushHint.transform.position - cam.transform.position).sqrMagnitude > 0.0001f)
                brushHint.transform.rotation = Quaternion.LookRotation(brushHint.transform.position - cam.transform.position, cam.transform.up);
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
            ToolMode.Placement => PlacementHintText(),
            _ => ""
        };

        brushHint.text = text;
        lastHintText = text;
        lastHintMode = currentMode;
        lastHintBrush = brushSize;
        lastHintStrength = strength;
        lastHintPaint = paintStrength;
        lastHintWaterRate = waterPourRate;
        lastHintYaw = placementYaw;
        lastHintLayer = paintLayer;
        lastHintPlacement = placementIndex;
    }

    string PlacementHintText()
    {
        string name = placementPrefab ? placementPrefab.name : "объект";
        string yaw = Mathf.RoundToInt(placementYaw) + "°";
        if (!placementShowDimensions || placementFootprintSize.x <= 0f)
            return "Размещение  •  " + name + "  •  " + yaw;
        return "Размещение  •  " + name + "  •  " + yaw + "  •  " +
               placementFootprintSize.x.ToString("F1") + " × " +
               placementFootprintSize.y.ToString("F1") + " × " +
               placementAssetHeight.ToString("F1") + " м";
    }

    Vector3 GetBrushHintPosition(Vector3 brushCenter)
    {
        float groundY = brushCenter.y;
        if (targetTerrain != null) groundY = targetTerrain.SampleHeight(brushCenter) + targetTerrain.transform.position.y;
        return new Vector3(brushCenter.x, Mathf.Max(brushCenter.y + brushHintHeight, groundY + brushHintMinAboveTerrain), brushCenter.z);
    }

    // =========================================================
    // Update
    // =========================================================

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
                if (terrainStepAccum >= actionInterval)
                {
                    terrainStepSeconds = Mathf.Min(terrainStepAccum, 0.2f);
                    terrainStepAccum = 0f;
                    if (activeTerrainAction == null) activeTerrainAction = new TerrainAction(waterSystem);
                    ExecuteAction(controller);
                }
            }
        }

        if (!grip) CompleteActiveActions();
        if (uiActive && uiRoot != null) UpdateMenuAnchor();
        if (undoAction.action != null && undoAction.action.WasPressedThisFrame()) { actionHistory.Undo(); terrainVersion++; }
        if (redoAction.action != null && redoAction.action.WasPressedThisFrame()) { actionHistory.Redo(); terrainVersion++; }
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

        if (currentMode == ToolMode.Placement)
        {
            if (ApplyBrushButton(strengthUpAction, ref strengthUpNextTime)) ChangeYaw(placementYawStep);
            if (ApplyBrushButton(strengthDownAction, ref strengthDownNextTime)) ChangeYaw(-placementYawStep);
        }
        else
        {
            if (ApplyBrushButton(strengthUpAction, ref strengthUpNextTime)) ChangeStrength(strengthButtonStep);
            if (ApplyBrushButton(strengthDownAction, ref strengthDownNextTime)) ChangeStrength(-strengthButtonStep);
        }

        if (ApplyBrushButton(rotateLeftAction, ref rotateLeftNextTime)) ChangeYaw(-placementYawStep);
        if (ApplyBrushButton(rotateRightAction, ref rotateRightNextTime)) ChangeYaw(placementYawStep);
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

    void ChangeYaw(float delta)
    {
        placementYaw = Mathf.Repeat(placementYaw + delta, 360f);
        if (placementYawSlider) placementYawSlider.SetValueWithoutNotify(placementYaw);
    }

    // =========================================================
    // Индикаторы
    // =========================================================

    void UpdateLaser(bool pressed)
    {
        if (!laserLine) return;

        if (uiActive)
        {
            laserLine.enabled = false;
            UpdateGhost(Vector3.zero, false);
            UpdateBrushHint(Vector3.zero, false);
            return;
        }

        Transform controller = GetRightController();
        if (!controller)
        {
            laserLine.enabled = false;
            UpdateGhost(Vector3.zero, false);
            UpdateBrushHint(Vector3.zero, false);
            return;
        }

        Vector3 direction = Quaternion.AngleAxis(rayDownAngle, controller.right) * controller.forward;
        int mask = 1 << LayerMask.NameToLayer("Terrain");
        if (mask == 0) mask = -1;

        if (!Physics.Raycast(new Ray(controller.position, direction), out RaycastHit hit, maxDistance, mask))
        {
            laserLine.enabled = false;
            UpdateGhost(Vector3.zero, false);
            UpdateBrushHint(Vector3.zero, false);
            return;
        }

        if (currentMode == ToolMode.Water)
        {
            UpdateGhost(Vector3.zero, false);
            DrawBrushIndicator(hit.point, 0.6f);
            return;
        }
        if (currentMode == ToolMode.Placement)
        {
            DrawPlacementIndicator(hit.point);
            UpdateGhost(hit.point, true);
            return;
        }

        UpdateGhost(Vector3.zero, false);
        DrawBrushIndicator(hit.point);
    }

    Vector2 QuantizeCenter(Vector3 c)
    {
        float inv = 1f / Mathf.Max(0.005f, ringCacheStep);
        return new Vector2(Mathf.Round(c.x * inv) / inv, Mathf.Round(c.z * inv) / inv);
    }

    void DrawBrushIndicator(Vector3 center, float radius = -1f)
    {
        Terrain terrain = targetTerrain;
        if (!terrain) { laserLine.enabled = false; return; }

        const float heightOffset = 0.1f;
        laserLine.enabled = true;
        laserLine.useWorldSpace = true;
        laserLine.loop = true;
        laserLine.positionCount = RingSegments;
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

        float r = Mathf.Round((radius > 0f ? radius : brushSize) * 100f) / 100f;
        Vector2 q = QuantizeCenter(center);

        if (ringCacheVersion != terrainVersion || r != ringCacheRadius || q != ringCacheCenter)
        {
            float ty = terrain.transform.position.y;
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i / (float)RingSegments * Mathf.PI * 2f;
                Vector3 p = new Vector3(q.x + Mathf.Cos(a) * r, 0f, q.y + Mathf.Sin(a) * r);
                ringHeights[i] = terrain.SampleHeight(p) + ty + heightOffset;
            }
            ringCacheCenter = q; ringCacheRadius = r; ringCacheVersion = terrainVersion;
        }

        for (int i = 0; i < RingSegments; i++)
        {
            float a = i / (float)RingSegments * Mathf.PI * 2f;
            laserLine.SetPosition(i, new Vector3(q.x + Mathf.Cos(a) * r, ringHeights[i], q.y + Mathf.Sin(a) * r));
        }

        UpdateBrushHint(center, true);
    }

    void DrawPlacementIndicator(Vector3 center)
    {
        EnsurePlacementFootprint();
        if (placementFootprint.Count < 3)
        {
            DrawBrushIndicator(center, placementIndicatorRadius);
            return;
        }

        Terrain terrain = targetTerrain;
        if (!terrain) { laserLine.enabled = false; return; }

        int n = placementFootprint.Count;
        laserLine.enabled = true;
        laserLine.useWorldSpace = true;
        laserLine.loop = true;
        laserLine.positionCount = n;
        laserLine.widthMultiplier = 2f;

        Color c = new Color(1f, 0.8f, 0.2f);
        laserLine.startColor = c;
        laserLine.endColor = c;

        Vector2 q = QuantizeCenter(center);
        if (outlineCacheVersion != terrainVersion || outlineCacheCount != n || q != outlineCacheCenter)
        {
            if (outlineHeights.Count != n)
            {
                outlineHeights.Clear();
                for (int i = 0; i < n; i++) outlineHeights.Add(0f);
            }
            float ty = terrain.transform.position.y;
            for (int i = 0; i < n; i++)
            {
                Vector2 o = placementFootprint[i];
                Vector3 p = new Vector3(q.x + o.x, 0f, q.y + o.y);
                outlineHeights[i] = terrain.SampleHeight(p) + ty + 0.1f;
            }
            outlineCacheCenter = q; outlineCacheVersion = terrainVersion; outlineCacheCount = n;
        }

        for (int i = 0; i < n; i++)
        {
            Vector2 o = placementFootprint[i];
            laserLine.SetPosition(i, new Vector3(q.x + o.x, outlineHeights[i], q.y + o.y));
        }

        UpdateBrushHint(center, true);
    }

    void EnsurePlacementFootprint()
    {
        if (placementPrefab == null)
        {
            placementFootprint.Clear();
            footprintPrefab = null;
            outlineCacheVersion = -1;
            return;
        }

        Vector3 scale = PlacementScale();
        if (footprintPrefab == placementPrefab && footprintScale == scale &&
            Mathf.Approximately(footprintYaw, placementYaw)) return;

        footprintPrefab = placementPrefab;
        footprintScale = scale;
        footprintYaw = placementYaw;
        placementFootprint.Clear();
        placementFootprintSize = Vector2.zero;
        placementAssetHeight = 0f;
        outlineCacheVersion = -1;

        Vector3 origin = new Vector3(0f, -5000f, 0f);
        GameObject inst = Instantiate(placementPrefab, origin, YawRotation());
        inst.SetActive(true);
        inst.transform.localScale = scale;

        List<Vector2> pts = new List<Vector2>(4096);
        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;

        foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            Mesh m = mf.sharedMesh;
            Matrix4x4 mtx = mf.transform.localToWorldMatrix;

            if (m.isReadable)
            {
                m.GetVertices(placementVtx);
                int step = Mathf.Max(1, placementVtx.Count / 4096);
                for (int i = 0; i < placementVtx.Count; i += step)
                {
                    Vector3 w = mtx.MultiplyPoint3x4(placementVtx[i]);
                    Accumulate(pts, w, origin, ref minX, ref maxX, ref minZ, ref maxZ, ref minY, ref maxY);
                }
            }
            else
            {
                Bounds b = m.bounds;
                Vector3 bc = b.center, e = b.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 w = mtx.MultiplyPoint3x4(bc + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                            Accumulate(pts, w, origin, ref minX, ref maxX, ref minZ, ref maxZ, ref minY, ref maxY);
                        }
            }
        }

        Destroy(inst);
        if (pts.Count < 3) return;

        placementFootprintSize = new Vector2(maxX - minX, maxZ - minZ);
        placementAssetHeight = maxY - minY;
        ConvexHull(pts, placementFootprint);
        SimplifyOutline(placementFootprint, Mathf.Clamp(placementOutlinePoints, 12, 128));
    }

    static void Accumulate(List<Vector2> pts, Vector3 w, Vector3 origin,
        ref float minX, ref float maxX, ref float minZ, ref float maxZ, ref float minY, ref float maxY)
    {
        float ox = w.x - origin.x, oz = w.z - origin.z, oy = w.y - origin.y;
        pts.Add(new Vector2(ox, oz));
        if (ox < minX) minX = ox;
        if (ox > maxX) maxX = ox;
        if (oz < minZ) minZ = oz;
        if (oz > maxZ) maxZ = oz;
        if (oy < minY) minY = oy;
        if (oy > maxY) maxY = oy;
    }

    static float Cross2(Vector2 o, Vector2 a, Vector2 b)
    {
        return (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
    }

    static void ConvexHull(List<Vector2> pts, List<Vector2> hull)
    {
        hull.Clear();
        pts.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        int n = pts.Count;
        if (n < 3) { hull.AddRange(pts); return; }

        Vector2[] h = new Vector2[2 * n];
        int k = 0;
        for (int i = 0; i < n; i++)
        {
            while (k >= 2 && Cross2(h[k - 2], h[k - 1], pts[i]) <= 0f) k--;
            h[k++] = pts[i];
        }
        int lower = k + 1;
        for (int i = n - 2; i >= 0; i--)
        {
            while (k >= lower && Cross2(h[k - 2], h[k - 1], pts[i]) <= 0f) k--;
            h[k++] = pts[i];
        }
        for (int i = 0; i < k - 1; i++) hull.Add(h[i]);
    }

    static void SimplifyOutline(List<Vector2> hull, int max)
    {
        if (hull.Count <= max) return;
        List<Vector2> src = new List<Vector2>(hull);
        hull.Clear();
        for (int i = 0; i < max; i++)
            hull.Add(src[Mathf.FloorToInt(i * (float)src.Count / max)]);
    }

    Transform GetRightController()
    {
        if (rightController && rightController.gameObject.activeInHierarchy &&
            (rightController.name == "RightHand Controller" || rightController.name == "Right Controller"))
            return rightController;

        rightController = null;
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.name == "RightHand Controller" || t.name == "Right Controller") { rightController = t; break; }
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
            if (laserLine) laserLine.enabled = false;
            UpdateGhost(Vector3.zero, false);
            UpdateMenuAnchor();
            uiRoot.SetActive(true);
        }
        else { uiRoot.SetActive(false); uiRoot.transform.SetParent(null); }
        UpdateUI();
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

    // =========================================================
    // Действия инструментов
    // =========================================================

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
        terrainVersion++;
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

    RectInt GetAlphaBoundsForPaint(Vector3 worldPos, float radius)
    {
        TerrainData data = targetTerrain.terrainData;
        Vector3 lp = worldPos - targetTerrain.transform.position;
        int w = data.alphamapWidth, h = data.alphamapHeight;
        int cx = Mathf.RoundToInt(lp.x / data.size.x * (w - 1));
        int cy = Mathf.RoundToInt(lp.z / data.size.z * (h - 1));
        int rad = Mathf.Clamp(Mathf.CeilToInt(radius / data.size.x * w), 1, Mathf.Max(1, w / 2));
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
                        terrainVersion++;
                    });
                    if (particles != null) particles.EmitPaint(wp, LayerColor(paintLayer));
                    break;
                }

            case ToolMode.Placement:
                PlaceObject(worldPos);
                break;
        }
    }

    // =========================================================
    // Размещение объектов
    // =========================================================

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

        if (placementPrefab != null && !placementCatalog.Contains(placementPrefab))
            placementCatalog.Insert(0, placementPrefab);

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

        RenderTexture rt = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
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

    // Опорные метрики считаются один раз на (ассет, масштаб, yaw) — в ориентации БЕЗ наклона.
    void EnsurePlacementMetrics()
    {
        if (placementPrefab == null) { metricsValid = false; return; }

        Vector3 s = PlacementScale();
        if (metricsValid && metricsPrefab == placementPrefab && metricsScale == s &&
            Mathf.Approximately(metricsYaw, placementYaw)) return;

        metricsPrefab = placementPrefab;
        metricsScale = s;
        metricsYaw = placementYaw;
        metricsValid = false;

        Vector3 origin = new Vector3(0f, -7000f, 0f);
        GameObject probe = Instantiate(placementPrefab, origin, YawRotation());
        probe.SetActive(true);
        probe.transform.localScale = s;

        if (TryGetWorldBounds(probe, out Bounds b))
        {
            metricsBottomOffset = b.min.y - origin.y;
            metricsSize = b.size;
            metricsCenterXZ = new Vector2(b.center.x - origin.x, b.center.z - origin.z);
            metricsValid = true;
        }
        Destroy(probe);
    }

    // ЕДИНАЯ посадка. Превью и реальный объект вызывают только её,
    // поэтому результат совпадает с превью один в один.
    void SeatAtPoint(GameObject go, Vector3 hit)
    {
        EnsurePlacementMetrics();
        Quaternion yawRot = YawRotation();

        if (!metricsValid)
        {
            go.transform.rotation = yawRot;
            go.transform.position = hit + Vector3.down * placementSink;
            return;
        }

        Bounds probe = new Bounds(
            new Vector3(hit.x + metricsCenterXZ.x,
                        hit.y + metricsBottomOffset + metricsSize.y * 0.5f,
                        hit.z + metricsCenterXZ.y),
            metricsSize);

        float groundY = SampleFootprintGround(probe, hit.y);
        float sink = placementSinkRelative ? metricsSize.y * placementSinkFraction : placementSink;

        Quaternion rot = yawRot;
        if (placementAlignToTerrain && targetTerrain != null)
        {
            Vector3 n = AverageTerrainNormal(hit, probe);
            if (n.sqrMagnitude > 1e-6f)
            {
                Quaternion align = Quaternion.FromToRotation(Vector3.up, n);
                rot = Quaternion.Slerp(yawRot, align * yawRot, Mathf.Clamp01(placementAlignStrength));

                // Наклон уводит нижний угол вниз по склону, где земля ниже центра.
                // Добавляем заглубление, пропорциональное углу и полуширине основания.
                float tilt = Vector3.Angle(Vector3.up, n) * Mathf.Clamp01(placementAlignStrength);
                float half = Mathf.Max(metricsSize.x, metricsSize.z) * 0.5f;
                sink += Mathf.Tan(Mathf.Min(tilt, 60f) * Mathf.Deg2Rad) * half * Mathf.Clamp01(placementSlopeSink);
            }
        }

        go.transform.position = hit + Vector3.up * (groundY - (hit.y + metricsBottomOffset) + placementYOffset - sink);
        go.transform.rotation = rot;

        if (placementDebugLog)
            Debug.Log("[SEAT] " + go.name +
                      " yaw=" + placementYaw.ToString("F0") +
                      " groundY=" + groundY.ToString("F3") +
                      " bottomOffset=" + metricsBottomOffset.ToString("F3") +
                      " sink=" + sink.ToString("F3") +
                      " posY=" + go.transform.position.y.ToString("F3"));
    }

    Vector3 AverageTerrainNormal(Vector3 center, Bounds bounds)
    {
        Terrain t = targetTerrain;
        if (t == null || t.terrainData == null) return Vector3.up;
        TerrainData d = t.terrainData;
        Vector3 pos = t.transform.position;

        float rx = Mathf.Max(0.25f, bounds.size.x > 0f ? bounds.extents.x : 0.5f);
        float rz = Mathf.Max(0.25f, bounds.size.z > 0f ? bounds.extents.z : 0.5f);

        Vector3 sum = Vector3.zero;
        int count = 0;
        for (int iz = -1; iz <= 1; iz++)
            for (int ix = -1; ix <= 1; ix++)
            {
                float u = Mathf.Clamp01((center.x + ix * rx - pos.x) / d.size.x);
                float v = Mathf.Clamp01((center.z + iz * rz - pos.z) / d.size.z);
                sum += d.GetInterpolatedNormal(u, v);
                count++;
            }
        return count > 0 ? (sum / count).normalized : Vector3.up;
    }

    void PlaceObject(Vector3 worldPos)
    {
        if (!placementPrefab) { Debug.LogWarning("Назначьте Placement Prefab."); return; }
        CompleteActiveActions();

        GameObject instance = Instantiate(placementPrefab, worldPos, YawRotation());
        instance.SetActive(true);
        instance.transform.localScale = PlacementScale();
        PrepareInstance(instance);
        SeatAtPoint(instance, worldPos);

        actionHistory.Add(new PlacementAction(placementPrefab, instance, PrepareInstance));
    }

    // =========================================================
    // Коллизия
    // =========================================================

    void PrepareInstance(GameObject root)
    {
        if (root == null) return;

        if (placementForceLayer)
        {
            int layer = LayerMask.NameToLayer(placementLayerName);
            if (layer >= 0) SetLayerRecursive(root, layer);
        }

        if (placementCollision == CollisionMode.None) return;
        if (!collisionForceRebuild && HasUsableCollider(root))
        {
            if (collisionDebugLog) LogCollision(root, "своя рабочая");
            return;
        }

        bool hasBody = root.GetComponentInChildren<Rigidbody>(true) != null;
        bool added = false;

        foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            Mesh m = mf.sharedMesh;
            GameObject go = mf.gameObject;

            if (collisionForceRebuild)
                foreach (Collider c in go.GetComponents<Collider>()) DestroyImmediate(c);

            if (placementCollision == CollisionMode.BoxOnly)
            {
                AddLocalBox(go, m.bounds);
                added = true;
                continue;
            }

            bool wantConvex =
                placementCollision == CollisionMode.MeshConvex ||
                (placementCollision == CollisionMode.Auto &&
                 (hasBody || m.vertexCount <= convexVertexBudget));

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = m;
            mc.convex = wantConvex;

            if (!ColliderHasShape(mc))
            {
                mc.convex = false;
                if (!ColliderHasShape(mc))
                {
                    DestroyImmediate(mc);
                    AddLocalBox(go, m.bounds);
                    if (collisionDebugLog)
                        Debug.LogWarning("[COL] " + m.name + " — меш не приготовлен, поставлен бокс");
                }
            }
            added = true;
        }

        if (!added) AddRootBox(root);
        if (collisionDebugLog) LogCollision(root, "достроена");
    }

    static bool ColliderHasShape(Collider c)
    {
        if (c == null) return false;
        if (c is MeshCollider mc && mc.sharedMesh == null) return false;
        return c.bounds.size.sqrMagnitude > 1e-8f;
    }

    static bool HasUsableCollider(GameObject root)
    {
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
        {
            if (!c.enabled || !c.gameObject.activeInHierarchy) continue;
            if (ColliderHasShape(c)) return true;
        }
        return false;
    }

    static void AddLocalBox(GameObject go, Bounds localBounds)
    {
        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.center = localBounds.center;
        bc.size = localBounds.size;
    }

    void AddRootBox(GameObject root)
    {
        Matrix4x4 toLocal = root.transform.worldToLocalMatrix;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        bool any = false;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
            Bounds b = TransformBounds(mf.sharedMesh.bounds, toLocal * mf.transform.localToWorldMatrix);
            min = Vector3.Min(min, b.min);
            max = Vector3.Max(max, b.max);
            any = true;
        }
        if (!any) return;

        BoxCollider bc = root.AddComponent<BoxCollider>();
        bc.center = (min + max) * 0.5f;
        bc.size = max - min;
    }

    void LogCollision(GameObject root, string origin)
    {
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
        {
            if (!c.gameObject.activeInHierarchy) continue;
            string kind = c is MeshCollider mc ? (mc.convex ? "MeshCollider convex" : "MeshCollider exact") : c.GetType().Name;
            Debug.Log("[COL] " + root.name + " (" + origin + ") → " + kind +
                      " shape=" + ColliderHasShape(c) + " size=" + c.bounds.size);
        }
    }

    [ContextMenu("Проверить коллизию всех ассетов каталога")]
    void AuditCatalogCollisions()
    {
        List<GameObject> list = new List<GameObject>();
        if (!string.IsNullOrEmpty(placementResourcesFolder))
        {
            GameObject[] loaded = Resources.LoadAll<GameObject>(placementResourcesFolder);
            if (loaded != null)
                foreach (GameObject go in loaded)
                    if (go != null) list.Add(go);
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        }
        if (list.Count == 0) list.AddRange(placementCatalog);
        if (list.Count == 0 && placementPrefab != null) list.Add(placementPrefab);

        if (list.Count == 0)
        {
            Debug.LogWarning("[COL] Каталог пуст. Проверь Placement Resources Folder = '" + placementResourcesFolder + "'");
            return;
        }

        bool prev = collisionDebugLog;
        collisionDebugLog = true;
        int withCol = 0, withoutCol = 0;

        for (int i = 0; i < list.Count; i++)
        {
            GameObject probe = Instantiate(list[i], new Vector3(0f, -6000f, 0f), Quaternion.identity);
            probe.SetActive(true);
            PrepareInstance(probe);

            bool has = false;
            foreach (Collider c in probe.GetComponentsInChildren<Collider>(true))
            {
                if (!c.enabled || !c.gameObject.activeInHierarchy) continue;
                if (ColliderHasShape(c)) { has = true; break; }
            }
            if (has) withCol++; else withoutCol++;
            Debug.Log("[COL] " + (i + 1) + "/" + list.Count + "  " + list[i].name + "  →  " + (has ? "есть" : "НЕТ"));
            DestroyImmediate(probe);
        }

        collisionDebugLog = prev;
        Debug.Log("[COL] Проверка завершена: " + list.Count + " ассетов, с коллизией " + withCol + ", без " + withoutCol);
    }

    static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform) SetLayerRecursive(child.gameObject, layer);
    }

    // =========================================================
    // Призрак-предпросмотр
    // =========================================================

    void DestroyGhost()
    {
        if (ghostInstance) Destroy(ghostInstance);
        ghostInstance = null;
        ghostSource = null;
        ghostScale = new Vector3(float.NaN, 0f, 0f);
        for (int i = 0; i < ghostMaterials.Count; i++) if (ghostMaterials[i]) Destroy(ghostMaterials[i]);
        ghostMaterials.Clear();
    }

    void EnsureGhost()
    {
        if (!placementGhost || placementPrefab == null || currentMode != ToolMode.Placement)
        {
            if (ghostInstance) DestroyGhost();
            return;
        }

        Vector3 scale = PlacementScale();
        if (ghostInstance != null && ghostSource == placementPrefab && ghostScale == scale) return;

        DestroyGhost();
        ghostSource = placementPrefab;
        ghostScale = scale;

        ghostInstance = Instantiate(placementPrefab);
        ghostInstance.name = "PlacementGhost";
        ghostInstance.transform.localScale = scale;

        foreach (Collider c in ghostInstance.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (Rigidbody rb in ghostInstance.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (MonoBehaviour mb in ghostInstance.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(mb);
        foreach (AudioSource a in ghostInstance.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(a);
        foreach (Light l in ghostInstance.GetComponentsInChildren<Light>(true)) DestroyImmediate(l);
        foreach (ParticleSystem ps in ghostInstance.GetComponentsInChildren<ParticleSystem>(true)) DestroyImmediate(ps);

        if (ghostTemplate == null)
        {
            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) { DestroyGhost(); return; }
            ghostTemplate = new Material(s);
            ghostTemplate.SetInt("_ZWrite", 0);
            ghostTemplate.renderQueue = 3000;
        }

        Color tint = ghostTint; tint.a = ghostAlpha;
        foreach (Renderer r in ghostInstance.GetComponentsInChildren<Renderer>(true))
        {
            Material src = r.sharedMaterial;
            Material g = new Material(ghostTemplate);
            if (src != null && src.mainTexture != null) g.mainTexture = src.mainTexture;
            g.color = tint;
            ghostMaterials.Add(g);

            int count = Mathf.Max(1, r.sharedMaterials.Length);
            Material[] arr = new Material[count];
            for (int i = 0; i < count; i++) arr[i] = g;
            r.sharedMaterials = arr;

            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        int layer = LayerMask.NameToLayer(placementLayerName);
        if (layer >= 0) SetLayerRecursive(ghostInstance, layer);

        ghostInstance.SetActive(false);
    }

    void UpdateGhost(Vector3 hit, bool visible)
    {
        EnsureGhost();
        if (ghostInstance == null) return;

        if (!visible)
        {
            if (ghostInstance.activeSelf) ghostInstance.SetActive(false);
            return;
        }

        if (!ghostInstance.activeSelf) ghostInstance.SetActive(true);
        SeatAtPoint(ghostInstance, hit);
    }

    bool TryGetWorldBounds(GameObject root, out Bounds bounds, bool verbose = false)
    {
        bounds = default;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        bool any = false;

        foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            Mesh m = mf.sharedMesh;
            Matrix4x4 mtx = mf.transform.localToWorldMatrix;
            bool exact = false;

            if (m.isReadable)
            {
                m.GetVertices(placementVtx);
                for (int i = 0; i < placementVtx.Count; i++)
                {
                    Vector3 w = mtx.MultiplyPoint3x4(placementVtx[i]);
                    if (w.x < min.x) min.x = w.x;
                    if (w.y < min.y) min.y = w.y;
                    if (w.z < min.z) min.z = w.z;
                    if (w.x > max.x) max.x = w.x;
                    if (w.y > max.y) max.y = w.y;
                    if (w.z > max.z) max.z = w.z;
                }
                exact = placementVtx.Count > 0;
                any |= exact;
            }

            if (!exact)
            {
                Bounds wb = TransformBounds(m.bounds, mtx);
                min = Vector3.Min(min, wb.min);
                max = Vector3.Max(max, wb.max);
                any = true;
                if (verbose && placementDebugLog)
                    Debug.LogWarning("[PLACE] меш " + m.name + " не readable — включи Read/Write Enabled");
            }
        }

        foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null) continue;
            Bounds wb = TransformBounds(smr.localBounds, smr.transform.localToWorldMatrix);
            min = Vector3.Min(min, wb.min);
            max = Vector3.Max(max, wb.max);
            any = true;
        }

        if (!any) return false;
        bounds = new Bounds((min + max) * 0.5f, max - min);
        return true;
    }

    static Bounds TransformBounds(Bounds local, Matrix4x4 m)
    {
        Vector3 c = m.MultiplyPoint3x4(local.center);
        Vector3 e = local.extents;
        Vector3 ex = m.MultiplyVector(new Vector3(e.x, 0f, 0f));
        Vector3 ey = m.MultiplyVector(new Vector3(0f, e.y, 0f));
        Vector3 ez = m.MultiplyVector(new Vector3(0f, 0f, e.z));
        Vector3 ext = new Vector3(
            Mathf.Abs(ex.x) + Mathf.Abs(ey.x) + Mathf.Abs(ez.x),
            Mathf.Abs(ex.y) + Mathf.Abs(ey.y) + Mathf.Abs(ez.y),
            Mathf.Abs(ex.z) + Mathf.Abs(ey.z) + Mathf.Abs(ez.z));
        return new Bounds(c, ext * 2f);
    }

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
        return Mathf.Lerp(maxY, sum / count, Mathf.Clamp01(placementSeatBlend));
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

    // =========================================================
    // Вода и высотная покраска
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
        float radius = brushSize * soilHaloMultiplier;
        float amount = signedStrength < 0f ? digSoilAmount : raiseSoilAmount;

        RectInt bounds = GetAlphaBoundsForPaint(worldPos, radius);
        if (bounds.width <= 0 || bounds.height <= 0) return;
        float[,,] oldAlphas = data.GetAlphamaps(bounds.x, bounds.y, bounds.width, bounds.height);

        RectInt touched = TerrainDeformer.BlendLayerCapped(
            targetTerrain, worldPos, radius, soilLayerIndex, amount, soilBlend);
        if (touched.width <= 0 || touched.height <= 0) return;

        float[,,] newAlphas = data.GetAlphamaps(bounds.x, bounds.y, bounds.width, bounds.height);
        RectInt hr = TerrainMaterialShaper.ApplyMaterialShape(
            targetTerrain, bounds, oldAlphas, newAlphas, materialLibrary.profiles,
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
    static readonly Color SelectedColor = new Color32(38, 73, 60, 255);
    static readonly Color ChevronOffColor = new Color32(86, 104, 100, 255);
    static readonly Color SliderHoverTint = new Color32(196, 250, 224, 255);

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
        autoPaintImage = autoPaintButton.targetGraphic as Image;

        exposeSoilButton = MakeButton("ExposeSoil", "Вскопанная земля: ВКЛ", new Vector2(48, 340), new Vector2(456, 50));
        exposeSoilButton.onClick.AddListener(() => { exposeSoilOnDeform = !exposeSoilOnDeform; UpdateUI(); });
        exposeSoilLabel = exposeSoilButton.GetComponentInChildren<TMP_Text>();
        exposeSoilImage = exposeSoilButton.targetGraphic as Image;

        digButton = MakeModeButton("Dig", "Копать", ToolMode.Dig, out digUnderline);
        raiseButton = MakeModeButton("Raise", "Насыпать", ToolMode.Raise, out raiseUnderline);
        waterButton = MakeModeButton("Water", "Вода", ToolMode.Water, out waterUnderline);
        paintButton = MakeModeButton("Paint", "Покраска", ToolMode.Paint, out paintUnderline);
        placementButton = MakeModeButton("Placement", "Объекты", ToolMode.Placement, out placementUnderline);
        modeImages = new[]
        {
            digButton.targetGraphic as Image, raiseButton.targetGraphic as Image,
            waterButton.targetGraphic as Image, paintButton.targetGraphic as Image,
            placementButton.targetGraphic as Image
        };

        // --- вкладка Objects ---
        placementTitleText = MakeText("PlacementSection", "ВЫБЕРИТЕ ОБЪЕКТ", new Vector2(46, 105), new Vector2(350, 26), 16);
        placementTitleText.color = AccentColor;

        for (int i = 0; i < placementCatalog.Count; i++)
        {
            int index = i;
            Button button = MakeButton("Object" + i, "", new Vector2(46 + (i % 4) * 91, 142 + ((i % 8) / 4) * 82), new Vector2(76, 68));
            button.onClick.AddListener(() => SelectPlacement(index));
            placementButtonImages.Add(button.targetGraphic as Image);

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
        }

        placementNameText = MakeText("SelectedObject", "", new Vector2(46, 296), new Vector2(330, 24), 18);
        placementNameText.color = MutedColor;

        previousObjectsButton = MakeChevronButton("PreviousObjects", new Vector2(420, 294), new Vector2(43, 30), true, out prevObjectsBars);
        nextObjectsButton = MakeChevronButton("NextObjects", new Vector2(470, 294), new Vector2(43, 30), false, out nextObjectsBars);
        previousObjectsButton.onClick.AddListener(() => { placementPage = Mathf.Max(0, placementPage - 1); UpdateUI(); });
        nextObjectsButton.onClick.AddListener(() => { placementPage = Mathf.Min((placementButtons.Count - 1) / 8, placementPage + 1); UpdateUI(); });

        placementRotateLabel = MakeText("RotationLabel", "Поворот", new Vector2(46, 328), new Vector2(100, 24), 17);
        placementRotateLabel.color = MutedColor;
        placementYawSlider = MakeSlider("YawSlider", new Vector2(150, 330), new Vector2(230, 22), 0f, 360f, placementYaw);
        placementYawSlider.onValueChanged.AddListener(v => placementYaw = v);
        placementYawValue = MakeText("YawValue", "", new Vector2(386, 328), new Vector2(60, 24), 17);
        placementYawValue.alignment = TextAlignmentOptions.Right;
        placementYawReset = MakeButton("YawReset", "0", new Vector2(452, 326), new Vector2(32, 28));
        placementYawReset.onClick.AddListener(() => { placementYaw = 0f; if (placementYawSlider) placementYawSlider.SetValueWithoutNotify(0f); UpdateUI(); });
        TMP_Text resetLabel = placementYawReset.GetComponentInChildren<TMP_Text>();
        if (resetLabel) resetLabel.fontSize = 17;

        placementAlignButton = MakeButton("AlignTerrain", "Наклон по рельефу: ВКЛ", new Vector2(46, 360), new Vector2(476, 26));
        placementAlignButton.onClick.AddListener(() => { placementAlignToTerrain = !placementAlignToTerrain; UpdateUI(); });
        placementAlignLabel = placementAlignButton.GetComponentInChildren<TMP_Text>();
        if (placementAlignLabel) placementAlignLabel.fontSize = 16;

        // --- вкладка Water ---
        waterRateText = MakeText("WaterRate", "Скорость", new Vector2(48, 112), new Vector2(200, 36), 27);
        waterRateValueText = MakeText("WaterRateValue", "", new Vector2(400, 116), new Vector2(110, 30), 21);
        waterRateSlider = MakeSlider("WaterRateSlider", new Vector2(48, 160), new Vector2(448, 28), 1f, 80f, waterPourRate);
        waterRateSlider.onValueChanged.AddListener(v => waterPourRate = v);

        removeLastWaterButton = MakeButton("RemoveLastWater", "Отменить последнюю воду", new Vector2(48, 215), new Vector2(456, 62));
        removeLastWaterButton.onClick.AddListener(RemoveLastWater);
        clearWaterButton = MakeButton("ClearWater", "Удалить всю воду", new Vector2(48, 292), new Vector2(456, 62));
        clearWaterButton.onClick.AddListener(ClearAllWater);

        // --- слои покрытий ---
        TerrainLayer[] layers = targetTerrain && targetTerrain.terrainData ? targetTerrain.terrainData.terrainLayers : System.Array.Empty<TerrainLayer>();
        for (int i = 0; i < layers.Length; i++)
        {
            int index = i;
            Button button = MakeButton("Layer" + i, "", new Vector2(46 + (i % 4) * 91, 142 + ((i % 8) / 4) * 82), new Vector2(76, 68));
            button.onClick.AddListener(() => { paintLayer = index; UpdateUI(); });
            layerButtonImages.Add(button.targetGraphic as Image);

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

        previousLayersButton = MakeChevronButton("PreviousLayers", new Vector2(307, 297), new Vector2(43, 32), true, out prevLayersBars);
        nextLayersButton = MakeChevronButton("NextLayers", new Vector2(358, 297), new Vector2(43, 32), false, out nextLayersBars);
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

    UIFeedback AttachFeedback(GameObject go, Graphic[] tints, RectTransform scaleRect,
        float hoverScale, float pressScale, Color tint)
    {
        UIFeedback fb = go.AddComponent<UIFeedback>();
        fb.tintTargets = tints;
        fb.scaleRect = scaleRect;
        fb.hoverScale = hoverScale;
        fb.pressScale = pressScale;
        fb.hoverTint = tint;
        fb.Init(true);
        return fb;
    }

    Button MakeButton(string name, string label, Vector2 position, Vector2 size)
    {
        Image image = MakeImage(name, uiRoot.transform, position, size, ButtonColor);
        ApplyRounded(image);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;

        TMP_Text text = MakeText(name + "Label", label, Vector2.zero, size, 22);
        text.transform.SetParent(image.transform, false);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        text.alignment = TextAlignmentOptions.Center;

        AttachFeedback(image.gameObject, new Graphic[] { image }, image.rectTransform, 1.035f, 0.965f, AccentColor);
        return button;
    }

    void SetButtonColors(Button button, Color normal)
    {
        if (button == null) return;
        ColorBlock colors = button.colors;
        colors.normalColor = normal;
        colors.highlightedColor = Color.Lerp(normal, AccentColor, 0.24f);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = Color.Lerp(normal, AccentColor, 0.40f);
        colors.disabledColor = new Color32(39, 48, 49, 150);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.12f;
        button.colors = colors;
        if (button.targetGraphic != null) button.targetGraphic.color = normal;
    }

    Button MakeChevronButton(string name, Vector2 position, Vector2 size, bool pointLeft, out Image[] bars)
    {
        Button button = MakeButton(name, "", position, size);
        bars = new Image[2];

        const float len = 13f, thick = 3f;
        float tipX = pointLeft ? -4f : 4f;
        float a1 = pointLeft ? 45f : 135f;
        float a2 = pointLeft ? -45f : 225f;

        for (int i = 0; i < 2; i++)
        {
            Image bar = MakeImage(name + "Bar" + i, button.transform, Vector2.zero, new Vector2(len, thick), AccentColor);
            bar.raycastTarget = false;
            RectTransform r = bar.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = new Vector2(tipX, 0f);
            r.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? a1 : a2);
            bars[i] = bar;
        }
        return button;
    }

    void SetChevronState(Button button, Image[] bars, bool visible, bool interactable)
    {
        if (button == null) return;
        button.gameObject.SetActive(visible);
        button.interactable = interactable;
        if (bars == null) return;
        Color c = interactable ? AccentColor : ChevronOffColor;
        for (int i = 0; i < bars.Length; i++) if (bars[i]) bars[i].color = c;
    }

    Button MakeModeButton(string name, string label, ToolMode mode, out Image underline)
    {
        Button button = MakeButton(name, label, Vector2.zero, new Vector2(142, 54));
        button.onClick.AddListener(() => { CompleteActiveActions(); currentMode = mode; UpdateUI(); });
        underline = MakeImage("Selected", button.transform, new Vector2(17, 54), new Vector2(108, 4), AccentColor);
        underline.raycastTarget = false;
        UIFeedback fb = button.GetComponent<UIFeedback>();
        if (fb) { fb.hoverScale = 1.05f; fb.pressScale = 0.95f; fb.hoverBlend = 0.26f; }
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
        track.rectTransform.sizeDelta = new Vector2(0, 44);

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
        handleAreaRect.sizeDelta = Vector2.zero;

        Image handle = MakeImage("Handle", handleArea.transform, Vector2.zero, new Vector2(22, 22), AccentColor);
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
        slider.transition = Selectable.Transition.None;
        slider.value = value;

        AttachFeedback(track.gameObject, new Graphic[] { bar, handle }, handle.rectTransform, 1.22f, 0.90f, SliderHoverTint);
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
        bool placement = currentMode == ToolMode.Placement;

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
            ToolMode.Placement => "Поворот: ползунок или кнопки силы. Превью показывает посадку.",
            _ => ""
        };

        Button[] modes = { digButton, raiseButton, waterButton, paintButton, placementButton };
        Image[] underlines = { digUnderline, raiseUnderline, waterUnderline, paintUnderline, placementUnderline };
        ToolMode[] values = { ToolMode.Dig, ToolMode.Raise, ToolMode.Water, ToolMode.Paint, ToolMode.Placement };
        for (int i = 0; i < modes.Length; i++)
        {
            modes[i].GetComponent<RectTransform>().anchoredPosition = new Vector2(24 + i * 152, -428);
            underlines[i].gameObject.SetActive(currentMode == values[i]);
            if (modeImages != null && modeImages[i])
                modeImages[i].color = currentMode == values[i] ? SelectedColor : ButtonColor;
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
        strengthValueText.rectTransform.anchoredPosition = new Vector2(420, -204);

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
        SetChevronState(previousLayersButton, prevLayersBars, pagedLayers, layerPage > 0);
        SetChevronState(nextLayersButton, nextLayersBars, pagedLayers, (layerPage + 1) * 8 < layerButtons.Count);

        placementTitleText.gameObject.SetActive(placement);
        if (placementNameText) placementNameText.gameObject.SetActive(placement);
        if (placementRotateLabel) placementRotateLabel.gameObject.SetActive(placement);
        if (placementYawSlider) placementYawSlider.gameObject.SetActive(placement);
        if (placementYawValue) placementYawValue.gameObject.SetActive(placement);
        if (placementYawReset) placementYawReset.gameObject.SetActive(placement);
        if (placementAlignButton) placementAlignButton.gameObject.SetActive(placement);

        bool pagedObjects = placement && placementButtons.Count > 8;
        SetChevronState(previousObjectsButton, prevObjectsBars, pagedObjects, placementPage > 0);
        SetChevronState(nextObjectsButton, nextObjectsBars, pagedObjects, (placementPage + 1) * 8 < placementButtons.Count);

        for (int i = 0; i < placementButtons.Count; i++)
        {
            placementButtons[i].gameObject.SetActive(placement && i / 8 == placementPage);
            if (placementButtonImages[i])
                placementButtonImages[i].color = i == placementIndex ? AccentColor : TrackColor;
        }
        if (placementNameText && placementCatalog.Count > 0 &&
            placementIndex >= 0 && placementIndex < placementCatalog.Count)
            placementNameText.text = placementCatalog[placementIndex].name;

        if (placementYawSlider) placementYawSlider.SetValueWithoutNotify(placementYaw);
        if (placementYawValue)
        {
            placementYawValue.text = Mathf.RoundToInt(placementYaw) + "°";
            placementYawValue.color = MutedColor;
        }
        if (placementAlignLabel) placementAlignLabel.text = placementAlignToTerrain ? "Наклон по рельефу: ВКЛ" : "Наклон по рельефу: ВЫКЛ";
        SetButtonColors(placementAlignButton, placementAlignToTerrain ? SelectedColor : ButtonColor);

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
        if (autoPaintImage) autoPaintImage.color = autoPaintByHeight ? SelectedColor : ButtonColor;

        paintLayerText.text = GetLayerName(paintLayer);
        for (int i = 0; i < layerButtons.Count; i++)
        {
            layerButtons[i].gameObject.SetActive(paint && i / 8 == layerPage);
            if (layerButtonImages[i])
                layerButtonImages[i].color = i == paintLayer ? AccentColor : TrackColor;
        }

        exposeSoilButton.gameObject.SetActive(terrain);
        if (exposeSoilLabel) exposeSoilLabel.text = exposeSoilOnDeform ? "Вскопанная земля: ВКЛ" : "Вскопанная земля: ВЫКЛ";
        if (exposeSoilImage) exposeSoilImage.color = exposeSoilOnDeform ? SelectedColor : ButtonColor;
    }
}