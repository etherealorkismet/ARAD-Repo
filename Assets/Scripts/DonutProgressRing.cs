using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasGroup))]
public class DonutProgressRing : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Defaults to the first DonutCollector found in the scene.")]
    public DonutCollector collector;
    [Tooltip("The Image that fills up (set to Filled / Radial 360).")]
    public Image fillImage;
    [Tooltip("Optional faint ring drawn behind the fill.")]
    public Image backgroundImage;

    [Header("Look")]
    public Color fillColor = new Color(1f, 0.78f, 0.25f, 1f);
    public Color backgroundColor = new Color(1f, 1f, 1f, 0.25f);
    [Range(0.05f, 0.5f)] public float ringThickness = 0.14f;
    [Tooltip("How quickly the ring fades in and out.")]
    public float fadeSpeed = 12f;

    private CanvasGroup group;
    private static Sprite ringSprite;
    private float shownProgress;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        if (ringSprite == null)
            ringSprite = CreateRingSprite(256, ringThickness);

        if (fillImage != null)
        {
            fillImage.sprite = ringSprite;
            fillImage.color = fillColor;
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Radial360;
            fillImage.fillOrigin = (int)Image.Origin360.Top;
            fillImage.fillClockwise = true;
            fillImage.fillAmount = 0f;
            fillImage.raycastTarget = false;
        }

        if (backgroundImage != null)
        {
            backgroundImage.sprite = ringSprite;
            backgroundImage.color = backgroundColor;
            backgroundImage.raycastTarget = false;
        }
    }

    private void Start()
    {
        if (collector == null)
            collector = FindFirstObjectByType<DonutCollector>();
    }

    private void Update()
    {
        if (collector == null) return;

        bool targeting = collector.isActiveAndEnabled && collector.CurrentTarget != null;
        if (targeting)
        {
            shownProgress = collector.Progress;
            if (fillImage != null) fillImage.fillAmount = shownProgress;
        }

        float targetAlpha = targeting ? 1f : 0f;
        group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, fadeSpeed * Time.unscaledDeltaTime);
    }

    private static Sprite CreateRingSprite(int size, float thickness)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        float center = (size - 1) * 0.5f;
        float outer = size * 0.5f - 1f;
        float inner = outer - thickness * size;
        var pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                // 1px soft edge on both sides of the ring
                float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
