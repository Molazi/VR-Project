using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class GameManager : MonoBehaviour
{
    public enum ToolMode
    {
        Dig,
        Raise,
        Paint,
        Water,
        Placement
    }

    public enum CollisionMode
    {
        Auto,
        MeshConvex,
        MeshExact,
        BoxOnly,
        None
    }

    // --- Вода ---

    [Header("Вода")]
    public Material waterMaterial;
    public float waterPourRate = 14f;

    private WaterSystem _waterSystem;
    private float _nextWaterParticleTime;

    // --- Инструменты ---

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

    // --- Целевой рельеф ---

    public Terrain targetTerrain;
    public MaterialProfileLibraryAsset materialLibraryAsset;

    private MaterialProfileLibrary _materialLibrary;

    // --- Размещение объектов ---

    public GameObject placementPrefab;
    public Vector3 placementScale = Vector3.one;
    public float placementSink = 1f;
    public float placementIndicatorRadius = 0.5f;

    [Header("Каталог объектов")]
    public string placementResourcesFolder = "PlacementAssets";

    [Range(64, 256)]
    public int placementPreviewSize = 128;

    [Header("Посадка объекта")]
    public bool placementScaleIsMultiplier = true;
    public bool placementSinkRelative = true;

    [Range(0f, 0.5f)]
    public float placementSinkFraction = 0.08f;

    [Range(2, 9)]
    public int placementSampleGrid = 5;

    [Range(0f, 1f)]
    public float placementSeatBlend = 0.65f;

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
    [Range(0f, 360f)]
    public float placementYaw = 0f;
    public float placementYawStep = 15f;
    public bool placementGhost = true;

    [Range(0.05f, 0.9f)]
    public float ghostAlpha = 0.35f;

    public Color ghostTint = new Color32(112, 227, 177, 255);
    public InputActionProperty rotateLeftAction;
    public InputActionProperty rotateRightAction;

    private float _rotateLeftNextTime;
    private float _rotateRightNextTime;

    [Header("Наклон по рельефу")]
    public bool placementAlignToTerrain = true;

    [Range(0f, 1f)]
    public float placementAlignStrength = 1f;

    [Tooltip("Дополнительное заглубление на склоне: компенсация нижнего угла, ушедшего вниз по склону")]
    [Range(0f, 1f)]
    public float placementSlopeSink = 0.5f;

    [Header("Индикатор")]
    [Range(12, 128)]
    public int placementOutlinePoints = 64;
    public bool placementShowDimensions = true;

    [Range(0.005f, 0.1f)]
    public float ringCacheStep = 0.02f;

    // Опорные метрики ассета в yaw-ориентации — общие для превью и установки
    private GameObject _metricsPrefab;
    private Vector3 _metricsScale = new Vector3(float.NaN, 0f, 0f);
    private float _metricsYaw = float.NaN;
    private bool _isMetricsValid;
    private float _metricsBottomOffset;
    private Vector3 _metricsSize;
    private Vector2 _metricsCenterXZ;
    private readonly List<Vector2> _placementFootprint = new();
    private GameObject _footprintPrefab;
    private Vector3 _footprintScale = new Vector3(float.NaN, 0f, 0f);
    private float _footprintYaw = float.NaN;
    private Vector2 _placementFootprintSize;
    private float _placementAssetHeight;
    private int _lastHintPlacement = int.MinValue;
    private readonly List<GameObject> _placementCatalog = new();
    private readonly List<Button> _placementButtons = new();
    private readonly List<Image> _placementButtonImages = new();
    private readonly List<Texture2D> _createdTextures = new();
    private int _placementIndex;
    private int _placementPage;
    private Button _previousObjectsButton;
    private Button _nextObjectsButton;
    private Image[] _previousObjectsBars;
    private Image[] _nextObjectsBars;
    private Image[] _previousLayersBars;
    private Image[] _nextLayersBars;
    private TMP_Text _placementNameText;
    private TMP_Text _placementRotateLabel;
    private TMP_Text _placementYawValue;
    private Slider _placementYawSlider;
    private Button _placementYawReset;
    private Button _placementAlignButton;
    private TMP_Text _placementAlignLabel;
    private static readonly List<Vector3> _placementVertices = new List<Vector3>(8192);
    private GameObject _ghostInstance;
    private GameObject _ghostSource;
    private Vector3 _ghostScale = new Vector3(float.NaN, 0f, 0f);
    private readonly List<Material> _ghostMaterials = new();
    private Material _ghostTemplate;
    private const int RingSegments = 48;
    private readonly float[] _ringHeights = new float[RingSegments];
    private Vector2 _ringCacheCenter = new Vector2(float.NaN, float.NaN);
    private float _ringCacheRadius = float.NaN;
    private int _ringCacheVersion = -1;
    private readonly List<float> _outlineHeights = new();
    private Vector2 _outlineCacheCenter = new Vector2(float.NaN, float.NaN);
    private int _outlineCacheVersion = -1;
    private int _outlineCacheCount = -1;
    private int _terrainVersion;

    // --- Частицы ---

    private ParticlePool _particles;
    private Color[] _layerColors;

    // --- Луч ---

    [Header("Настройки луча")]
    public float rayDownAngle = 20f;

    [Header("Вид лазера")]
    public Color laserColor = Color.red;
    public Color digRingColor = new Color(1f, 0.45f, 0f);
    public Color raiseRingColor = new Color(0.15f, 1f, 0.3f);
    public Color paintRingColor = new Color(0.7f, 0.3f, 1f);
    public float laserWidth = 0.02f;

    // --- Активация ---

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

    private float _brushBiggerNextTime;
    private float _brushSmallerNextTime;
    private float _strengthUpNextTime;
    private float _strengthDownNextTime;

    // --- Высотные слои ---

    [Header("Высотные слои текстур")]
    public int grassLayerIndex = 0;
    public int soilLayerIndex = 1;
    public int rockLayerIndex = 2;
    public float rockHeight = 50f;
    public float soilHeight = 100f;

    // --- Интерфейс ---

    private GameObject _uiRoot;
    private bool _isUiActive = false;
    private TMP_Text _strengthText;
    private TMP_Text _brushSizeText;
    private TMP_Text _paintLayerText;
    private TMP_Text _paintStrengthText;
    private Button _digButton;
    private Button _raiseButton;
    private Button _paintButton;
    private Button _waterButton;
    private Button _placementButton;
    private Image[] _modeImages;
    private Slider _strengthSlider;
    private Slider _brushSizeSlider;
    private Slider _paintStrengthSlider;
    private Button _clearWaterButton;
    private Button _removeLastWaterButton;
    private GameObject _defaultPlacementPrefab;
    private readonly List<Button> _layerButtons = new();
    private readonly List<Image> _layerButtonImages = new();
    private Button _previousLayersButton;
    private Button _nextLayersButton;
    private int _layerPage;
    private TMP_Text _radiusValueText;
    private TMP_Text _strengthValueText;
    private TMP_Text _paintValueText;
    private TMP_Text _toolNameText;
    private TMP_Text _toolDescriptionText;
    private TMP_Text _paintSectionText;
    private GameObject _infoCard;
    private GameObject _paintCard;
    private GameObject _paintParametersCard;
    private Image _digUnderline;
    private Image _raiseUnderline;
    private Image _waterUnderline;
    private Image _paintUnderline;
    private Image _placementUnderline;
    private TMP_Text _placementTitleText;
    private Sprite _roundedUISprite;
    private Sprite _handleSprite;
    private Texture2D _roundedUITexture;
    private Texture2D _handleTexture;
    private readonly List<Sprite> _createdSprites = new();
    private ToolMode _styledMode = (ToolMode)(-1);
    private Slider _waterRateSlider;
    private Slider _reliefSlider;
    private TMP_Text _waterRateText;
    private TMP_Text _waterRateValueText;
    private TMP_Text _reliefText;
    private TMP_Text _reliefValueText;
    private Button _autoPaintButton;
    private Button _exposeSoilButton;
    private TMP_Text _autoPaintLabel;
    private TMP_Text _exposeSoilLabel;
    private Image _autoPaintImage;
    private Image _exposeSoilImage;

    [Header("Меню на левом контроллере")]
    public Transform leftMenuAnchor;
    public Vector3 wristMenuOffset = new Vector3(0f, 0.22f, 0.12f);
    public Vector3 wristMenuEulerAngles = new Vector3(-25f, 0f, 0f);
    public Vector3 wristMenuScale = new Vector3(0.0012f, 0.0012f, 0.0012f);

    [Header("Резервное размещение меню")]
    public float uiDistance = 1.8f;
    public Vector3 uiScale = new Vector3(0.004f, 0.004f, 0.004f);

    private LineRenderer _laserLine;
    private Transform _rightController;
    private Transform _cachedLeftMenuAnchor;
    private float _leftMenuSearchTime = -1f;

    [Header("Подсказка кисти")]
    public bool showBrushHint = true;
    public bool hideHintWhenMenuOpen = true;
    public float brushHintHeight = 0.15f;
    public float brushHintFontSize = 0.15f;
    public float brushHintMinAboveTerrain = 0.6f;
    public Vector3 brushHintControllerOffset = new Vector3(0f, 0.06f, 0f);

    private TextMeshPro _brushHint;
    private string _lastHintText = "";
    private ToolMode _lastHintMode = (ToolMode)(-1);
    private float _lastHintBrush = float.NaN;
    private float _lastHintStrength = float.NaN;
    private float _lastHintPaint = float.NaN;
    private float _lastHintWaterRate = float.NaN;
    private float _lastHintYaw = float.NaN;
    private int _lastHintLayer = int.MinValue;
    private float[,] _originalHeights;
    private float[,,] _originalAlphamaps;
    private TerrainData _currentTerrainData;
    private readonly ActionHistory _actionHistory = new();
    private TerrainAction _activeTerrainAction;

    [Header("Деформация")]
    public float maxDeformMetersPerSecond = 25f;

    private float _terrainStepAccum;
    private float _terrainStepSeconds;

    [Header("Формирование рельефа")]
    [Range(0f, 2f)]
    public float reliefIntensity = 1f;

    [Range(1f, 8f)]
    public float weightSharpness = 3f;

    [Range(0.05f, 1f)]
    public float paintShapeBlend = 0.35f;

    public bool autoPaintByHeight = false;

    // Ширина перехода между высотными зонами и скорость автопокраски за один проход
    private const float HeightBlendMeters = 5f;
    private const float AutoPaintBlend = 0.5f;

    private bool _isAutoPaintWarningShown;

    [Header("Вскопанная земля")]
    public bool exposeSoilOnDeform = true;

    [Range(0f, 1f)]
    public float digSoilAmount = 0.9f;

    [Range(0f, 1f)]
    public float raiseSoilAmount = 1f;

    [Range(1f, 2f)]
    public float soilHaloMultiplier = 1.4f;

    [Range(0.05f, 1f)]
    public float soilBlend = 0.45f;

    [Tooltip("Как часто пересчитывается почва и автопокраска под кистью, с. Копание идёт чаще, на частоте Action Interval.")]
    [Range(0.03f, 0.5f)]
    [SerializeField]
    private float _soilUpdateInterval = 0.15f;

    private bool _isSurfacePending;
    private Vector3 _pendingSurfacePosition;
    private float _pendingSurfaceSign;
    private int _pendingSurfaceSteps;
    private float _lastSurfaceTime = -1f;

    private float SoilWorkRadius => brushSize * soilHaloMultiplier;

    private Vector3 PlacementScale() => placementScaleIsMultiplier
        ? Vector3.Scale(placementPrefab.transform.localScale, placementScale)
        : placementScale;

    private Quaternion YawRotation() =>
        Quaternion.Euler(0f, placementYaw, 0f) * placementPrefab.transform.rotation;

    // --- Инициализация ---

    private void Awake()
    {
        if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
        if (targetTerrain != null) _currentTerrainData = targetTerrain.terrainData;

        EnsureTerrainHeight();
        _waterSystem = gameObject.AddComponent<WaterSystem>();

        if (targetTerrain != null)
        {
            _waterSystem.Initialize(targetTerrain, ResolveWaterMaterial(), _actionHistory);
        }

        _particles = GetComponent<ParticlePool>();

        if (_particles == null) _particles = gameObject.AddComponent<ParticlePool>();

        _particles.Initialize(targetTerrain);

        if (materialLibraryAsset != null) _materialLibrary = materialLibraryAsset.library;

        if (_materialLibrary == null || _materialLibrary.profiles == null || _materialLibrary.profiles.Count == 0)
        {
            _materialLibrary = MaterialProfileLibrary.CreateDefault();
        }

        LoadPlacementCatalog();
        CreateUI();

        if (_uiRoot != null) _uiRoot.SetActive(false);

        CreateLaser();
        CreateBrushHint();
    }

    private void EnsureTerrainHeight()
    {
        if (_currentTerrainData == null) return;
        const float targetHeight = 200f;

        if (Mathf.Approximately(_currentTerrainData.size.y, targetHeight)) return;

        int resolution = _currentTerrainData.heightmapResolution;
        float[,] heights = _currentTerrainData.GetHeights(0, 0, resolution, resolution);
        float scale = _currentTerrainData.size.y / targetHeight;

        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                heights[y, x] = Mathf.Clamp01(heights[y, x] * scale);
            }
        }

        _currentTerrainData.size = new Vector3(_currentTerrainData.size.x, targetHeight, _currentTerrainData.size.z);
        _currentTerrainData.SetHeights(0, 0, heights);
        _currentTerrainData.SyncHeightmap();
        _terrainVersion++;
    }

    private Material ResolveWaterMaterial()
    {
        if (waterMaterial != null) return waterMaterial;
        Shader shader = Shader.Find("Custom/VRWater");

        if (shader == null)
        {
            Debug.LogError("Назначь Water Material (шейдер Custom/VRWater) в инспекторе GameManager.");

            return null;
        }

        return waterMaterial = new Material(shader);
    }

    private void Start()
    {
        if (_currentTerrainData != null)
        {
            int resolution = _currentTerrainData.heightmapResolution;
            _originalHeights = _currentTerrainData.GetHeights(0, 0, resolution, resolution);
            int alphaResolution = _currentTerrainData.alphamapResolution;
            _originalAlphamaps = _currentTerrainData.GetAlphamaps(0, 0, alphaResolution, alphaResolution);
        }

        CacheLayerColors();
        ResetTerrainToOriginal();
    }

    private void CacheLayerColors()
    {
        if (targetTerrain == null || targetTerrain.terrainData == null) return;
        TerrainLayer[] layers = targetTerrain.terrainData.terrainLayers;
        _layerColors = new Color[layers.Length];

        for (int i = 0; i < layers.Length; i++)
        {
            Texture2D texture = layers[i] ? layers[i].diffuseTexture : null;
            _layerColors[i] = ParticlePool.AverageTextureColor(texture, new Color(0.6f, 0.5f, 0.4f));
        }
    }

    private Color LayerColor(int index)
    {
        if (_layerColors != null && index >= 0 && index < _layerColors.Length) return _layerColors[index];

        return new Color(0.6f, 0.5f, 0.4f);
    }

    private int DominantLayer(Vector3 worldPos)
    {
        if (!targetTerrain) return 0;
        TerrainData terrainData = targetTerrain.terrainData;
        Vector3 localPos = worldPos - targetTerrain.transform.position;
        int x = Mathf.Clamp(
            Mathf.RoundToInt(localPos.x / terrainData.size.x * (terrainData.alphamapWidth - 1)),
            0, terrainData.alphamapWidth - 1);
        int y = Mathf.Clamp(
            Mathf.RoundToInt(localPos.z / terrainData.size.z * (terrainData.alphamapHeight - 1)),
            0, terrainData.alphamapHeight - 1);
        float[,,] alphamaps = terrainData.GetAlphamaps(x, y, 1, 1);
        int best = 0;
        float bestWeight = -1f;

        for (int layer = 0; layer < terrainData.alphamapLayers; layer++)
        {
            if (alphamaps[0, 0, layer] > bestWeight)
            {
                bestWeight = alphamaps[0, 0, layer];
                best = layer;
            }
        }

        return best;
    }

    private void OnDestroy()
    {
        ResetTerrainToOriginal();
        DestroyGhost();

        if (_ghostTemplate) Destroy(_ghostTemplate);
        if (_uiRoot) Destroy(_uiRoot);
        if (_roundedUISprite) Destroy(_roundedUISprite);
        if (_roundedUITexture) Destroy(_roundedUITexture);
        if (_handleSprite) Destroy(_handleSprite);
        if (_handleTexture) Destroy(_handleTexture);

        for (int i = 0; i < _createdSprites.Count; i++)
        {
            if (_createdSprites[i]) Destroy(_createdSprites[i]);
        }

        _createdSprites.Clear();

        for (int i = 0; i < _createdTextures.Count; i++)
        {
            if (_createdTextures[i]) Destroy(_createdTextures[i]);
        }

        _createdTextures.Clear();

        if (_defaultPlacementPrefab) Destroy(_defaultPlacementPrefab);
    }

    private void ResetTerrainToOriginal()
    {
        _isSurfacePending = false;
        _pendingSurfaceSteps = 0;
        _waterSystem?.ClearAllImmediate();
        _particles?.ClearAll();

        if (_currentTerrainData == null || _originalHeights == null) return;

        _currentTerrainData.SetHeights(0, 0, _originalHeights);

        if (_originalAlphamaps != null) _currentTerrainData.SetAlphamaps(0, 0, _originalAlphamaps);

        _currentTerrainData.SyncHeightmap();
        _terrainVersion++;
    }

    // --- Луч и подсказка ---

    private void CreateLaser()
    {
        GameObject laserObject = new GameObject("Laser");
        laserObject.transform.SetParent(transform);
        _laserLine = laserObject.AddComponent<LineRenderer>();
        _laserLine.startWidth = laserWidth;
        _laserLine.endWidth = laserWidth;
        Material material = new Material(Shader.Find("Sprites/Default"));
        material.SetInt("_ZTest", 8);
        material.renderQueue = 4000;
        _laserLine.material = material;
        _laserLine.startColor = laserColor;
        _laserLine.endColor = laserColor;
        _laserLine.positionCount = 2;
        _laserLine.enabled = false;
    }

    private void CreateBrushHint()
    {
        GameObject hintObject = new GameObject("BrushHint");
        hintObject.transform.SetParent(transform);
        _brushHint = hintObject.AddComponent<TextMeshPro>();
        _brushHint.fontSize = brushHintFontSize;
        _brushHint.rectTransform.sizeDelta = new Vector2(1.2f, 0.25f);
        _brushHint.alignment = TextAlignmentOptions.Center;
        _brushHint.color = Color.white;
        _brushHint.outlineWidth = 0.15f;
        _brushHint.outlineColor = Color.black;
        Material hintMaterial = new Material(_brushHint.fontSharedMaterial);
        hintMaterial.SetInt("_ZTest", 8);
        hintMaterial.SetInt("_ZTestMode", 8);
        hintMaterial.SetInt("unity_GUIZTestMode", 8);
        hintMaterial.renderQueue = 4000;
        hintMaterial.DisableKeyword("UNDERLAY_ON");
        _brushHint.fontMaterial = hintMaterial;
        MeshRenderer meshRenderer = hintObject.GetComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        hintObject.SetActive(false);
    }

    private void UpdateBrushHint(Vector3 brushCenter, bool brushVisible)
    {
        if (!_brushHint) return;
        bool isVisible = showBrushHint && !(hideHintWhenMenuOpen && _isUiActive);
        _brushHint.gameObject.SetActive(isVisible);

        if (!isVisible) return;

        bool isChanged = currentMode != _lastHintMode ||
            !Mathf.Approximately(brushSize, _lastHintBrush) ||
            !Mathf.Approximately(strength, _lastHintStrength) ||
            !Mathf.Approximately(paintStrength, _lastHintPaint) ||
            !Mathf.Approximately(waterPourRate, _lastHintWaterRate) ||
            !Mathf.Approximately(placementYaw, _lastHintYaw) ||
            paintLayer != _lastHintLayer ||
            _placementIndex != _lastHintPlacement;
        Transform controller = GetRightController();

        if (controller != null)
        {
            _brushHint.transform.SetParent(controller, false);
            _brushHint.transform.localPosition = brushHintControllerOffset;
            Camera mainCamera = Camera.main;

            if (mainCamera && (_brushHint.transform.position - mainCamera.transform.position).sqrMagnitude > 0.0001f)
            {
                _brushHint.transform.rotation = Quaternion.LookRotation(
                    _brushHint.transform.position - mainCamera.transform.position, mainCamera.transform.up);
            }
            else
            {
                _brushHint.transform.localRotation = Quaternion.identity;
            }
        }
        else if (Camera.main != null)
        {
            _brushHint.transform.SetParent(null);
            Camera mainCamera = Camera.main;
            _brushHint.transform.position = mainCamera.transform.position +
                mainCamera.transform.forward * 1.2f + mainCamera.transform.up * -0.3f;
            _brushHint.transform.rotation = Quaternion.LookRotation(_brushHint.transform.position - mainCamera.transform.position);
        }
        else
        {
            _brushHint.transform.SetParent(transform);
            _brushHint.transform.position = GetBrushHintPosition(brushCenter);
        }

        if (!isChanged && _lastHintText != "") return;

        string text = currentMode switch
        {
            ToolMode.Dig => $"Копание  •  Кисть {brushSize:F1} м  •  Сила {strength:F3}",
            ToolMode.Raise => $"Насыпь  •  Кисть {brushSize:F1} м  •  Сила {strength:F3}",
            ToolMode.Paint => $"Краска  •  Кисть {brushSize:F1} м  •  {paintStrength:F2}  •  {GetLayerName(paintLayer)}",
            ToolMode.Water => $"Вода  •  Удерживайте Grip  •  {waterPourRate:F0} м³/с",
            ToolMode.Placement => PlacementHintText(),
            _ => ""
        };
        _brushHint.text = text;
        _lastHintText = text;
        _lastHintMode = currentMode;
        _lastHintBrush = brushSize;
        _lastHintStrength = strength;
        _lastHintPaint = paintStrength;
        _lastHintWaterRate = waterPourRate;
        _lastHintYaw = placementYaw;
        _lastHintLayer = paintLayer;
        _lastHintPlacement = _placementIndex;
    }

    private string PlacementHintText()
    {
        string objectName = placementPrefab ? placementPrefab.name : "объект";
        string yaw = Mathf.RoundToInt(placementYaw) + "°";

        if (!placementShowDimensions || _placementFootprintSize.x <= 0f)
        {
            return "Размещение  •  " + objectName + "  •  " + yaw;
        }

        return "Размещение  •  " + objectName + "  •  " + yaw + "  •  " +
            _placementFootprintSize.x.ToString("F1") + " × " +
            _placementFootprintSize.y.ToString("F1") + " × " +
            _placementAssetHeight.ToString("F1") + " м";
    }

    private Vector3 GetBrushHintPosition(Vector3 brushCenter)
    {
        float groundY = brushCenter.y;

        if (targetTerrain != null) groundY = targetTerrain.SampleHeight(brushCenter) + targetTerrain.transform.position.y;

        return new Vector3(brushCenter.x,
            Mathf.Max(brushCenter.y + brushHintHeight, groundY + brushHintMinAboveTerrain), brushCenter.z);
    }

    // --- Обновление кадра ---

    private void Update()
    {
        if (toggleUIAction.action != null && toggleUIAction.action.WasPressedThisFrame()) ToggleUI();

        bool isGripPressed = activateAction.action != null && activateAction.action.IsPressed();
        bool isGripJustPressed = activateAction.action != null && activateAction.action.WasPressedThisFrame();
        UpdateLaser(isGripPressed);
        HandleBrushButtons();
        bool didDeformStep = false;

        if (!_isUiActive)
        {
            Transform controller = GetRightController();

            if (currentMode == ToolMode.Placement)
            {
                if (isGripJustPressed && controller != null) ExecuteAction(controller);
            }
            else if (currentMode == ToolMode.Water)
            {
                if (isGripJustPressed) _waterSystem.BeginSession();

                if (isGripPressed && controller != null && TryGetTerrainHit(controller, out Vector3 worldPos))
                {
                    _waterSystem.Pour(worldPos, waterPourRate * Time.deltaTime);

                    if (Time.time >= _nextWaterParticleTime)
                    {
                        _nextWaterParticleTime = Time.time + 0.25f;

                        if (_particles != null) _particles.EmitWater(worldPos);
                    }
                }
            }
            else if (isGripPressed && controller != null)
            {
                _terrainStepAccum += Time.deltaTime;

                if (_terrainStepAccum >= actionInterval)
                {
                    _terrainStepSeconds = Mathf.Min(_terrainStepAccum, 0.2f);
                    _terrainStepAccum = 0f;

                    if (_activeTerrainAction == null) _activeTerrainAction = new TerrainAction(_waterSystem);

                    ExecuteAction(controller);
                    didDeformStep = true;
                }
            }
        }

        // Почва и автопокраска считаются отдельно от копания и по возможности в другой кадр:
        // иначе две синхронизации террейна попадают на один кадр и дают пик в VR.
        if (_isSurfacePending)
        {
            float waited = Time.time - _lastSurfaceTime;

            if ((!didDeformStep && waited >= _soilUpdateInterval) || waited >= _soilUpdateInterval * 2f)
            {
                FlushPendingSurface();
            }
        }

        if (!isGripPressed) CompleteActiveActions();
        if (_isUiActive && _uiRoot != null) UpdateMenuAnchor();

        if (undoAction.action != null && undoAction.action.WasPressedThisFrame())
        {
            _actionHistory.Undo();
            _terrainVersion++;
        }

        if (redoAction.action != null && redoAction.action.WasPressedThisFrame())
        {
            _actionHistory.Redo();
            _terrainVersion++;
        }

        UpdateUI();
    }

    private bool TryGetTerrainHit(Transform controller, out Vector3 point)
    {
        Vector3 direction = Quaternion.AngleAxis(rayDownAngle, controller.right) * controller.forward;
        int mask = 1 << LayerMask.NameToLayer("Terrain");

        if (mask == 0) mask = -1;

        if (Physics.Raycast(new Ray(controller.position, direction), out RaycastHit hit, maxDistance, mask)
            && hit.collider.GetComponent<Terrain>())
        {
            point = hit.point;

            return true;
        }

        point = default;

        return false;
    }

    private void HandleBrushButtons()
    {
        if (ApplyBrushButton(brushBiggerAction, ref _brushBiggerNextTime)) ChangeBrushSize(brushButtonStep);
        if (ApplyBrushButton(brushSmallerAction, ref _brushSmallerNextTime)) ChangeBrushSize(-brushButtonStep);

        if (currentMode == ToolMode.Placement)
        {
            if (ApplyBrushButton(strengthUpAction, ref _strengthUpNextTime)) ChangeYaw(placementYawStep);
            if (ApplyBrushButton(strengthDownAction, ref _strengthDownNextTime)) ChangeYaw(-placementYawStep);
        }
        else
        {
            if (ApplyBrushButton(strengthUpAction, ref _strengthUpNextTime)) ChangeStrength(strengthButtonStep);
            if (ApplyBrushButton(strengthDownAction, ref _strengthDownNextTime)) ChangeStrength(-strengthButtonStep);
        }

        if (ApplyBrushButton(rotateLeftAction, ref _rotateLeftNextTime)) ChangeYaw(-placementYawStep);
        if (ApplyBrushButton(rotateRightAction, ref _rotateRightNextTime)) ChangeYaw(placementYawStep);
    }

    private bool ApplyBrushButton(InputActionProperty property, ref float nextTime)
    {
        if (property.action == null) return false;

        if (property.action.WasPressedThisFrame())
        {
            nextTime = Time.time + brushButtonHoldDelay;

            return true;
        }

        if (property.action.IsPressed() && Time.time >= nextTime)
        {
            nextTime = Time.time + brushButtonHoldRate;

            return true;
        }

        return false;
    }

    private void ChangeBrushSize(float delta)
    {
        brushSize = Mathf.Clamp(brushSize + delta, 0.1f, 10f);

        if (_brushSizeSlider) _brushSizeSlider.SetValueWithoutNotify(brushSize);
    }

    private void ChangeStrength(float delta)
    {
        if (currentMode == ToolMode.Paint)
        {
            paintStrength = Mathf.Clamp(paintStrength + delta, 0f, 2f);

            if (_paintStrengthSlider) _paintStrengthSlider.SetValueWithoutNotify(paintStrength);
        }
        else
        {
            strength = Mathf.Clamp(strength + delta * 0.05f, 0.001f, 0.05f);

            if (_strengthSlider) _strengthSlider.SetValueWithoutNotify(strength);
        }
    }

    private void ChangeYaw(float delta)
    {
        placementYaw = Mathf.Repeat(placementYaw + delta, 360f);

        if (_placementYawSlider) _placementYawSlider.SetValueWithoutNotify(placementYaw);
    }

    // --- Индикаторы ---

    private void UpdateLaser(bool isPressed)
    {
        if (!_laserLine) return;

        if (_isUiActive)
        {
            _laserLine.enabled = false;
            UpdateGhost(Vector3.zero, false);
            UpdateBrushHint(Vector3.zero, false);

            return;
        }

        Transform controller = GetRightController();

        if (!controller)
        {
            _laserLine.enabled = false;
            UpdateGhost(Vector3.zero, false);
            UpdateBrushHint(Vector3.zero, false);

            return;
        }

        Vector3 direction = Quaternion.AngleAxis(rayDownAngle, controller.right) * controller.forward;
        int mask = 1 << LayerMask.NameToLayer("Terrain");

        if (mask == 0) mask = -1;

        if (!Physics.Raycast(new Ray(controller.position, direction), out RaycastHit hit, maxDistance, mask))
        {
            _laserLine.enabled = false;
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

    private Vector2 QuantizeCenter(Vector3 center)
    {
        float inverseStep = 1f / Mathf.Max(0.005f, ringCacheStep);

        return new Vector2(Mathf.Round(center.x * inverseStep) / inverseStep,
            Mathf.Round(center.z * inverseStep) / inverseStep);
    }

    private void DrawBrushIndicator(Vector3 center, float radius = -1f)
    {
        Terrain terrain = targetTerrain;

        if (!terrain)
        {
            _laserLine.enabled = false;

            return;
        }

        const float heightOffset = 0.1f;
        _laserLine.enabled = true;
        _laserLine.useWorldSpace = true;
        _laserLine.loop = true;
        _laserLine.positionCount = RingSegments;
        _laserLine.widthMultiplier = 2f;
        Color ringColor = currentMode switch
        {
            ToolMode.Dig => digRingColor,
            ToolMode.Raise => raiseRingColor,
            ToolMode.Paint => paintRingColor,
            ToolMode.Water => new Color(0.2f, 0.6f, 1f),
            ToolMode.Placement => new Color(1f, 0.8f, 0.2f),
            _ => laserColor
        };
        _laserLine.startColor = ringColor;
        _laserLine.endColor = ringColor;
        float ringRadius = Mathf.Round((radius > 0f ? radius : brushSize) * 100f) / 100f;
        Vector2 quantizedCenter = QuantizeCenter(center);

        if (_ringCacheVersion != _terrainVersion || ringRadius != _ringCacheRadius || quantizedCenter != _ringCacheCenter)
        {
            float terrainY = terrain.transform.position.y;

            for (int i = 0; i < RingSegments; i++)
            {
                float angle = i / (float)RingSegments * Mathf.PI * 2f;
                Vector3 point = new Vector3(quantizedCenter.x + Mathf.Cos(angle) * ringRadius, 0f,
                    quantizedCenter.y + Mathf.Sin(angle) * ringRadius);
                _ringHeights[i] = terrain.SampleHeight(point) + terrainY + heightOffset;
            }

            _ringCacheCenter = quantizedCenter;
            _ringCacheRadius = ringRadius;
            _ringCacheVersion = _terrainVersion;
        }

        for (int i = 0; i < RingSegments; i++)
        {
            float angle = i / (float)RingSegments * Mathf.PI * 2f;
            _laserLine.SetPosition(i, new Vector3(quantizedCenter.x + Mathf.Cos(angle) * ringRadius,
                _ringHeights[i], quantizedCenter.y + Mathf.Sin(angle) * ringRadius));
        }

        UpdateBrushHint(center, true);
    }

    private void DrawPlacementIndicator(Vector3 center)
    {
        EnsurePlacementFootprint();

        if (_placementFootprint.Count < 3)
        {
            DrawBrushIndicator(center, placementIndicatorRadius);

            return;
        }

        Terrain terrain = targetTerrain;

        if (!terrain)
        {
            _laserLine.enabled = false;

            return;
        }

        int pointCount = _placementFootprint.Count;
        _laserLine.enabled = true;
        _laserLine.useWorldSpace = true;
        _laserLine.loop = true;
        _laserLine.positionCount = pointCount;
        _laserLine.widthMultiplier = 2f;
        Color ringColor = new Color(1f, 0.8f, 0.2f);
        _laserLine.startColor = ringColor;
        _laserLine.endColor = ringColor;
        Vector2 quantizedCenter = QuantizeCenter(center);

        if (_outlineCacheVersion != _terrainVersion || _outlineCacheCount != pointCount ||
            quantizedCenter != _outlineCacheCenter)
        {
            if (_outlineHeights.Count != pointCount)
            {
                _outlineHeights.Clear();

                for (int i = 0; i < pointCount; i++)
                {
                    _outlineHeights.Add(0f);
                }
            }

            float terrainY = terrain.transform.position.y;

            for (int i = 0; i < pointCount; i++)
            {
                Vector2 offset = _placementFootprint[i];
                Vector3 point = new Vector3(quantizedCenter.x + offset.x, 0f, quantizedCenter.y + offset.y);
                _outlineHeights[i] = terrain.SampleHeight(point) + terrainY + 0.1f;
            }

            _outlineCacheCenter = quantizedCenter;
            _outlineCacheVersion = _terrainVersion;
            _outlineCacheCount = pointCount;
        }

        for (int i = 0; i < pointCount; i++)
        {
            Vector2 offset = _placementFootprint[i];
            _laserLine.SetPosition(i, new Vector3(quantizedCenter.x + offset.x, _outlineHeights[i], quantizedCenter.y + offset.y));
        }

        UpdateBrushHint(center, true);
    }

    private void EnsurePlacementFootprint()
    {
        if (placementPrefab == null)
        {
            _placementFootprint.Clear();
            _footprintPrefab = null;
            _outlineCacheVersion = -1;

            return;
        }

        Vector3 scale = PlacementScale();

        if (_footprintPrefab == placementPrefab && _footprintScale == scale &&
            Mathf.Approximately(_footprintYaw, placementYaw))
        {
            return;
        }

        _footprintPrefab = placementPrefab;
        _footprintScale = scale;
        _footprintYaw = placementYaw;
        _placementFootprint.Clear();
        _placementFootprintSize = Vector2.zero;
        _placementAssetHeight = 0f;
        _outlineCacheVersion = -1;
        Vector3 origin = new Vector3(0f, -5000f, 0f);
        GameObject instance = Instantiate(placementPrefab, origin, YawRotation());
        instance.SetActive(true);
        instance.transform.localScale = scale;
        List<Vector2> points = new List<Vector2>(4096);
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;
        float minY = float.MaxValue;
        float maxY = float.MinValue;

        foreach (MeshRenderer meshRenderer in instance.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!meshRenderer.enabled || !meshRenderer.gameObject.activeInHierarchy) continue;

            MeshFilter meshFilter = meshRenderer.GetComponent<MeshFilter>();

            if (meshFilter == null || meshFilter.sharedMesh == null) continue;

            Mesh mesh = meshFilter.sharedMesh;
            Matrix4x4 localToWorld = meshFilter.transform.localToWorldMatrix;

            if (mesh.isReadable)
            {
                mesh.GetVertices(_placementVertices);
                int step = Mathf.Max(1, _placementVertices.Count / 4096);

                for (int i = 0; i < _placementVertices.Count; i += step)
                {
                    Vector3 worldPoint = localToWorld.MultiplyPoint3x4(_placementVertices[i]);
                    Accumulate(points, worldPoint, origin, ref minX, ref maxX, ref minZ, ref maxZ, ref minY, ref maxY);
                }
            }
            else
            {
                Bounds bounds = mesh.bounds;
                Vector3 center = bounds.center;
                Vector3 extents = bounds.extents;

                for (int signX = -1; signX <= 1; signX += 2)
                {
                    for (int signY = -1; signY <= 1; signY += 2)
                    {
                        for (int signZ = -1; signZ <= 1; signZ += 2)
                        {
                            Vector3 worldPoint = localToWorld.MultiplyPoint3x4(center +
                                new Vector3(extents.x * signX, extents.y * signY, extents.z * signZ));
                            Accumulate(points, worldPoint, origin, ref minX, ref maxX, ref minZ, ref maxZ, ref minY, ref maxY);
                        }
                    }
                }
            }
        }

        Destroy(instance);

        if (points.Count < 3) return;

        _placementFootprintSize = new Vector2(maxX - minX, maxZ - minZ);
        _placementAssetHeight = maxY - minY;
        ConvexHull(points, _placementFootprint);
        SimplifyOutline(_placementFootprint, Mathf.Clamp(placementOutlinePoints, 12, 128));
    }

    private static void Accumulate(List<Vector2> points, Vector3 worldPoint, Vector3 origin,
        ref float minX, ref float maxX, ref float minZ, ref float maxZ, ref float minY, ref float maxY)
    {
        float offsetX = worldPoint.x - origin.x;
        float offsetZ = worldPoint.z - origin.z;
        float offsetY = worldPoint.y - origin.y;
        points.Add(new Vector2(offsetX, offsetZ));

        if (offsetX < minX) minX = offsetX;
        if (offsetX > maxX) maxX = offsetX;
        if (offsetZ < minZ) minZ = offsetZ;
        if (offsetZ > maxZ) maxZ = offsetZ;
        if (offsetY < minY) minY = offsetY;
        if (offsetY > maxY) maxY = offsetY;
    }

    private static float Cross2(Vector2 origin, Vector2 first, Vector2 second)
    {
        return (first.x - origin.x) * (second.y - origin.y) - (first.y - origin.y) * (second.x - origin.x);
    }

    private static void ConvexHull(List<Vector2> points, List<Vector2> hull)
    {
        hull.Clear();
        points.Sort((first, second) => first.x != second.x ? first.x.CompareTo(second.x) : first.y.CompareTo(second.y));
        int count = points.Count;

        if (count < 3)
        {
            hull.AddRange(points);

            return;
        }

        Vector2[] buffer = new Vector2[2 * count];
        int hullCount = 0;

        for (int i = 0; i < count; i++)
        {
            while (hullCount >= 2 && Cross2(buffer[hullCount - 2], buffer[hullCount - 1], points[i]) <= 0f)
            {
                hullCount--;
            }

            buffer[hullCount++] = points[i];
        }

        int lower = hullCount + 1;

        for (int i = count - 2; i >= 0; i--)
        {
            while (hullCount >= lower && Cross2(buffer[hullCount - 2], buffer[hullCount - 1], points[i]) <= 0f)
            {
                hullCount--;
            }

            buffer[hullCount++] = points[i];
        }

        for (int i = 0; i < hullCount - 1; i++)
        {
            hull.Add(buffer[i]);
        }
    }

    private static void SimplifyOutline(List<Vector2> hull, int maxPoints)
    {
        if (hull.Count <= maxPoints) return;
        List<Vector2> source = new List<Vector2>(hull);
        hull.Clear();

        for (int i = 0; i < maxPoints; i++)
        {
            hull.Add(source[Mathf.FloorToInt(i * (float)source.Count / maxPoints)]);
        }
    }

    private Transform GetRightController()
    {
        if (_rightController && _rightController.gameObject.activeInHierarchy &&
            (_rightController.name == "RightHand Controller" || _rightController.name == "Right Controller"))
        {
            return _rightController;
        }

        _rightController = null;

        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (candidate.name == "RightHand Controller" || candidate.name == "Right Controller")
            {
                _rightController = candidate;
                break;
            }
        }

        return _rightController;
    }

    private void ToggleUI()
    {
        if (!_uiRoot) return;
        _isUiActive = !_isUiActive;

        if (_isUiActive)
        {
            CompleteActiveActions();
            _terrainStepAccum = 0f;

            if (_laserLine) _laserLine.enabled = false;

            UpdateGhost(Vector3.zero, false);
            UpdateMenuAnchor();
            _uiRoot.SetActive(true);
        }
        else
        {
            _uiRoot.SetActive(false);
            _uiRoot.transform.SetParent(null);
        }

        UpdateUI();
    }

    private void UpdateMenuAnchor()
    {
        Transform controller = FindLeftMenuAnchor();
        Camera mainCamera = Camera.main;
        Transform parent = controller ? controller : (mainCamera ? mainCamera.transform : null);

        if (_uiRoot.transform.parent != parent) _uiRoot.transform.SetParent(parent, false);

        Vector3 position = controller
            ? wristMenuOffset
            : (mainCamera ? new Vector3(0, 0, uiDistance) : new Vector3(0, 2, 1.5f));
        Quaternion rotation = controller
            ? Quaternion.Euler(wristMenuEulerAngles)
            : (mainCamera ? Quaternion.identity : Quaternion.Euler(0, 180, 0));
        Vector3 scale = controller ? wristMenuScale : uiScale;

        if (_uiRoot.transform.localPosition != position) _uiRoot.transform.localPosition = position;
        if (_uiRoot.transform.localRotation != rotation) _uiRoot.transform.localRotation = rotation;
        if (_uiRoot.transform.localScale != scale) _uiRoot.transform.localScale = scale;
    }

    private Transform FindLeftMenuAnchor()
    {
        if (leftMenuAnchor && leftMenuAnchor.gameObject.activeInHierarchy) return leftMenuAnchor;
        if (_cachedLeftMenuAnchor && _cachedLeftMenuAnchor.gameObject.activeInHierarchy) return _cachedLeftMenuAnchor;

        _cachedLeftMenuAnchor = null;

        if (Time.unscaledTime - _leftMenuSearchTime < 1f) return null;

        _leftMenuSearchTime = Time.unscaledTime;
        string[] names = { "Left Controller", "LeftController", "Left Hand Controller", "LeftHand Controller" };

        foreach (string objectName in names)
        {
            GameObject found = GameObject.Find(objectName);

            if (found) return _cachedLeftMenuAnchor = found.transform;
        }

        return null;
    }

    // --- Действия инструментов ---

    private void ExecuteAction(Transform controller)
    {
        if (!targetTerrain) return;

        if (TryGetTerrainHit(controller, out Vector3 point)) PerformAction(point);
    }

    private void ApplyDeformTool(Vector3 worldPos, float signedStrength)
    {
        // Записываем только радиус копания: ореол почвы попадёт в снимок своего прохода.
        _activeTerrainAction.Record(targetTerrain, worldPos, brushSize, () => DeformTerrain(worldPos, signedStrength));

        if (_particles != null) _particles.EmitDeform(worldPos, LayerColor(DominantLayer(worldPos)));
    }

    private void DeformTerrain(Vector3 worldPos, float signedStrength)
    {
        TerrainDeformer.Deform(targetTerrain, worldPos, signedStrength, brushSize,
            minTerrainHeight, maxTerrainHeight, smoothingStrength);

        if (exposeSoilOnDeform || autoPaintByHeight)
        {
            // Почва и автопокраска копятся в отложенный проход — он заметно дороже копания.
            _isSurfacePending = true;
            _pendingSurfacePosition = worldPos;
            _pendingSurfaceSign = signedStrength;
            _pendingSurfaceSteps++;
        }

        _waterSystem?.NotifyTerrainChanged(GetHeightmapRect(worldPos, brushSize));
        _terrainVersion++;
    }

    private RectInt GetHeightmapRect(Vector3 worldPos, float radiusMeters)
    {
        TerrainData terrainData = targetTerrain.terrainData;
        Vector3 localPos = worldPos - targetTerrain.transform.position;
        int resolution = terrainData.heightmapResolution;
        int centerX = Mathf.RoundToInt(localPos.x / terrainData.size.x * (resolution - 1));
        int centerZ = Mathf.RoundToInt(localPos.z / terrainData.size.z * (resolution - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(radiusMeters / terrainData.size.x * (resolution - 1)), 1, resolution / 2);
        int xMin = Mathf.Max(0, centerX - radius);
        int xMax = Mathf.Min(resolution - 1, centerX + radius);
        int zMin = Mathf.Max(0, centerZ - radius);
        int zMax = Mathf.Min(resolution - 1, centerZ + radius);

        return new RectInt(xMin, zMin, xMax - xMin + 1, zMax - zMin + 1);
    }

    private RectInt GetAlphaBoundsForPaint(Vector3 worldPos, float radius)
    {
        TerrainData terrainData = targetTerrain.terrainData;
        Vector3 localPos = worldPos - targetTerrain.transform.position;
        int width = terrainData.alphamapWidth;
        int height = terrainData.alphamapHeight;
        int centerX = Mathf.RoundToInt(localPos.x / terrainData.size.x * (width - 1));
        int centerY = Mathf.RoundToInt(localPos.z / terrainData.size.z * (height - 1));
        int brushRadius = Mathf.Clamp(Mathf.CeilToInt(radius / terrainData.size.x * width), 1, Mathf.Max(1, width / 2));
        int xMin = Mathf.Max(0, centerX - brushRadius);
        int xMax = Mathf.Min(width - 1, centerX + brushRadius);
        int yMin = Mathf.Max(0, centerY - brushRadius);
        int yMax = Mathf.Min(height - 1, centerY + brushRadius);

        return new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1);
    }

    private void PerformAction(Vector3 worldPos)
    {
        switch (currentMode)
        {
            case ToolMode.Dig:
            case ToolMode.Raise:
                {
                    float sign = currentMode == ToolMode.Dig ? -1f : 1f;
                    float metersPerSecond = (strength / 0.05f) * maxDeformMetersPerSecond;
                    float delta = sign * metersPerSecond * _terrainStepSeconds / targetTerrain.terrainData.size.y;
                    ApplyDeformTool(worldPos, delta);
                    break;
                }
            case ToolMode.Paint:
                {
                    Vector3 paintPos = worldPos;
                    _activeTerrainAction.Record(targetTerrain, paintPos, brushSize, () =>
                    {
                        TerrainData terrainData = targetTerrain.terrainData;
                        RectInt bounds = GetAlphaBoundsForPaint(paintPos, brushSize);
                        float[,,] oldAlphas = terrainData.GetAlphamaps(bounds.x, bounds.y, bounds.width, bounds.height);
                        float[,,] newAlphas = (float[,,])oldAlphas.Clone();
                        TerrainDeformer.PaintTexture(targetTerrain, paintPos, brushSize, paintStrength, paintLayer, newAlphas);
                        RectInt heightBounds = TerrainMaterialShaper.ApplyMaterialShape(
                            targetTerrain, bounds, oldAlphas, newAlphas, _materialLibrary.profiles,
                            reliefIntensity, weightSharpness, paintShapeBlend);

                        if (heightBounds.width > 0 && heightBounds.height > 0) _waterSystem?.NotifyTerrainChanged(heightBounds);

                        _terrainVersion++;
                    });

                    if (_particles != null) _particles.EmitPaint(paintPos, LayerColor(paintLayer));

                    break;
                }
            case ToolMode.Placement:
                PlaceObject(worldPos);
                break;
        }
    }

    // --- Размещение объектов ---

    private void LoadPlacementCatalog()
    {
        _placementCatalog.Clear();

        if (!string.IsNullOrEmpty(placementResourcesFolder))
        {
            GameObject[] loaded = Resources.LoadAll<GameObject>(placementResourcesFolder);

            if (loaded != null)
            {
                foreach (GameObject prefab in loaded)
                {
                    if (prefab != null) _placementCatalog.Add(prefab);
                }
            }

            _placementCatalog.Sort((first, second) => string.CompareOrdinal(first.name, second.name));
        }

        if (placementPrefab != null && !_placementCatalog.Contains(placementPrefab))
        {
            _placementCatalog.Insert(0, placementPrefab);
        }

        if (_placementCatalog.Count == 0)
        {
            if (!placementPrefab) placementPrefab = _defaultPlacementPrefab = CreateDefaultPlacementPrefab();
            if (placementPrefab) _placementCatalog.Add(placementPrefab);
        }

        _placementIndex = 0;
        _placementPage = 0;

        if (_placementCatalog.Count > 0) placementPrefab = _placementCatalog[0];
    }

    private Sprite CreatePrefabPreview(GameObject prefab, int size, int slot)
    {
        if (prefab == null) return null;
        Vector3 origin = new Vector3(slot * 200f, -5000f, 0f);
        GameObject instance = Instantiate(prefab);
        instance.SetActive(true);
        instance.transform.position = origin;
        instance.transform.rotation = Quaternion.identity;
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);

        if (renderers.Length == 0)
        {
            Destroy(instance);

            return null;
        }

        Bounds bounds = renderers[0].bounds;

        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        float radius = Mathf.Max(bounds.extents.magnitude, 0.01f);
        GameObject cameraObject = new GameObject("PlacementPreviewCam");
        Camera previewCamera = cameraObject.AddComponent<Camera>();
        previewCamera.enabled = false;
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        previewCamera.fieldOfView = 35f;
        previewCamera.allowHDR = false;
        previewCamera.allowMSAA = false;
        float distance = radius / Mathf.Tan(previewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.2f;
        previewCamera.nearClipPlane = Mathf.Max(0.01f, distance - radius * 2f);
        previewCamera.farClipPlane = distance + radius * 2f;
        Vector3 direction = new Vector3(-0.55f, -0.45f, 0.7f).normalized;
        previewCamera.transform.position = bounds.center - direction * distance;
        previewCamera.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        RenderTexture renderTexture = RenderTexture.GetTemporary(
            size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previousActive = RenderTexture.active;
        previewCamera.targetTexture = renderTexture;
        previewCamera.Render();
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        RenderTexture.active = renderTexture;
        texture.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
        texture.Apply();
        RenderTexture.active = previousActive;
        previewCamera.targetTexture = null;
        RenderTexture.ReleaseTemporary(renderTexture);
        Destroy(cameraObject);
        Destroy(instance);
        _createdTextures.Add(texture);

        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
    }

    private void SelectPlacement(int index)
    {
        if (index < 0 || index >= _placementCatalog.Count) return;
        _placementIndex = index;
        placementPrefab = _placementCatalog[index];
        UpdateUI();
    }

    // Опорные метрики считаются один раз на (ассет, масштаб, yaw) — в ориентации БЕЗ наклона.
    private void EnsurePlacementMetrics()
    {
        if (placementPrefab == null)
        {
            _isMetricsValid = false;

            return;
        }

        Vector3 scale = PlacementScale();

        if (_isMetricsValid && _metricsPrefab == placementPrefab && _metricsScale == scale &&
            Mathf.Approximately(_metricsYaw, placementYaw))
        {
            return;
        }

        _metricsPrefab = placementPrefab;
        _metricsScale = scale;
        _metricsYaw = placementYaw;
        _isMetricsValid = false;
        Vector3 origin = new Vector3(0f, -7000f, 0f);
        GameObject probe = Instantiate(placementPrefab, origin, YawRotation());
        probe.SetActive(true);
        probe.transform.localScale = scale;

        if (TryGetWorldBounds(probe, out Bounds bounds))
        {
            _metricsBottomOffset = bounds.min.y - origin.y;
            _metricsSize = bounds.size;
            _metricsCenterXZ = new Vector2(bounds.center.x - origin.x, bounds.center.z - origin.z);
            _isMetricsValid = true;
        }

        Destroy(probe);
    }

    // ЕДИНАЯ посадка. Превью и реальный объект вызывают только её,
    // поэтому результат совпадает с превью один в один.
    private void SeatAtPoint(GameObject instance, Vector3 hit)
    {
        EnsurePlacementMetrics();
        Quaternion yawRotation = YawRotation();

        if (!_isMetricsValid)
        {
            instance.transform.rotation = yawRotation;
            instance.transform.position = hit + Vector3.down * placementSink;

            return;
        }

        Bounds probe = new Bounds(
            new Vector3(hit.x + _metricsCenterXZ.x,
                hit.y + _metricsBottomOffset + _metricsSize.y * 0.5f,
                hit.z + _metricsCenterXZ.y),
            _metricsSize);
        float groundY = SampleFootprintGround(probe, hit.y);
        float sink = placementSinkRelative ? _metricsSize.y * placementSinkFraction : placementSink;
        Quaternion rotation = yawRotation;

        if (placementAlignToTerrain && targetTerrain != null)
        {
            Vector3 normal = AverageTerrainNormal(hit, probe);

            if (normal.sqrMagnitude > 1e-6f)
            {
                Quaternion align = Quaternion.FromToRotation(Vector3.up, normal);
                rotation = Quaternion.Slerp(yawRotation, align * yawRotation, Mathf.Clamp01(placementAlignStrength));

                // Наклон уводит нижний угол вниз по склону, где земля ниже центра.
                // Добавляем заглубление, пропорциональное углу и полуширине основания.
                float tilt = Vector3.Angle(Vector3.up, normal) * Mathf.Clamp01(placementAlignStrength);
                float halfWidth = Mathf.Max(_metricsSize.x, _metricsSize.z) * 0.5f;
                sink += Mathf.Tan(Mathf.Min(tilt, 60f) * Mathf.Deg2Rad) * halfWidth * Mathf.Clamp01(placementSlopeSink);
            }
        }

        instance.transform.position = hit +
            Vector3.up * (groundY - (hit.y + _metricsBottomOffset) + placementYOffset - sink);
        instance.transform.rotation = rotation;

        if (placementDebugLog)
        {
            Debug.Log("[SEAT] " + instance.name +
                " yaw=" + placementYaw.ToString("F0") +
                " groundY=" + groundY.ToString("F3") +
                " bottomOffset=" + _metricsBottomOffset.ToString("F3") +
                " sink=" + sink.ToString("F3") +
                " posY=" + instance.transform.position.y.ToString("F3"));
        }
    }

    private Vector3 AverageTerrainNormal(Vector3 center, Bounds bounds)
    {
        Terrain terrain = targetTerrain;

        if (terrain == null || terrain.terrainData == null) return Vector3.up;

        TerrainData terrainData = terrain.terrainData;
        Vector3 position = terrain.transform.position;
        float radiusX = Mathf.Max(0.25f, bounds.size.x > 0f ? bounds.extents.x : 0.5f);
        float radiusZ = Mathf.Max(0.25f, bounds.size.z > 0f ? bounds.extents.z : 0.5f);
        Vector3 sum = Vector3.zero;
        int count = 0;

        for (int iz = -1; iz <= 1; iz++)
        {
            for (int ix = -1; ix <= 1; ix++)
            {
                float u = Mathf.Clamp01((center.x + ix * radiusX - position.x) / terrainData.size.x);
                float v = Mathf.Clamp01((center.z + iz * radiusZ - position.z) / terrainData.size.z);
                sum += terrainData.GetInterpolatedNormal(u, v);
                count++;
            }
        }

        return count > 0 ? (sum / count).normalized : Vector3.up;
    }

    private void PlaceObject(Vector3 worldPos)
    {
        if (!placementPrefab)
        {
            Debug.LogWarning("Назначьте Placement Prefab.");

            return;
        }

        CompleteActiveActions();
        GameObject instance = Instantiate(placementPrefab, worldPos, YawRotation());
        instance.SetActive(true);
        instance.transform.localScale = PlacementScale();
        PrepareInstance(instance);
        SeatAtPoint(instance, worldPos);
        _actionHistory.Add(new PlacementAction(placementPrefab, instance, PrepareInstance));
    }

    // --- Коллизия ---

    private void PrepareInstance(GameObject root)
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
        bool isAdded = false;

        foreach (MeshRenderer meshRenderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!meshRenderer.enabled || !meshRenderer.gameObject.activeInHierarchy) continue;

            MeshFilter meshFilter = meshRenderer.GetComponent<MeshFilter>();

            if (meshFilter == null || meshFilter.sharedMesh == null) continue;

            Mesh mesh = meshFilter.sharedMesh;
            GameObject meshObject = meshFilter.gameObject;

            if (collisionForceRebuild)
            {
                foreach (Collider collider in meshObject.GetComponents<Collider>())
                {
                    DestroyImmediate(collider);
                }
            }

            if (placementCollision == CollisionMode.BoxOnly)
            {
                AddLocalBox(meshObject, mesh.bounds);
                isAdded = true;
                continue;
            }

            bool isConvexRequired =
                placementCollision == CollisionMode.MeshConvex ||
                (placementCollision == CollisionMode.Auto &&
                 (hasBody || mesh.vertexCount <= convexVertexBudget));
            MeshCollider meshCollider = meshObject.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = mesh;
            meshCollider.convex = isConvexRequired;

            if (!ColliderHasShape(meshCollider))
            {
                meshCollider.convex = false;

                if (!ColliderHasShape(meshCollider))
                {
                    DestroyImmediate(meshCollider);
                    AddLocalBox(meshObject, mesh.bounds);

                    if (collisionDebugLog)
                    {
                        Debug.LogWarning("[COL] " + mesh.name + " — меш не приготовлен, поставлен бокс");
                    }
                }
            }

            isAdded = true;
        }

        if (!isAdded) AddRootBox(root);
        if (collisionDebugLog) LogCollision(root, "достроена");
    }

    private static bool ColliderHasShape(Collider collider)
    {
        if (collider == null) return false;
        if (collider is MeshCollider meshCollider && meshCollider.sharedMesh == null) return false;

        return collider.bounds.size.sqrMagnitude > 1e-8f;
    }

    private static bool HasUsableCollider(GameObject root)
    {
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
        {
            if (!collider.enabled || !collider.gameObject.activeInHierarchy) continue;
            if (ColliderHasShape(collider)) return true;
        }

        return false;
    }

    private static void AddLocalBox(GameObject meshObject, Bounds localBounds)
    {
        BoxCollider boxCollider = meshObject.AddComponent<BoxCollider>();
        boxCollider.center = localBounds.center;
        boxCollider.size = localBounds.size;
    }

    private void AddRootBox(GameObject root)
    {
        Matrix4x4 toLocal = root.transform.worldToLocalMatrix;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        bool hasAny = false;

        foreach (MeshFilter meshFilter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!meshFilter.gameObject.activeInHierarchy || meshFilter.sharedMesh == null) continue;

            Bounds bounds = TransformBounds(meshFilter.sharedMesh.bounds, toLocal * meshFilter.transform.localToWorldMatrix);
            min = Vector3.Min(min, bounds.min);
            max = Vector3.Max(max, bounds.max);
            hasAny = true;
        }

        if (!hasAny) return;

        BoxCollider boxCollider = root.AddComponent<BoxCollider>();
        boxCollider.center = (min + max) * 0.5f;
        boxCollider.size = max - min;
    }

    private void LogCollision(GameObject root, string origin)
    {
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
        {
            if (!collider.gameObject.activeInHierarchy) continue;

            string kind = collider is MeshCollider meshCollider
                ? (meshCollider.convex ? "MeshCollider convex" : "MeshCollider exact")
                : collider.GetType().Name;
            Debug.Log("[COL] " + root.name + " (" + origin + ") → " + kind +
                " shape=" + ColliderHasShape(collider) + " size=" + collider.bounds.size);
        }
    }

    [ContextMenu("Проверить коллизию всех ассетов каталога")]
    private void AuditCatalogCollisions()
    {
        List<GameObject> list = new List<GameObject>();

        if (!string.IsNullOrEmpty(placementResourcesFolder))
        {
            GameObject[] loaded = Resources.LoadAll<GameObject>(placementResourcesFolder);

            if (loaded != null)
            {
                foreach (GameObject prefab in loaded)
                {
                    if (prefab != null) list.Add(prefab);
                }
            }

            list.Sort((first, second) => string.CompareOrdinal(first.name, second.name));
        }

        if (list.Count == 0) list.AddRange(_placementCatalog);
        if (list.Count == 0 && placementPrefab != null) list.Add(placementPrefab);

        if (list.Count == 0)
        {
            Debug.LogWarning("[COL] Каталог пуст. Проверь Placement Resources Folder = '" + placementResourcesFolder + "'");

            return;
        }

        bool previousDebugLog = collisionDebugLog;
        collisionDebugLog = true;
        int withCollision = 0;
        int withoutCollision = 0;

        for (int i = 0; i < list.Count; i++)
        {
            GameObject probe = Instantiate(list[i], new Vector3(0f, -6000f, 0f), Quaternion.identity);
            probe.SetActive(true);
            PrepareInstance(probe);
            bool hasCollider = false;

            foreach (Collider collider in probe.GetComponentsInChildren<Collider>(true))
            {
                if (!collider.enabled || !collider.gameObject.activeInHierarchy) continue;

                if (ColliderHasShape(collider))
                {
                    hasCollider = true;
                    break;
                }
            }

            if (hasCollider)
            {
                withCollision++;
            }
            else
            {
                withoutCollision++;
            }

            Debug.Log("[COL] " + (i + 1) + "/" + list.Count + "  " + list[i].name + "  →  " + (hasCollider ? "есть" : "НЕТ"));
            DestroyImmediate(probe);
        }

        collisionDebugLog = previousDebugLog;
        Debug.Log("[COL] Проверка завершена: " + list.Count + " ассетов, с коллизией " + withCollision + ", без " + withoutCollision);
    }

    private static void SetLayerRecursive(GameObject target, int layer)
    {
        target.layer = layer;

        foreach (Transform child in target.transform)
        {
            SetLayerRecursive(child.gameObject, layer);
        }
    }

    // --- Призрак-предпросмотр ---

    private void DestroyGhost()
    {
        if (_ghostInstance) Destroy(_ghostInstance);

        _ghostInstance = null;
        _ghostSource = null;
        _ghostScale = new Vector3(float.NaN, 0f, 0f);

        for (int i = 0; i < _ghostMaterials.Count; i++)
        {
            if (_ghostMaterials[i]) Destroy(_ghostMaterials[i]);
        }

        _ghostMaterials.Clear();
    }

    private void EnsureGhost()
    {
        if (!placementGhost || placementPrefab == null || currentMode != ToolMode.Placement)
        {
            if (_ghostInstance) DestroyGhost();

            return;
        }

        Vector3 scale = PlacementScale();

        if (_ghostInstance != null && _ghostSource == placementPrefab && _ghostScale == scale) return;

        DestroyGhost();
        _ghostSource = placementPrefab;
        _ghostScale = scale;
        _ghostInstance = Instantiate(placementPrefab);
        _ghostInstance.name = "PlacementGhost";
        _ghostInstance.transform.localScale = scale;

        foreach (Collider collider in _ghostInstance.GetComponentsInChildren<Collider>(true))
        {
            DestroyImmediate(collider);
        }

        foreach (Rigidbody rigidbody in _ghostInstance.GetComponentsInChildren<Rigidbody>(true))
        {
            DestroyImmediate(rigidbody);
        }

        foreach (MonoBehaviour behaviour in _ghostInstance.GetComponentsInChildren<MonoBehaviour>(true))
        {
            DestroyImmediate(behaviour);
        }

        foreach (AudioSource audioSource in _ghostInstance.GetComponentsInChildren<AudioSource>(true))
        {
            DestroyImmediate(audioSource);
        }

        foreach (Light light in _ghostInstance.GetComponentsInChildren<Light>(true))
        {
            DestroyImmediate(light);
        }

        foreach (ParticleSystem particleSystem in _ghostInstance.GetComponentsInChildren<ParticleSystem>(true))
        {
            DestroyImmediate(particleSystem);
        }

        if (_ghostTemplate == null)
        {
            Shader shader = Shader.Find("Sprites/Default");

            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

            if (shader == null)
            {
                DestroyGhost();

                return;
            }

            _ghostTemplate = new Material(shader);
            _ghostTemplate.SetInt("_ZWrite", 0);
            _ghostTemplate.renderQueue = 3000;
        }

        Color tint = ghostTint;
        tint.a = ghostAlpha;

        foreach (Renderer renderer in _ghostInstance.GetComponentsInChildren<Renderer>(true))
        {
            Material source = renderer.sharedMaterial;
            Material ghostMaterial = new Material(_ghostTemplate);

            if (source != null && source.mainTexture != null) ghostMaterial.mainTexture = source.mainTexture;

            ghostMaterial.color = tint;
            _ghostMaterials.Add(ghostMaterial);
            int count = Mathf.Max(1, renderer.sharedMaterials.Length);
            Material[] materials = new Material[count];

            for (int i = 0; i < count; i++)
            {
                materials[i] = ghostMaterial;
            }

            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        int layer = LayerMask.NameToLayer(placementLayerName);

        if (layer >= 0) SetLayerRecursive(_ghostInstance, layer);

        _ghostInstance.SetActive(false);
    }

    private void UpdateGhost(Vector3 hit, bool isVisible)
    {
        EnsureGhost();

        if (_ghostInstance == null) return;

        if (!isVisible)
        {
            if (_ghostInstance.activeSelf) _ghostInstance.SetActive(false);

            return;
        }

        if (!_ghostInstance.activeSelf) _ghostInstance.SetActive(true);

        SeatAtPoint(_ghostInstance, hit);
    }

    private bool TryGetWorldBounds(GameObject root, out Bounds bounds, bool verbose = false)
    {
        bounds = default;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        bool hasAny = false;

        foreach (MeshRenderer meshRenderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!meshRenderer.enabled || !meshRenderer.gameObject.activeInHierarchy) continue;

            MeshFilter meshFilter = meshRenderer.GetComponent<MeshFilter>();

            if (meshFilter == null || meshFilter.sharedMesh == null) continue;

            Mesh mesh = meshFilter.sharedMesh;
            Matrix4x4 localToWorld = meshFilter.transform.localToWorldMatrix;
            bool isExact = false;

            if (mesh.isReadable)
            {
                mesh.GetVertices(_placementVertices);

                for (int i = 0; i < _placementVertices.Count; i++)
                {
                    Vector3 worldPoint = localToWorld.MultiplyPoint3x4(_placementVertices[i]);

                    if (worldPoint.x < min.x) min.x = worldPoint.x;
                    if (worldPoint.y < min.y) min.y = worldPoint.y;
                    if (worldPoint.z < min.z) min.z = worldPoint.z;
                    if (worldPoint.x > max.x) max.x = worldPoint.x;
                    if (worldPoint.y > max.y) max.y = worldPoint.y;
                    if (worldPoint.z > max.z) max.z = worldPoint.z;
                }

                isExact = _placementVertices.Count > 0;
                hasAny |= isExact;
            }

            if (!isExact)
            {
                Bounds worldBounds = TransformBounds(mesh.bounds, localToWorld);
                min = Vector3.Min(min, worldBounds.min);
                max = Vector3.Max(max, worldBounds.max);
                hasAny = true;

                if (verbose && placementDebugLog)
                {
                    Debug.LogWarning("[PLACE] меш " + mesh.name + " не readable — включи Read/Write Enabled");
                }
            }
        }

        foreach (SkinnedMeshRenderer skinnedRenderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!skinnedRenderer.enabled || !skinnedRenderer.gameObject.activeInHierarchy ||
                skinnedRenderer.sharedMesh == null) continue;

            Bounds worldBounds = TransformBounds(skinnedRenderer.localBounds, skinnedRenderer.transform.localToWorldMatrix);
            min = Vector3.Min(min, worldBounds.min);
            max = Vector3.Max(max, worldBounds.max);
            hasAny = true;
        }

        if (!hasAny) return false;

        bounds = new Bounds((min + max) * 0.5f, max - min);

        return true;
    }

    private static Bounds TransformBounds(Bounds local, Matrix4x4 matrix)
    {
        Vector3 center = matrix.MultiplyPoint3x4(local.center);
        Vector3 extents = local.extents;
        Vector3 axisX = matrix.MultiplyVector(new Vector3(extents.x, 0f, 0f));
        Vector3 axisY = matrix.MultiplyVector(new Vector3(0f, extents.y, 0f));
        Vector3 axisZ = matrix.MultiplyVector(new Vector3(0f, 0f, extents.z));
        Vector3 worldExtents = new Vector3(
            Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x),
            Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y),
            Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z));

        return new Bounds(center, worldExtents * 2f);
    }

    private float SampleFootprintGround(Bounds bounds, float fallbackY)
    {
        Terrain terrain = targetTerrain;

        if (terrain == null) return fallbackY;

        float terrainY = terrain.transform.position.y;
        int gridSize = Mathf.Clamp(placementSampleGrid, 2, 9);
        float maxY = float.NegativeInfinity;
        float sum = 0f;
        int count = 0;

        for (int iz = 0; iz < gridSize; iz++)
        {
            float z = Mathf.Lerp(bounds.min.z, bounds.max.z, iz / (float)(gridSize - 1));

            for (int ix = 0; ix < gridSize; ix++)
            {
                float x = Mathf.Lerp(bounds.min.x, bounds.max.x, ix / (float)(gridSize - 1));
                float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + terrainY;

                if (y > maxY) maxY = y;

                sum += y;
                count++;
            }
        }

        if (count == 0) return fallbackY;

        return Mathf.Lerp(maxY, sum / count, Mathf.Clamp01(placementSeatBlend));
    }

    private GameObject CreateDefaultPlacementPrefab()
    {
        GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        rock.name = "Камень";
        rock.SetActive(false);
        rock.transform.SetParent(transform, false);
        Mesh mesh = rock.GetComponent<MeshFilter>().mesh;
        Vector3[] vertices = mesh.vertices;

        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 vertex = vertices[i];
            float irregularity = 0.86f + 0.22f * Mathf.PerlinNoise(vertex.x * 4f + 5f, vertex.z * 4f + vertex.y * 2f + 5f);
            vertices[i] = Vector3.Scale(vertex * irregularity, new Vector3(1.1f, 0.7f, 0.95f));
        }

        mesh.vertices = vertices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        rock.GetComponent<Renderer>().material.color = new Color(0.38f, 0.40f, 0.37f);

        return rock;
    }

    // --- Вода и высотная покраска ---

    private void ClearAllWater() => _waterSystem.ClearAll();

    private void RemoveLastWater() => _waterSystem.RemoveLast();

    // Автопокраска по высоте. Высоты берутся из сетки heightmap (альфа-границы переводятся),
    // кисть даёт круглое затухание, слои вне высотной тройки сохраняются.
    private RectInt AutoPaintByHeight(Vector3 worldPos, float blend, float shapeBlend)
    {
        if (!targetTerrain) return default;
        TerrainData terrainData = targetTerrain.terrainData;
        int layers = terrainData.alphamapLayers;
        int alphamapWidth = terrainData.alphamapWidth;
        int alphamapHeight = terrainData.alphamapHeight;
        int heightmapResolution = terrainData.heightmapResolution;

        if (alphamapWidth < 2 || alphamapHeight < 2 || heightmapResolution < 2) return default;

        if (grassLayerIndex < 0 || grassLayerIndex >= layers ||
            soilLayerIndex < 0 || soilLayerIndex >= layers ||
            rockLayerIndex < 0 || rockLayerIndex >= layers ||
            grassLayerIndex == soilLayerIndex || grassLayerIndex == rockLayerIndex ||
            soilLayerIndex == rockLayerIndex)
        {
            if (!_isAutoPaintWarningShown)
            {
                _isAutoPaintWarningShown = true;
                Debug.LogWarning("Авто-текстура по высоте: индексы травы, земли и камня должны быть разными и существовать в террейне.");
            }

            return default;
        }

        RectInt bounds = GetAlphaBoundsForPaint(worldPos, brushSize);

        if (bounds.width <= 0 || bounds.height <= 0) return default;

        // Альфа-область переводим в индексы heightmap: сетки могут не совпадать.
        float scaleX = (float)(heightmapResolution - 1) / (alphamapWidth - 1);
        float scaleZ = (float)(heightmapResolution - 1) / (alphamapHeight - 1);
        int heightXMin = Mathf.Clamp(Mathf.FloorToInt(bounds.xMin * scaleX), 0, heightmapResolution - 1);
        int heightXMax = Mathf.Clamp(Mathf.CeilToInt((bounds.xMax - 1) * scaleX), 0, heightmapResolution - 1);
        int heightZMin = Mathf.Clamp(Mathf.FloorToInt(bounds.yMin * scaleZ), 0, heightmapResolution - 1);
        int heightZMax = Mathf.Clamp(Mathf.CeilToInt((bounds.yMax - 1) * scaleZ), 0, heightmapResolution - 1);
        float[,] heights = terrainData.GetHeights(heightXMin, heightZMin,
            heightXMax - heightXMin + 1, heightZMax - heightZMin + 1);
        float[,,] oldAlphas = terrainData.GetAlphamaps(bounds.x, bounds.y, bounds.width, bounds.height);
        float[,,] alphas = (float[,,])oldAlphas.Clone();
        Vector3 localPos = worldPos - targetTerrain.transform.position;
        int centerX = Mathf.RoundToInt(localPos.x / terrainData.size.x * (alphamapWidth - 1));
        int centerY = Mathf.RoundToInt(localPos.z / terrainData.size.z * (alphamapHeight - 1));
        int radius = Mathf.Clamp(Mathf.CeilToInt(brushSize / terrainData.size.x * alphamapWidth), 1, Mathf.Max(1, alphamapWidth / 2));
        float inverseRadius = 1f / radius;
        float rockRelative = rockHeight / terrainData.size.y;
        float soilRelative = soilHeight / terrainData.size.y;
        float blendRange = Mathf.Max(1e-4f, HeightBlendMeters / terrainData.size.y);
        float blendFactor = Mathf.Clamp01(blend);
        bool isChanged = false;

        for (int y = 0; y < bounds.height; y++)
        {
            int alphaZ = bounds.y + y;
            int offsetY = alphaZ - centerY;
            float localHeightZ = alphaZ * scaleZ - heightZMin;

            for (int x = 0; x < bounds.width; x++)
            {
                int alphaX = bounds.x + x;
                int offsetX = alphaX - centerX;
                float influence = Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01(1f - Mathf.Sqrt(offsetX * offsetX + offsetY * offsetY) * inverseRadius));

                if (influence <= 0f) continue;

                float normalizedHeight = SampleHeightBilinear(heights, alphaX * scaleX - heightXMin, localHeightZ);
                float rockWeight = 0f;
                float soilWeight = 0f;
                float grassWeight = 0f;

                if (normalizedHeight <= rockRelative - blendRange)
                {
                    rockWeight = 1f;
                }
                else if (normalizedHeight < rockRelative + blendRange)
                {
                    float factor = (normalizedHeight - (rockRelative - blendRange)) / (blendRange * 2f);
                    rockWeight = 1f - factor;
                    soilWeight = factor;
                }
                else if (normalizedHeight <= soilRelative - blendRange)
                {
                    soilWeight = 1f;
                }
                else if (normalizedHeight < soilRelative + blendRange)
                {
                    float factor = (normalizedHeight - (soilRelative - blendRange)) / (blendRange * 2f);
                    soilWeight = 1f - factor;
                    grassWeight = factor;
                }
                else
                {
                    grassWeight = 1f;
                }

                // Высотная тройка занимает только остаток от прочих слоёв — их не затираем.
                float othersSum = 0f;

                for (int layer = 0; layer < layers; layer++)
                {
                    if (layer != rockLayerIndex && layer != soilLayerIndex && layer != grassLayerIndex)
                    {
                        othersSum += alphas[y, x, layer];
                    }
                }

                float trioScale = Mathf.Max(0f, 1f - othersSum);
                float weight = blendFactor * influence;
                float currentRock = alphas[y, x, rockLayerIndex];
                float currentSoil = alphas[y, x, soilLayerIndex];
                float currentGrass = alphas[y, x, grassLayerIndex];
                float newRock = Mathf.Lerp(currentRock, rockWeight * trioScale, weight);
                float newSoil = Mathf.Lerp(currentSoil, soilWeight * trioScale, weight);
                float newGrass = Mathf.Lerp(currentGrass, grassWeight * trioScale, weight);

                if (Mathf.Abs(newRock - currentRock) < 1e-4f &&
                    Mathf.Abs(newSoil - currentSoil) < 1e-4f &&
                    Mathf.Abs(newGrass - currentGrass) < 1e-4f)
                {
                    continue;
                }

                alphas[y, x, rockLayerIndex] = newRock;
                alphas[y, x, soilLayerIndex] = newSoil;
                alphas[y, x, grassLayerIndex] = newGrass;
                float sum = 0f;

                for (int layer = 0; layer < layers; layer++)
                {
                    sum += alphas[y, x, layer];
                }

                if (sum > 1e-5f)
                {
                    for (int layer = 0; layer < layers; layer++)
                    {
                        alphas[y, x, layer] /= sum;
                    }
                }

                isChanged = true;
            }
        }

        if (!isChanged) return default;

        terrainData.SetAlphamaps(bounds.x, bounds.y, alphas);

        // При нулевом рельефе шейпер только считает шум и ничего не меняет.
        if (reliefIntensity <= 0.0001f || _materialLibrary == null || _materialLibrary.profiles == null) return default;

        return TerrainMaterialShaper.ApplyMaterialShape(
            targetTerrain, bounds, oldAlphas, alphas, _materialLibrary.profiles,
            reliefIntensity, weightSharpness, shapeBlend);
    }

    private static float SampleHeightBilinear(float[,] heights, float localX, float localZ)
    {
        int width = heights.GetLength(1);
        int height = heights.GetLength(0);
        int xMin = Mathf.FloorToInt(localX);
        int zMin = Mathf.FloorToInt(localZ);
        int xMax = xMin + 1;
        int zMax = zMin + 1;
        float fractionX = localX - xMin;
        float fractionZ = localZ - zMin;
        xMin = Mathf.Clamp(xMin, 0, width - 1);
        xMax = Mathf.Clamp(xMax, 0, width - 1);
        zMin = Mathf.Clamp(zMin, 0, height - 1);
        zMax = Mathf.Clamp(zMax, 0, height - 1);

        return Mathf.Lerp(
            Mathf.Lerp(heights[zMin, xMin], heights[zMin, xMax], fractionX),
            Mathf.Lerp(heights[zMax, xMin], heights[zMax, xMax], fractionX),
            fractionZ);
    }

    private void ApplyDeformSoil(Vector3 worldPos, float signedStrength, float blend, float shapeBlend)
    {
        if (!targetTerrain) return;
        TerrainData terrainData = targetTerrain.terrainData;

        if (soilLayerIndex < 0 || soilLayerIndex >= terrainData.alphamapLayers) return;

        float radius = SoilWorkRadius;
        float amount = signedStrength < 0f ? digSoilAmount : raiseSoilAmount;
        RectInt bounds = GetAlphaBoundsForPaint(worldPos, radius);

        if (bounds.width <= 0 || bounds.height <= 0) return;

        float[,,] oldAlphas = terrainData.GetAlphamaps(bounds.x, bounds.y, bounds.width, bounds.height);
        float[,,] newAlphas = (float[,,])oldAlphas.Clone();
        RectInt touched = TerrainDeformer.BlendLayerCapped(
            targetTerrain, worldPos, radius, soilLayerIndex, amount, blend, newAlphas);

        if (touched.width <= 0 || touched.height <= 0) return;

        // При нулевом рельефе шейпер только считает шум и ничего не меняет.
        if (reliefIntensity <= 0.0001f || _materialLibrary == null || _materialLibrary.profiles == null) return;

        RectInt heightBounds = TerrainMaterialShaper.ApplyMaterialShape(
            targetTerrain, bounds, oldAlphas, newAlphas, _materialLibrary.profiles,
            reliefIntensity, weightSharpness, shapeBlend);

        if (heightBounds.width > 0 && heightBounds.height > 0) _waterSystem?.NotifyTerrainChanged(heightBounds);
    }

    // Поверхность обновляется реже копания, поэтому смешивание за один проход усиливается
    // так, чтобы результат совпал с серией пропущенных шагов.
    private void FlushPendingSurface()
    {
        if (!_isSurfacePending) return;
        _isSurfacePending = false;
        int steps = Mathf.Max(1, _pendingSurfaceSteps);
        _pendingSurfaceSteps = 0;
        _lastSurfaceTime = Time.time;

        if (targetTerrain == null) return;
        if (!exposeSoilOnDeform && !autoPaintByHeight) return;

        Vector3 worldPos = _pendingSurfacePosition;
        float signedStrength = _pendingSurfaceSign;
        float blend = AccumulatedBlend(exposeSoilOnDeform ? soilBlend : AutoPaintBlend, steps);
        float shapeBlend = AccumulatedBlend(paintShapeBlend, steps);
        float radius = exposeSoilOnDeform ? SoilWorkRadius : brushSize;

        if (_activeTerrainAction == null) _activeTerrainAction = new TerrainAction(_waterSystem);

        _activeTerrainAction.Record(targetTerrain, worldPos, radius, () =>
        {
            if (exposeSoilOnDeform)
            {
                ApplyDeformSoil(worldPos, signedStrength, blend, shapeBlend);
            }
            else
            {
                RectInt changedBounds = AutoPaintByHeight(worldPos, blend, shapeBlend);

                if (changedBounds.width > 0 && changedBounds.height > 0) _waterSystem?.NotifyTerrainChanged(changedBounds);
            }
        });
        _terrainVersion++;
    }

    private static float AccumulatedBlend(float blend, int steps)
    {
        return Mathf.Clamp01(1f - Mathf.Pow(1f - Mathf.Clamp01(blend), steps));
    }

    private string GetLayerName(int index)
    {
        if (targetTerrain && targetTerrain.terrainData &&
            index >= 0 && index < targetTerrain.terrainData.terrainLayers.Length)
        {
            TerrainLayer layer = targetTerrain.terrainData.terrainLayers[index];

            if (layer) return layer.name;
        }

        return "Нет покрытия";
    }

    private void CompleteActiveActions()
    {
        // Последний штрих поверхности должен попасть в снимок до закрытия действия.
        FlushPendingSurface();
        _waterSystem?.EndSession();

        if (_activeTerrainAction != null)
        {
            _activeTerrainAction.Complete();

            if (_activeTerrainAction.HasChanges) _actionHistory.Add(_activeTerrainAction);

            _activeTerrainAction = null;
        }
    }

    // --- Интерфейс ---

    private static readonly Color PanelColor = new Color32(13, 21, 25, 255);
    private static readonly Color ButtonColor = new Color32(37, 54, 57, 255);
    private static readonly Color TrackColor = new Color32(61, 80, 80, 255);
    private static readonly Color AccentColor = new Color32(112, 227, 177, 255);
    private static readonly Color MutedColor = new Color32(174, 195, 188, 255);
    private static readonly Color SelectedColor = new Color32(38, 73, 60, 255);
    private static readonly Color ChevronOffColor = new Color32(86, 104, 100, 255);
    private static readonly Color SliderHoverTint = new Color32(196, 250, 224, 255);

    private void CreateUI()
    {
        _uiRoot = new GameObject("FixedUI", typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
        _uiRoot.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        _uiRoot.GetComponent<RectTransform>().sizeDelta = new Vector2(800, 500);
        _uiRoot.layer = LayerMask.NameToLayer("UI");
        CreateRoundedUISprite();
        Image frame = MakeImage("PanelFrame", _uiRoot.transform, Vector2.zero, new Vector2(800, 500), new Color32(64, 102, 88, 255));
        ApplyRounded(frame);
        Image panel = MakeImage("Panel", _uiRoot.transform, new Vector2(2, 2), new Vector2(796, 496), PanelColor);
        ApplyRounded(panel);
        Image accent = MakeImage("HeaderAccent", _uiRoot.transform, new Vector2(25, 19), new Vector2(5, 42), AccentColor);
        accent.raycastTarget = false;
        TMP_Text heading = MakeText("Heading", "Рельеф и вода", new Vector2(43, 13), new Vector2(360, 38), 29);
        heading.fontStyle = FontStyles.Bold;
        TMP_Text subtitle = MakeText("Subtitle", "МАСТЕРСКАЯ ЛАНДШАФТА", new Vector2(44, 49), new Vector2(370, 21), 15);
        subtitle.color = MutedColor;
        Image mainCard = MakeImage("Workspace", _uiRoot.transform, new Vector2(24, 86), new Vector2(504, 305), new Color32(24, 37, 40, 255));
        ApplyRounded(mainCard);
        mainCard.raycastTarget = false;
        Image details = MakeImage("ToolDetails", _uiRoot.transform, new Vector2(540, 86), new Vector2(236, 305), new Color32(29, 49, 46, 255));
        ApplyRounded(details);
        details.raycastTarget = false;
        _infoCard = details.gameObject;
        Image surfaces = MakeImage("SurfaceCard", _uiRoot.transform, new Vector2(24, 86), new Vector2(405, 305), new Color32(24, 37, 40, 255));
        ApplyRounded(surfaces);
        surfaces.raycastTarget = false;
        _paintCard = surfaces.gameObject;
        Image settings = MakeImage("PaintSettingsCard", _uiRoot.transform, new Vector2(441, 86), new Vector2(335, 305), new Color32(29, 49, 46, 255));
        ApplyRounded(settings);
        settings.raycastTarget = false;
        _paintParametersCard = settings.gameObject;
        Image separator = MakeImage("NavigationDivider", _uiRoot.transform, new Vector2(24, 409), new Vector2(752, 1), new Color32(52, 75, 69, 255));
        separator.raycastTarget = false;
        TMP_Text infoCaption = MakeText("InfoCaption", "ИНСТРУМЕНТ", new Vector2(560, 108), new Vector2(190, 25), 15);
        infoCaption.color = AccentColor;
        infoCaption.transform.SetParent(_infoCard.transform, true);
        _toolNameText = MakeText("ToolName", "", new Vector2(560, 140), new Vector2(190, 55), 27);
        _toolNameText.fontStyle = FontStyles.Bold;
        _toolNameText.transform.SetParent(_infoCard.transform, true);
        _toolDescriptionText = MakeText("ToolDescription", "", new Vector2(560, 210), new Vector2(185, 110), 19);
        _toolDescriptionText.color = MutedColor;
        _toolDescriptionText.transform.SetParent(_infoCard.transform, true);
        _paintSectionText = MakeText("PaintSection", "ВЫБЕРИТЕ ПОКРЫТИЕ", new Vector2(46, 105), new Vector2(350, 26), 16);
        _paintSectionText.color = AccentColor;
        _brushSizeText = MakeText("Radius", "Радиус", new Vector2(20, 28), new Vector2(180, 36), 27);
        _radiusValueText = MakeText("RadiusValue", "", new Vector2(710, 85), new Vector2(75, 30), 21);
        _brushSizeSlider = MakeSlider("RadiusSlider", new Vector2(20, 89), new Vector2(680, 28), 0.1f, 10f, brushSize);
        _brushSizeSlider.onValueChanged.AddListener(value => brushSize = value);
        _strengthText = MakeText("Strength", "Сила", new Vector2(20, 185), new Vector2(180, 36), 27);
        _strengthValueText = MakeText("StrengthValue", "", new Vector2(710, 240), new Vector2(75, 30), 21);
        _strengthSlider = MakeSlider("StrengthSlider", new Vector2(20, 244), new Vector2(680, 28), 0.001f, 0.05f, strength);
        _strengthSlider.onValueChanged.AddListener(value => strength = value);
        _paintStrengthText = MakeText("PaintStrength", "Сила", new Vector2(20, 220), new Vector2(180, 36), 27);
        _paintValueText = MakeText("PaintValue", "", new Vector2(440, 265), new Vector2(75, 30), 21);
        _paintStrengthSlider = MakeSlider("PaintSlider", new Vector2(20, 269), new Vector2(410, 28), 0f, 2f, paintStrength);
        _paintStrengthSlider.onValueChanged.AddListener(value => paintStrength = value);
        _reliefText = MakeText("Relief", "Рельеф", new Vector2(465, 274), new Vector2(180, 36), 27);
        _reliefValueText = MakeText("ReliefValue", "", new Vector2(678, 278), new Vector2(75, 30), 21);
        _reliefSlider = MakeSlider("ReliefSlider", new Vector2(465, 314), new Vector2(284, 28), 0f, 2f, reliefIntensity);
        _reliefSlider.onValueChanged.AddListener(value => reliefIntensity = value);
        _autoPaintButton = MakeButton("AutoPaint", "Авто-текстура по высоте: ВЫКЛ", new Vector2(46, 340), new Vector2(356, 40));
        _autoPaintButton.onClick.AddListener(() =>
        {
            autoPaintByHeight = !autoPaintByHeight;
            UpdateUI();
        });
        _autoPaintLabel = _autoPaintButton.GetComponentInChildren<TMP_Text>();

        if (_autoPaintLabel) _autoPaintLabel.fontSize = 20;

        _autoPaintImage = _autoPaintButton.targetGraphic as Image;
        _exposeSoilButton = MakeButton("ExposeSoil", "Вскопанная земля: ВКЛ", new Vector2(48, 340), new Vector2(456, 50));
        _exposeSoilButton.onClick.AddListener(() =>
        {
            exposeSoilOnDeform = !exposeSoilOnDeform;
            UpdateUI();
        });
        _exposeSoilLabel = _exposeSoilButton.GetComponentInChildren<TMP_Text>();
        _exposeSoilImage = _exposeSoilButton.targetGraphic as Image;
        _digButton = MakeModeButton("Dig", "Копать", ToolMode.Dig, out _digUnderline);
        _raiseButton = MakeModeButton("Raise", "Насыпать", ToolMode.Raise, out _raiseUnderline);
        _waterButton = MakeModeButton("Water", "Вода", ToolMode.Water, out _waterUnderline);
        _paintButton = MakeModeButton("Paint", "Покраска", ToolMode.Paint, out _paintUnderline);
        _placementButton = MakeModeButton("Placement", "Объекты", ToolMode.Placement, out _placementUnderline);
        _modeImages = new[]
        {
            _digButton.targetGraphic as Image,
            _raiseButton.targetGraphic as Image,
            _waterButton.targetGraphic as Image,
            _paintButton.targetGraphic as Image,
            _placementButton.targetGraphic as Image
        };

        // --- Вкладка объектов ---

        _placementTitleText = MakeText("PlacementSection", "ВЫБЕРИТЕ ОБЪЕКТ", new Vector2(46, 105), new Vector2(350, 26), 16);
        _placementTitleText.color = AccentColor;

        for (int i = 0; i < _placementCatalog.Count; i++)
        {
            int index = i;
            Button button = MakeButton("Object" + i, "", new Vector2(46 + (i % 4) * 91, 142 + ((i % 8) / 4) * 82), new Vector2(76, 68));
            button.onClick.AddListener(() => SelectPlacement(index));
            _placementButtonImages.Add(button.targetGraphic as Image);
            Image preview = MakeImage("Preview", button.transform, new Vector2(4, 4), new Vector2(68, 60), ButtonColor);
            preview.raycastTarget = false;
            preview.preserveAspect = true;
            Sprite sprite = CreatePrefabPreview(_placementCatalog[i], placementPreviewSize, i);

            if (sprite != null)
            {
                _createdSprites.Add(sprite);
                preview.sprite = sprite;
                preview.color = Color.white;
            }
            else
            {
                TMP_Text fallback = MakeText("ObjName" + i, _placementCatalog[i].name, Vector2.zero, new Vector2(76, 68), 13);
                fallback.transform.SetParent(button.transform, false);
                fallback.rectTransform.anchorMin = Vector2.zero;
                fallback.rectTransform.anchorMax = Vector2.one;
                fallback.rectTransform.offsetMin = fallback.rectTransform.offsetMax = Vector2.zero;
                fallback.alignment = TextAlignmentOptions.Center;
            }

            _placementButtons.Add(button);
        }

        _placementNameText = MakeText("SelectedObject", "", new Vector2(46, 296), new Vector2(330, 24), 18);
        _placementNameText.color = MutedColor;
        _previousObjectsButton = MakeChevronButton("PreviousObjects", new Vector2(420, 294), new Vector2(43, 30), true, out _previousObjectsBars);
        _nextObjectsButton = MakeChevronButton("NextObjects", new Vector2(470, 294), new Vector2(43, 30), false, out _nextObjectsBars);
        _previousObjectsButton.onClick.AddListener(() =>
        {
            _placementPage = Mathf.Max(0, _placementPage - 1);
            UpdateUI();
        });
        _nextObjectsButton.onClick.AddListener(() =>
        {
            _placementPage = Mathf.Min((_placementButtons.Count - 1) / 8, _placementPage + 1);
            UpdateUI();
        });
        _placementRotateLabel = MakeText("RotationLabel", "Поворот", new Vector2(46, 328), new Vector2(100, 24), 17);
        _placementRotateLabel.color = MutedColor;
        _placementYawSlider = MakeSlider("YawSlider", new Vector2(150, 330), new Vector2(230, 22), 0f, 360f, placementYaw);
        _placementYawSlider.onValueChanged.AddListener(value => placementYaw = value);
        _placementYawValue = MakeText("YawValue", "", new Vector2(386, 328), new Vector2(60, 24), 17);
        _placementYawValue.alignment = TextAlignmentOptions.Right;
        _placementYawReset = MakeButton("YawReset", "0", new Vector2(452, 326), new Vector2(32, 28));
        _placementYawReset.onClick.AddListener(() =>
        {
            placementYaw = 0f;

            if (_placementYawSlider) _placementYawSlider.SetValueWithoutNotify(0f);

            UpdateUI();
        });
        TMP_Text resetLabel = _placementYawReset.GetComponentInChildren<TMP_Text>();

        if (resetLabel) resetLabel.fontSize = 17;

        _placementAlignButton = MakeButton("AlignTerrain", "Наклон по рельефу: ВКЛ", new Vector2(46, 360), new Vector2(476, 26));
        _placementAlignButton.onClick.AddListener(() =>
        {
            placementAlignToTerrain = !placementAlignToTerrain;
            UpdateUI();
        });
        _placementAlignLabel = _placementAlignButton.GetComponentInChildren<TMP_Text>();

        if (_placementAlignLabel) _placementAlignLabel.fontSize = 16;

        // --- Вкладка воды ---

        _waterRateText = MakeText("WaterRate", "Скорость", new Vector2(48, 112), new Vector2(200, 36), 27);
        _waterRateValueText = MakeText("WaterRateValue", "", new Vector2(400, 116), new Vector2(110, 30), 21);
        _waterRateSlider = MakeSlider("WaterRateSlider", new Vector2(48, 160), new Vector2(448, 28), 1f, 80f, waterPourRate);
        _waterRateSlider.onValueChanged.AddListener(value => waterPourRate = value);
        _removeLastWaterButton = MakeButton("RemoveLastWater", "Отменить последнюю воду", new Vector2(48, 215), new Vector2(456, 62));
        _removeLastWaterButton.onClick.AddListener(RemoveLastWater);
        _clearWaterButton = MakeButton("ClearWater", "Удалить всю воду", new Vector2(48, 292), new Vector2(456, 62));
        _clearWaterButton.onClick.AddListener(ClearAllWater);

        // --- Слои покрытий ---

        TerrainLayer[] layers = targetTerrain && targetTerrain.terrainData
            ? targetTerrain.terrainData.terrainLayers
            : System.Array.Empty<TerrainLayer>();

        for (int i = 0; i < layers.Length; i++)
        {
            int index = i;
            Button button = MakeButton("Layer" + i, "", new Vector2(46 + (i % 4) * 91, 142 + ((i % 8) / 4) * 82), new Vector2(76, 68));
            button.onClick.AddListener(() =>
            {
                paintLayer = index;
                UpdateUI();
            });
            _layerButtonImages.Add(button.targetGraphic as Image);
            Image preview = MakeImage("Preview", button.transform, new Vector2(4, 4), new Vector2(68, 60), ButtonColor);
            preview.raycastTarget = false;

            if (layers[i] && layers[i].diffuseTexture)
            {
                Texture2D texture = layers[i].diffuseTexture;
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                _createdSprites.Add(sprite);
                preview.sprite = sprite;
                preview.color = Color.white;
            }

            _layerButtons.Add(button);
        }

        _previousLayersButton = MakeChevronButton("PreviousLayers", new Vector2(307, 297), new Vector2(43, 32), true, out _previousLayersBars);
        _nextLayersButton = MakeChevronButton("NextLayers", new Vector2(358, 297), new Vector2(43, 32), false, out _nextLayersBars);
        _previousLayersButton.onClick.AddListener(() =>
        {
            _layerPage = Mathf.Max(0, _layerPage - 1);
            UpdateUI();
        });
        _nextLayersButton.onClick.AddListener(() =>
        {
            _layerPage = Mathf.Min((_layerButtons.Count - 1) / 8, _layerPage + 1);
            UpdateUI();
        });
        _paintLayerText = MakeText("SelectedLayer", "", new Vector2(46, 300), new Vector2(250, 26), 18);
        _paintLayerText.color = MutedColor;
        AssignLayerRecursively(_uiRoot, _uiRoot.layer);
        UpdateUI();
    }

    private void CreateRoundedUISprite()
    {
        const int size = 64;
        const float radius = 15f;
        _roundedUITexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        _roundedUITexture.name = "Rounded UI";

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(Mathf.Abs(x - 31.5f) - (31.5f - radius), 0f);
                float dy = Mathf.Max(Mathf.Abs(y - 31.5f) - (31.5f - radius), 0f);
                float alpha = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                _roundedUITexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        _roundedUITexture.Apply();
        _roundedUISprite = Sprite.Create(_roundedUITexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
            100f, 0, SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));
    }

    private Sprite GetHandleSprite()
    {
        if (_handleSprite) return _handleSprite;

        _handleTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        _handleTexture.name = "Slider Handle";

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                _handleTexture.SetPixel(x, y,
                    new Vector2(x - 15.5f, y - 15.5f).sqrMagnitude <= 240f ? Color.white : Color.clear);
            }
        }

        _handleTexture.Apply();
        _handleSprite = Sprite.Create(_handleTexture, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f));

        return _handleSprite;
    }

    private void ApplyRounded(Image image)
    {
        image.sprite = _roundedUISprite;
        image.type = Image.Type.Sliced;
    }

    private Image MakeImage(string name, Transform parent, Vector2 position, Vector2 size, Color color)
    {
        GameObject uiObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        uiObject.transform.SetParent(parent, false);
        RectTransform rectTransform = uiObject.GetComponent<RectTransform>();
        rectTransform.anchorMin = rectTransform.anchorMax = rectTransform.pivot = new Vector2(0, 1);
        rectTransform.anchoredPosition = new Vector2(position.x, -position.y);
        rectTransform.sizeDelta = size;
        Image image = uiObject.GetComponent<Image>();
        image.color = color;

        return image;
    }

    private TMP_Text MakeText(string name, string value, Vector2 position, Vector2 size, float fontSize)
    {
        GameObject uiObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        uiObject.transform.SetParent(_uiRoot.transform, false);
        TMP_Text text = uiObject.GetComponent<TMP_Text>();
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

    private UIFeedback AttachFeedback(GameObject target, Graphic[] tints, RectTransform scaleRect,
        float hoverScale, float pressScale, Color tint)
    {
        UIFeedback feedback = target.AddComponent<UIFeedback>();
        feedback.tintTargets = tints;
        feedback.scaleRect = scaleRect;
        feedback.hoverScale = hoverScale;
        feedback.pressScale = pressScale;
        feedback.hoverTint = tint;
        feedback.Init(true);

        return feedback;
    }

    private Button MakeButton(string name, string label, Vector2 position, Vector2 size)
    {
        Image image = MakeImage(name, _uiRoot.transform, position, size, ButtonColor);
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

    private void SetButtonColors(Button button, Color normal)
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

    private Button MakeChevronButton(string name, Vector2 position, Vector2 size, bool pointLeft, out Image[] bars)
    {
        Button button = MakeButton(name, "", position, size);
        bars = new Image[2];
        const float length = 13f;
        const float thickness = 3f;
        float tipX = pointLeft ? -4f : 4f;
        float firstAngle = pointLeft ? 45f : 135f;
        float secondAngle = pointLeft ? -45f : 225f;

        for (int i = 0; i < 2; i++)
        {
            Image bar = MakeImage(name + "Bar" + i, button.transform, Vector2.zero, new Vector2(length, thickness), AccentColor);
            bar.raycastTarget = false;
            RectTransform barRect = bar.rectTransform;
            barRect.anchorMin = barRect.anchorMax = new Vector2(0.5f, 0.5f);
            barRect.pivot = new Vector2(0f, 0.5f);
            barRect.anchoredPosition = new Vector2(tipX, 0f);
            barRect.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? firstAngle : secondAngle);
            bars[i] = bar;
        }

        return button;
    }

    private void SetChevronState(Button button, Image[] bars, bool isVisible, bool isInteractable)
    {
        if (button == null) return;
        button.gameObject.SetActive(isVisible);
        button.interactable = isInteractable;

        if (bars == null) return;

        Color color = isInteractable ? AccentColor : ChevronOffColor;

        for (int i = 0; i < bars.Length; i++)
        {
            if (bars[i]) bars[i].color = color;
        }
    }

    private Button MakeModeButton(string name, string label, ToolMode mode, out Image underline)
    {
        Button button = MakeButton(name, label, Vector2.zero, new Vector2(142, 54));
        button.onClick.AddListener(() =>
        {
            CompleteActiveActions();
            currentMode = mode;
            UpdateUI();
        });
        underline = MakeImage("Selected", button.transform, new Vector2(17, 54), new Vector2(108, 4), AccentColor);
        underline.raycastTarget = false;
        UIFeedback feedback = button.GetComponent<UIFeedback>();

        if (feedback)
        {
            feedback.hoverScale = 1.05f;
            feedback.pressScale = 0.95f;
            feedback.hoverBlend = 0.26f;
        }

        return button;
    }

    private Slider MakeSlider(string name, Vector2 position, Vector2 size, float min, float max, float value)
    {
        GameObject sliderObject = new GameObject(name, typeof(RectTransform), typeof(Slider));
        sliderObject.transform.SetParent(_uiRoot.transform, false);
        RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
        sliderRect.anchorMin = sliderRect.anchorMax = sliderRect.pivot = new Vector2(0, 1);
        sliderRect.anchoredPosition = new Vector2(position.x, -position.y);
        sliderRect.sizeDelta = size;
        Image track = MakeImage("TrackHitArea", sliderObject.transform, Vector2.zero, size, new Color(0, 0, 0, 0));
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
        fillArea.transform.SetParent(sliderObject.transform, false);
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
        handleArea.transform.SetParent(sliderObject.transform, false);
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
        Slider slider = sliderObject.GetComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = track;
        slider.transition = Selectable.Transition.None;
        slider.value = value;
        AttachFeedback(track.gameObject, new Graphic[] { bar, handle }, handle.rectTransform, 1.22f, 0.90f, SliderHoverTint);

        return slider;
    }

    private void AssignLayerRecursively(GameObject target, int layer)
    {
        target.layer = layer;

        foreach (Transform child in target.transform)
        {
            AssignLayerRecursively(child.gameObject, layer);
        }
    }

    private void UpdateUI()
    {
        if (!_brushSizeSlider) return;
        bool isPaint = currentMode == ToolMode.Paint;
        bool isWater = currentMode == ToolMode.Water;
        bool isTerrain = currentMode == ToolMode.Dig || currentMode == ToolMode.Raise;
        bool isPlacement = currentMode == ToolMode.Placement;
        _infoCard.SetActive(!isPaint);
        _paintCard.SetActive(isPaint);
        _paintParametersCard.SetActive(isPaint);
        _paintSectionText.gameObject.SetActive(isPaint);
        _toolNameText.text = currentMode switch
        {
            ToolMode.Dig => "Копать",
            ToolMode.Raise => "Насыпать",
            ToolMode.Water => "Вода",
            ToolMode.Placement => "Объекты",
            _ => "Покрытие"
        };
        _toolDescriptionText.text = currentMode switch
        {
            ToolMode.Dig => "Создавайте углубления и формируйте берега.",
            ToolMode.Raise => "Поднимайте поверхность и создавайте возвышенности.",
            ToolMode.Water => $"Луж: {_waterSystem.BodyCount}/{_waterSystem.maxBodies} • Вода: {_waterSystem.TotalVolume:F0} м³",
            ToolMode.Placement => "Поворот: ползунок или кнопки силы. Превью показывает посадку.",
            _ => ""
        };
        Button[] modes = { _digButton, _raiseButton, _waterButton, _paintButton, _placementButton };
        Image[] underlines = { _digUnderline, _raiseUnderline, _waterUnderline, _paintUnderline, _placementUnderline };
        ToolMode[] values = { ToolMode.Dig, ToolMode.Raise, ToolMode.Water, ToolMode.Paint, ToolMode.Placement };

        for (int i = 0; i < modes.Length; i++)
        {
            modes[i].GetComponent<RectTransform>().anchoredPosition = new Vector2(24 + i * 152, -428);
            underlines[i].gameObject.SetActive(currentMode == values[i]);

            if (_modeImages != null && _modeImages[i])
            {
                _modeImages[i].color = currentMode == values[i] ? SelectedColor : ButtonColor;
            }
        }

        _styledMode = currentMode;
        _brushSizeText.gameObject.SetActive(isTerrain || isPaint);
        _brushSizeSlider.gameObject.SetActive(isTerrain || isPaint);
        _radiusValueText.gameObject.SetActive(isTerrain || isPaint);
        _brushSizeText.rectTransform.anchoredPosition = new Vector2(isPaint ? 465 : 48, isPaint ? -110 : -118);
        _brushSizeSlider.GetComponent<RectTransform>().anchoredPosition = new Vector2(isPaint ? 465 : 48, isPaint ? -150 : -158);
        _brushSizeSlider.GetComponent<RectTransform>().sizeDelta = new Vector2(isPaint ? 284 : 448, 28);
        _radiusValueText.rectTransform.anchoredPosition = new Vector2(isPaint ? 678 : 420, isPaint ? -114 : -122);
        _strengthText.gameObject.SetActive(isTerrain);
        _strengthText.rectTransform.anchoredPosition = new Vector2(48, -200);
        _strengthSlider.gameObject.SetActive(isTerrain);
        _strengthSlider.GetComponent<RectTransform>().anchoredPosition = new Vector2(48, -240);
        _strengthSlider.GetComponent<RectTransform>().sizeDelta = new Vector2(448, 28);
        _strengthValueText.gameObject.SetActive(isTerrain);
        _strengthValueText.rectTransform.anchoredPosition = new Vector2(420, -204);
        _paintStrengthText.gameObject.SetActive(isPaint);
        _paintStrengthText.rectTransform.anchoredPosition = new Vector2(465, -192);
        _paintStrengthSlider.gameObject.SetActive(isPaint);
        _paintStrengthSlider.GetComponent<RectTransform>().anchoredPosition = new Vector2(465, -232);
        _paintStrengthSlider.GetComponent<RectTransform>().sizeDelta = new Vector2(284, 28);
        _paintValueText.gameObject.SetActive(isPaint);
        _paintValueText.rectTransform.anchoredPosition = new Vector2(678, -196);
        _paintLayerText.gameObject.SetActive(isPaint);
        _waterRateText.gameObject.SetActive(isWater);
        _waterRateValueText.gameObject.SetActive(isWater);
        _waterRateSlider.gameObject.SetActive(isWater);
        _removeLastWaterButton.gameObject.SetActive(isWater);
        _clearWaterButton.gameObject.SetActive(isWater);

        bool isPagedLayers = isPaint && _layerButtons.Count > 8;
        SetChevronState(_previousLayersButton, _previousLayersBars, isPagedLayers, _layerPage > 0);
        SetChevronState(_nextLayersButton, _nextLayersBars, isPagedLayers, (_layerPage + 1) * 8 < _layerButtons.Count);
        _placementTitleText.gameObject.SetActive(isPlacement);

        if (_placementNameText) _placementNameText.gameObject.SetActive(isPlacement);
        if (_placementRotateLabel) _placementRotateLabel.gameObject.SetActive(isPlacement);
        if (_placementYawSlider) _placementYawSlider.gameObject.SetActive(isPlacement);
        if (_placementYawValue) _placementYawValue.gameObject.SetActive(isPlacement);
        if (_placementYawReset) _placementYawReset.gameObject.SetActive(isPlacement);
        if (_placementAlignButton) _placementAlignButton.gameObject.SetActive(isPlacement);

        bool isPagedObjects = isPlacement && _placementButtons.Count > 8;
        SetChevronState(_previousObjectsButton, _previousObjectsBars, isPagedObjects, _placementPage > 0);
        SetChevronState(_nextObjectsButton, _nextObjectsBars, isPagedObjects, (_placementPage + 1) * 8 < _placementButtons.Count);

        for (int i = 0; i < _placementButtons.Count; i++)
        {
            _placementButtons[i].gameObject.SetActive(isPlacement && i / 8 == _placementPage);

            if (_placementButtonImages[i])
            {
                _placementButtonImages[i].color = i == _placementIndex ? AccentColor : TrackColor;
            }
        }

        if (_placementNameText && _placementCatalog.Count > 0 &&
            _placementIndex >= 0 && _placementIndex < _placementCatalog.Count)
        {
            _placementNameText.text = _placementCatalog[_placementIndex].name;
        }

        if (_placementYawSlider) _placementYawSlider.SetValueWithoutNotify(placementYaw);

        if (_placementYawValue)
        {
            _placementYawValue.text = Mathf.RoundToInt(placementYaw) + "°";
            _placementYawValue.color = MutedColor;
        }

        if (_placementAlignLabel)
        {
            _placementAlignLabel.text = placementAlignToTerrain ? "Наклон по рельефу: ВКЛ" : "Наклон по рельефу: ВЫКЛ";
        }

        SetButtonColors(_placementAlignButton, placementAlignToTerrain ? SelectedColor : ButtonColor);

        bool hasWater = _waterSystem != null && _waterSystem.BodyCount > 0;
        _removeLastWaterButton.interactable = hasWater;
        _clearWaterButton.interactable = hasWater;
        _brushSizeSlider.SetValueWithoutNotify(brushSize);
        _strengthSlider.SetValueWithoutNotify(strength);
        _paintStrengthSlider.SetValueWithoutNotify(paintStrength);
        _radiusValueText.text = $"{brushSize:F1} м";
        _strengthValueText.text = $"{Mathf.RoundToInt(Mathf.InverseLerp(0.001f, 0.05f, strength) * 100)}%";
        _paintValueText.text = $"{Mathf.RoundToInt(Mathf.InverseLerp(0f, 2f, paintStrength) * 100)}%";
        _reliefText.gameObject.SetActive(isPaint);
        _reliefValueText.gameObject.SetActive(isPaint);
        _reliefSlider.gameObject.SetActive(isPaint);
        _autoPaintButton.gameObject.SetActive(isPaint);
        _waterRateSlider.SetValueWithoutNotify(waterPourRate);
        _waterRateValueText.text = $"{waterPourRate:F1} м³/с";
        _waterRateValueText.color = MutedColor;
        _radiusValueText.color = _strengthValueText.color = _paintValueText.color = MutedColor;
        _reliefSlider.SetValueWithoutNotify(reliefIntensity);
        _reliefValueText.text = $"{reliefIntensity:F2}";
        _reliefValueText.color = MutedColor;

        if (_autoPaintLabel)
        {
            _autoPaintLabel.text = autoPaintByHeight ? "Авто-текстура по высоте: ВКЛ" : "Авто-текстура по высоте: ВЫКЛ";
        }

        if (_autoPaintImage) _autoPaintImage.color = autoPaintByHeight ? SelectedColor : ButtonColor;

        _paintLayerText.text = GetLayerName(paintLayer);

        for (int i = 0; i < _layerButtons.Count; i++)
        {
            _layerButtons[i].gameObject.SetActive(isPaint && i / 8 == _layerPage);

            if (_layerButtonImages[i])
            {
                _layerButtonImages[i].color = i == paintLayer ? AccentColor : TrackColor;
            }
        }

        _exposeSoilButton.gameObject.SetActive(isTerrain);

        if (_exposeSoilLabel)
        {
            _exposeSoilLabel.text = exposeSoilOnDeform ? "Вскопанная земля: ВКЛ" : "Вскопанная земля: ВЫКЛ";
        }

        if (_exposeSoilImage) _exposeSoilImage.color = exposeSoilOnDeform ? SelectedColor : ButtonColor;
    }
}