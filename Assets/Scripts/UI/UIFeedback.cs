using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Единая система отклика для всех элементов меню:
// плавный подъём масштаба и подкраска при наведении, вжатие при нажатии.
[DisallowMultipleComponent]
public class UIFeedback : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Tooltip("Что подкрашивать при наведении")]
    public Graphic[] tintTargets;

    [Tooltip("Что масштабировать. Пусто — свой RectTransform")]
    public RectTransform scaleRect;

    public Color hoverTint = new Color32(112, 227, 177, 255);

    [Range(0f, 1f)]
    public float hoverBlend = 0.22f;

    [Range(0f, 1f)]
    public float pressBlend = 0.42f;

    public float hoverScale = 1.035f;
    public float pressScale = 0.965f;
    public float smooth = 16f;
    public bool respectInteractable = true;

    private RectTransform _rect;
    private Selectable _selectable;
    private Color[] _baseColors;
    private Color[] _writtenColors;
    private float _currentScale = 1f;
    private float _currentBlend = 0f;
    private bool _isHovered;
    private bool _isPressed;
    private Vector2 _basePosition;
    private Vector2 _writtenPosition;
    private bool _isPositionPrimed;
    private bool _hasWrittenPosition;

    private void Awake()
    {
        Init(false);
    }

    private void OnEnable()
    {
        Init(false);
    }

    // AddComponent на активном объекте вызывает Awake немедленно, ещё до того,
    // как вызывающий код задал tintTargets/scaleRect. Поэтому инициализация
    // ленивая и повторяется, когда состав целей изменился.
    public void Init(bool isForced)
    {
        _rect = transform as RectTransform;

        if (scaleRect == null) scaleRect = _rect;
        if (_selectable == null) _selectable = GetComponent<Selectable>();

        int count = tintTargets == null ? 0 : tintTargets.Length;

        if (isForced || _baseColors == null || _writtenColors == null ||
            _baseColors.Length != count || _writtenColors.Length != count)
        {
            _baseColors = new Color[count];
            _writtenColors = new Color[count];

            for (int i = 0; i < count; i++)
            {
                Color color = tintTargets[i] != null ? tintTargets[i].color : Color.white;
                _baseColors[i] = color;
                _writtenColors[i] = color;
            }
        }

        if (scaleRect != null && (!_isPositionPrimed || isForced))
        {
            _basePosition = scaleRect.anchoredPosition;
            _writtenPosition = _basePosition;
            _isPositionPrimed = true;
            _hasWrittenPosition = false;
        }
    }

    private bool IsUsable => !respectInteractable || _selectable == null || _selectable.interactable;

    public void OnPointerEnter(PointerEventData eventData)
    {
        _isHovered = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isHovered = false;
        _isPressed = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        _isPressed = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        _isPressed = false;
    }

    private void OnDisable()
    {
        _isHovered = false;
        _isPressed = false;
        _currentScale = 1f;
        _currentBlend = 0f;

        // OnDisable может прийти раньше Awake
        Init(false);

        if (scaleRect != null)
        {
            scaleRect.localScale = Vector3.one;

            // Позицию возвращаем только если сами её смещали, иначе можно
            // перетереть чужую раскладку (например, ручку ползунка).
            if (_hasWrittenPosition && _isPositionPrimed)
            {
                scaleRect.anchoredPosition = _basePosition;
                _writtenPosition = _basePosition;
            }

            _hasWrittenPosition = false;
        }

        if (tintTargets == null || _baseColors == null || _writtenColors == null) return;

        int count = Mathf.Min(tintTargets.Length, Mathf.Min(_baseColors.Length, _writtenColors.Length));

        for (int i = 0; i < count; i++)
        {
            if (tintTargets[i] == null) continue;

            tintTargets[i].color = _baseColors[i];
            _writtenColors[i] = _baseColors[i];
        }
    }

    private static bool Same(Color first, Color second)
    {
        return first.r == second.r && first.g == second.g && first.b == second.b && first.a == second.a;
    }

    private void LateUpdate()
    {
        Init(false);

        bool isUsable = IsUsable;
        float targetScale = !isUsable ? 1f : (_isPressed ? pressScale : (_isHovered ? hoverScale : 1f));
        float targetBlend = !isUsable ? 0f : (_isPressed ? pressBlend : (_isHovered ? hoverBlend : 0f));
        float factor = 1f - Mathf.Exp(-Mathf.Max(1f, smooth) * Time.unscaledDeltaTime);
        _currentScale = Mathf.Lerp(_currentScale, targetScale, factor);
        _currentBlend = Mathf.Lerp(_currentBlend, targetBlend, factor);

        // Базовый цвет мог быть изменён извне (выделение вкладки, выбранное покрытие).
        // Отличается от того, что мы записали — значит это новая база, принимаем её.
        if (tintTargets != null && _baseColors != null && _writtenColors != null)
        {
            int count = Mathf.Min(tintTargets.Length, Mathf.Min(_baseColors.Length, _writtenColors.Length));

            for (int i = 0; i < count; i++)
            {
                Graphic graphic = tintTargets[i];

                if (graphic == null) continue;
                if (!Same(graphic.color, _writtenColors[i])) _baseColors[i] = graphic.color;

                Color color = Color.Lerp(_baseColors[i], hoverTint, _currentBlend);
                graphic.color = color;
                _writtenColors[i] = color;
            }
        }

        if (scaleRect != null)
        {
            Vector2 current = scaleRect.anchoredPosition;

            if (current != _writtenPosition) _basePosition = current;

            scaleRect.localScale = new Vector3(_currentScale, _currentScale, 1f);

            // Масштаб вокруг pivot смещает визуальный центр — компенсируем,
            // чтобы элемент «дышал» на месте, а не уезжал в сторону.
            Vector2 pivot = scaleRect.pivot;
            Vector2 size = scaleRect.sizeDelta;
            Vector2 offset = -(_currentScale - 1f) * Vector2.Scale(new Vector2(0.5f - pivot.x, 0.5f - pivot.y), size);
            Vector2 wanted = _basePosition + offset;

            if (scaleRect.anchoredPosition != wanted)
            {
                scaleRect.anchoredPosition = wanted;
                _hasWrittenPosition = true;
            }

            _writtenPosition = scaleRect.anchoredPosition;
        }
    }
}