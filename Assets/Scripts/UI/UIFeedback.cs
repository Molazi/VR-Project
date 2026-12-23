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
    [Range(0f, 1f)] public float hoverBlend = 0.22f;
    [Range(0f, 1f)] public float pressBlend = 0.42f;
    public float hoverScale = 1.035f;
    public float pressScale = 0.965f;
    public float smooth = 16f;
    public bool respectInteractable = true;

    RectTransform rect;
    Selectable selectable;
    Color[] baseColors;
    Color[] writtenColors;
    float scaleCur = 1f, blendCur = 0f;
    bool hovered, pressed;
    Vector2 basePos, writtenPos;
    bool posPrimed, wrotePosition;

    void Awake() { Init(false); }
    void OnEnable() { Init(false); }

    // AddComponent на активном объекте вызывает Awake немедленно, ещё до того,
    // как вызывающий код задал tintTargets/scaleRect. Поэтому инициализация
    // ленивая и повторяется, когда состав целей изменился.
    public void Init(bool force)
    {
        rect = transform as RectTransform;
        if (scaleRect == null) scaleRect = rect;
        if (selectable == null) selectable = GetComponent<Selectable>();

        int n = tintTargets == null ? 0 : tintTargets.Length;
        if (force || baseColors == null || writtenColors == null ||
            baseColors.Length != n || writtenColors.Length != n)
        {
            baseColors = new Color[n];
            writtenColors = new Color[n];
            for (int i = 0; i < n; i++)
            {
                Color c = tintTargets[i] != null ? tintTargets[i].color : Color.white;
                baseColors[i] = c;
                writtenColors[i] = c;
            }
        }

        if (scaleRect != null && (!posPrimed || force))
        {
            basePos = scaleRect.anchoredPosition;
            writtenPos = basePos;
            posPrimed = true;
            wrotePosition = false;
        }
    }

    bool Usable => !respectInteractable || selectable == null || selectable.interactable;

    public void OnPointerEnter(PointerEventData e) { hovered = true; }
    public void OnPointerExit(PointerEventData e) { hovered = false; pressed = false; }
    public void OnPointerDown(PointerEventData e) { pressed = true; }
    public void OnPointerUp(PointerEventData e) { pressed = false; }

    void OnDisable()
    {
        hovered = false;
        pressed = false;
        scaleCur = 1f;
        blendCur = 0f;

        Init(false);   // OnDisable может прийти раньше Awake

        if (scaleRect != null)
        {
            scaleRect.localScale = Vector3.one;
            // Позицию возвращаем только если сами её смещали, иначе можно
            // перетереть чужую раскладку (например, ручку ползунка).
            if (wrotePosition && posPrimed)
            {
                scaleRect.anchoredPosition = basePos;
                writtenPos = basePos;
            }
            wrotePosition = false;
        }

        if (tintTargets == null || baseColors == null || writtenColors == null) return;
        int n = Mathf.Min(tintTargets.Length, Mathf.Min(baseColors.Length, writtenColors.Length));
        for (int i = 0; i < n; i++)
        {
            if (tintTargets[i] == null) continue;
            tintTargets[i].color = baseColors[i];
            writtenColors[i] = baseColors[i];
        }
    }

    static bool Same(Color a, Color b)
    {
        return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
    }

    void LateUpdate()
    {
        Init(false);

        bool usable = Usable;
        float targetScale = !usable ? 1f : (pressed ? pressScale : (hovered ? hoverScale : 1f));
        float targetBlend = !usable ? 0f : (pressed ? pressBlend : (hovered ? hoverBlend : 0f));

        float t = 1f - Mathf.Exp(-Mathf.Max(1f, smooth) * Time.unscaledDeltaTime);
        scaleCur = Mathf.Lerp(scaleCur, targetScale, t);
        blendCur = Mathf.Lerp(blendCur, targetBlend, t);

        // Базовый цвет мог быть изменён извне (выделение вкладки, выбранное покрытие).
        // Отличается от того, что мы записали — значит это новая база, принимаем её.
        if (tintTargets != null && baseColors != null && writtenColors != null)
        {
            int n = Mathf.Min(tintTargets.Length, Mathf.Min(baseColors.Length, writtenColors.Length));
            for (int i = 0; i < n; i++)
            {
                Graphic g = tintTargets[i];
                if (g == null) continue;
                if (!Same(g.color, writtenColors[i])) baseColors[i] = g.color;
                Color c = Color.Lerp(baseColors[i], hoverTint, blendCur);
                g.color = c;
                writtenColors[i] = c;
            }
        }

        if (scaleRect != null)
        {
            Vector2 cur = scaleRect.anchoredPosition;
            if (cur != writtenPos) basePos = cur;

            scaleRect.localScale = new Vector3(scaleCur, scaleCur, 1f);

            // Масштаб вокруг pivot смещает визуальный центр — компенсируем,
            // чтобы элемент «дышал» на месте, а не уезжал в сторону.
            Vector2 p = scaleRect.pivot;
            Vector2 s = scaleRect.sizeDelta;
            Vector2 offset = -(scaleCur - 1f) * Vector2.Scale(new Vector2(0.5f - p.x, 0.5f - p.y), s);

            Vector2 want = basePos + offset;
            if (scaleRect.anchoredPosition != want)
            {
                scaleRect.anchoredPosition = want;
                wrotePosition = true;
            }
            writtenPos = scaleRect.anchoredPosition;
        }
    }
}