using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// Animates a car leaving a garage and settling into the cell below it.
/// </summary>
public static class GarageReleaseAnimation
{
    private const float ExitDuration = 0.4f;
    private const float ExitStartScale = 0.65f;

    public static async UniTask PlayAsync(CarInteraction car, Transform garageTransform, Table table, Vector2Int garageCell, Vector2Int exitCell)
    {
        if (car == null || garageTransform == null || table == null)
        {
            return;
        }

        RectTransform carRect = car.GetComponent<RectTransform>();
        Vector3 targetScale = carRect.localScale;
        CanvasGroup canvasGroup = car.GetComponent<CanvasGroup>();

        if (canvasGroup == null)
        {
            canvasGroup = car.gameObject.AddComponent<CanvasGroup>();
        }

        carRect.anchoredPosition = table.GetCellCenter(garageCell.x, garageCell.y);
        carRect.localScale = targetScale * ExitStartScale;
        carRect.SetSiblingIndex(garageTransform.GetSiblingIndex());
        canvasGroup.alpha = 0f;

        Sequence sequence = DOTween.Sequence();
        _ = sequence.Join(carRect
            .DOAnchorPos(table.GetCellCenter(exitCell.x, exitCell.y), ExitDuration)
            .SetEase(Ease.OutCubic));
        _ = sequence.Join(carRect
            .DOScale(targetScale, ExitDuration)
            .SetEase(Ease.OutBack));
        _ = sequence.Join(canvasGroup
            .DOFade(1f, ExitDuration * 0.65f)
            .SetEase(Ease.OutSine));

        var completionSource = new UniTaskCompletionSource();
        _ = sequence
            .SetLink(car.gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() => completionSource.TrySetResult())
            .OnKill(() => completionSource.TrySetResult());

        await completionSource.Task;

        if (car != null)
        {
            carRect.SetAsLastSibling();
        }
    }
}
