using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Replaces a blocked car's visible colors with an outlined mystery cover and
/// a question mark. The cover is removed for every other car state.
/// </summary>
[DisallowMultipleComponent]
public sealed class MysteryObstacle : MonoBehaviour
{
    [SerializeField] private Color coverColor = Color.black;
    [SerializeField] private Color outlineColor = Color.white;
    [SerializeField] private Color questionMarkColor = Color.white;
    [SerializeField, Min(1f)] private float outlineWidth = 3f;
    [SerializeField, Min(0f)] private float transitionDuration = 0.35f;

    private Image sourceImage;
    private CanvasGroup sourceCanvasGroup;
    private GameObject mysteryVisual;
    private CanvasGroup mysteryCanvasGroup;
    private Image mysteryCover;
    private Text questionMark;
    private Tween transitionTween;
    private bool mysteryEnabled;

    private static Material silhouetteMaterial;

    public void Initialize(Image carImage, CarState initialState)
    {
        if (carImage == null)
        {
            Debug.LogError("MysteryObstacle: car image is missing.", this);
            return;
        }

        sourceImage = carImage;
        sourceCanvasGroup = GetOrAddCanvasGroup(sourceImage.gameObject);

        if (mysteryVisual == null)
        {
            CreateMysteryVisual();
        }

        SetCarState(initialState);
    }

    public void SetMysteryEnabled(bool enabled, CarState currentState)
    {
        mysteryEnabled = enabled;
        SetCarState(currentState);
    }

    public void SetCarState(CarState state, bool animateTransition = true)
    {
        if (mysteryVisual == null)
        {
            return;
        }

        if (mysteryEnabled && state == CarState.Blocked)
        {
            ShowMysterySprite(animateTransition);
            return;
        }

        ShowRealSprite(animateTransition);
    }

    private void ShowMysterySprite(bool animateTransition)
    {
        transitionTween?.Kill();
        CopySourceVisual();

        if (!mysteryVisual.activeSelf)
        {
            mysteryCanvasGroup.alpha = 0f;
        }

        sourceImage.enabled = true;
        mysteryVisual.SetActive(true);

        if (!animateTransition || transitionDuration <= 0f || !gameObject.activeInHierarchy)
        {
            sourceCanvasGroup.alpha = 0f;
            mysteryCanvasGroup.alpha = 1f;
            sourceImage.enabled = false;
            return;
        }

        transitionTween = DOTween.Sequence()
            .Join(sourceCanvasGroup.DOFade(0f, transitionDuration))
            .Join(mysteryCanvasGroup.DOFade(1f, transitionDuration))
            .SetEase(Ease.InOutSine)
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() =>
            {
                sourceImage.enabled = false;
                transitionTween = null;
            });
    }

    private void ShowRealSprite(bool animateTransition)
    {
        transitionTween?.Kill();
        sourceImage.enabled = true;

        if (!mysteryVisual.activeSelf)
        {
            sourceCanvasGroup.alpha = 1f;
            return;
        }

        if (!animateTransition || transitionDuration <= 0f || !gameObject.activeInHierarchy)
        {
            sourceCanvasGroup.alpha = 1f;
            mysteryCanvasGroup.alpha = 0f;
            mysteryVisual.SetActive(false);
            return;
        }

        transitionTween = DOTween.Sequence()
            .Join(sourceCanvasGroup.DOFade(1f, transitionDuration))
            .Join(mysteryCanvasGroup.DOFade(0f, transitionDuration))
            .SetEase(Ease.InOutSine)
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() =>
            {
                mysteryVisual.SetActive(false);
                transitionTween = null;
            });
    }

    private void CreateMysteryVisual()
    {
        mysteryVisual = new GameObject("MysteryVisual", typeof(RectTransform), typeof(CanvasGroup));
        mysteryVisual.transform.SetParent(sourceImage.transform.parent, false);
        StretchToParent((RectTransform)mysteryVisual.transform);
        mysteryVisual.transform.SetAsLastSibling();

        mysteryCanvasGroup = mysteryVisual.GetComponent<CanvasGroup>();
        mysteryCanvasGroup.alpha = 0f;

        GameObject coverObject = new GameObject("OutlinedCover", typeof(RectTransform), typeof(Image), typeof(Outline));
        coverObject.transform.SetParent(mysteryVisual.transform, false);
        StretchToParent((RectTransform)coverObject.transform);

        mysteryCover = coverObject.GetComponent<Image>();
        mysteryCover.color = coverColor;
        mysteryCover.raycastTarget = true;
        mysteryCover.material = GetSilhouetteMaterial();

        Outline outline = coverObject.GetComponent<Outline>();
        outline.effectColor = outlineColor;
        outline.effectDistance = new Vector2(outlineWidth, -outlineWidth);
        outline.useGraphicAlpha = true;

        GameObject questionObject = new GameObject("QuestionMark", typeof(RectTransform), typeof(Text));
        questionObject.transform.SetParent(mysteryVisual.transform, false);
        StretchToParent((RectTransform)questionObject.transform);

        questionMark = questionObject.GetComponent<Text>();
        questionMark.text = "?";
        questionMark.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        questionMark.fontStyle = FontStyle.Bold;
        questionMark.alignment = TextAnchor.MiddleCenter;
        questionMark.color = questionMarkColor;
        questionMark.resizeTextForBestFit = true;
        questionMark.resizeTextMinSize = 16;
        questionMark.resizeTextMaxSize = 72;
        questionMark.raycastTarget = false;

        CopySourceVisual();
        mysteryVisual.SetActive(false);
    }

    private void CopySourceVisual()
    {
        mysteryCover.sprite = sourceImage.sprite;
        mysteryCover.type = sourceImage.type;
        mysteryCover.preserveAspect = sourceImage.preserveAspect;
        mysteryCover.fillCenter = sourceImage.fillCenter;
        mysteryCover.fillMethod = sourceImage.fillMethod;
        mysteryCover.fillAmount = sourceImage.fillAmount;
        mysteryCover.fillClockwise = sourceImage.fillClockwise;
        mysteryCover.fillOrigin = sourceImage.fillOrigin;
        mysteryCover.useSpriteMesh = sourceImage.useSpriteMesh;
        mysteryCover.pixelsPerUnitMultiplier = sourceImage.pixelsPerUnitMultiplier;
    }

    private static void StretchToParent(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static CanvasGroup GetOrAddCanvasGroup(GameObject target)
    {
        CanvasGroup canvasGroup = target.GetComponent<CanvasGroup>();
        return canvasGroup != null ? canvasGroup : target.AddComponent<CanvasGroup>();
    }

    private void OnDestroy()
    {
        transitionTween?.Kill();
    }

    private static Material GetSilhouetteMaterial()
    {
        if (silhouetteMaterial != null)
        {
            return silhouetteMaterial;
        }

        Shader silhouetteShader = Resources.Load<Shader>("MysterySilhouette");

        if (silhouetteShader == null)
        {
            Debug.LogError("MysteryObstacle: MysterySilhouette shader could not be loaded.");
            return null;
        }

        silhouetteMaterial = new Material(silhouetteShader)
        {
            name = "MysterySilhouette (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };

        return silhouetteMaterial;
    }
}
