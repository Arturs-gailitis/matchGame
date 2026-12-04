using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// Moves a car from the table to its reserved waiting slot along the gap between them.
/// </summary>
public static class WaitingSlotMoveAnimation
{
    private const float MinimumSegmentDuration = 0.07f;
    private const float CarHeightsPerSecond = 12f;
    private const float CompactMinimumDuration = 0.15f;
    private const float CompactMaximumDuration = 0.3f;
    private const float CompactCarHeightsPerSecond = 10f;

    public static async UniTask PlayAsync(RectTransform carRect, RectTransform slotRect)
    {
        if (carRect == null || slotRect == null)
        {
            return;
        }

        Vector3 startPosition = carRect.position;
        Vector3 targetPosition = slotRect.TransformPoint(slotRect.rect.center);
        float carHeight = Mathf.Max(1f, carRect.rect.height * carRect.lossyScale.y);

        carRect.SetParent(slotRect, true);
        carRect.SetAsLastSibling();

        Sequence sequence = DOTween.Sequence();
        AppendStraightMove(sequence, carRect, startPosition, targetPosition, carHeight);

        var completionSource = new UniTaskCompletionSource();
        _ = sequence.SetLink(carRect.gameObject, LinkBehaviour.KillOnDestroy).OnComplete(() => completionSource.TrySetResult()).OnKill(() => completionSource.TrySetResult());

        await completionSource.Task;
    }

    public static async UniTask PlayAsync(RectTransform carRect, RectTransform visualRect, RectTransform slotRect, RectTransform tableRect, RectTransform tireMarksPrefab)
    {
        if (carRect == null || visualRect == null || slotRect == null || tableRect == null)
        {
            return;
        }

        Vector3 startPosition = carRect.position;
        Vector3 targetPosition = slotRect.TransformPoint(slotRect.rect.center);
        
        RectTransform waitingAreaRect = slotRect.parent as RectTransform;
        
        if (waitingAreaRect == null)
        {
            return;
        }

        float tableBottom = tableRect.TransformPoint(new Vector3(tableRect.rect.center.x, tableRect.rect.yMin)).y;
        float waitingTop = waitingAreaRect.TransformPoint(new Vector3(waitingAreaRect.rect.center.x, waitingAreaRect.rect.yMax)).y;
        float middleY = (tableBottom + waitingTop) * 0.5f;

        Vector3 entryPosition = new Vector3(startPosition.x, middleY, startPosition.z);
        Vector3 alignmentPosition = new Vector3(targetPosition.x, middleY, startPosition.z);
       
        float carHeight = Mathf.Max(1f, carRect.rect.height * carRect.lossyScale.y);

        Canvas canvas = carRect.GetComponentInParent<Canvas>();

        if (canvas == null)
        {
            return;
        }

        Transform visualParent = visualRect.parent;

        float visualWidth = visualRect.rect.width * Mathf.Abs(visualRect.lossyScale.x);
        float visualHeight = visualRect.rect.height * Mathf.Abs(visualRect.lossyScale.y);
        
        RectTransform canvasRect = canvas.rootCanvas.transform as RectTransform;

        if (canvasRect == null)
        {
            return;
        }

        carRect.SetParent(tableRect.parent, true);
        carRect.SetAsLastSibling();

        visualRect.SetParent(canvasRect, true);
        visualRect.SetAsLastSibling();

        visualRect.anchorMin = new Vector2(0.5f, 0.5f);
        visualRect.anchorMax = new Vector2(0.5f, 0.5f);
        visualRect.pivot = new Vector2(0.5f, 0.5f);

        visualRect.sizeDelta = new Vector2(visualWidth / Mathf.Abs(canvasRect.lossyScale.x), visualHeight / Mathf.Abs(canvasRect.lossyScale.y));
        
        visualRect.localScale = Vector3.one;
        visualRect.position = startPosition;

        Vector3[] trailWaypoints = { startPosition, entryPosition, alignmentPosition, targetPosition };
        TireMarksTrail tireMarks = new TireMarksTrail(tireMarksPrefab, canvasRect, tableRect, visualRect, trailWaypoints, visualWidth);

        Sequence sequence = DOTween.Sequence();
        float facingAngle = visualRect.eulerAngles.z;

        AppendDirectedMove(sequence, carRect, visualRect, startPosition, entryPosition, carHeight, ref facingAngle);
        AppendDirectedMove(sequence, carRect, visualRect, entryPosition, alignmentPosition, carHeight, ref facingAngle);
        AppendDirectedMove(sequence, carRect, visualRect, alignmentPosition, targetPosition, carHeight, ref facingAngle);

        var completionSource = new UniTaskCompletionSource();

        _ = sequence.SetLink(carRect.gameObject, LinkBehaviour.KillOnDestroy)
            .OnUpdate(() => tireMarks?.Sample(carRect.position))
            .OnComplete(() =>
            {
                tireMarks?.Sample(carRect.position);
                completionSource.TrySetResult();
            })
            .OnKill(() => completionSource.TrySetResult());

        try
        {
            await completionSource.Task;
        }
        finally
        {
            if (visualRect != null && visualParent != null)
            {
                visualRect.SetParent(visualParent, false);

                visualRect.anchorMin = Vector2.zero;
                visualRect.anchorMax = Vector2.one;

                visualRect.anchoredPosition = Vector2.zero;
                visualRect.sizeDelta = Vector2.zero;
                
                visualRect.localScale = Vector3.one;
                visualRect.localRotation = Quaternion.identity;
            }
        }
    }

    public static async UniTask PlayCompactionAsync(RectTransform carRect, RectTransform slotRect)
    {
        if (carRect == null || slotRect == null)
        {
            return;
        }

        Vector3 targetPosition = slotRect.TransformPoint(slotRect.rect.center);
        
        float carHeight = Mathf.Max(1f, carRect.rect.height * carRect.lossyScale.y);
        float distance = Vector3.Distance(carRect.position, targetPosition);
        float duration = Mathf.Clamp(distance / (carHeight * CompactCarHeightsPerSecond), CompactMinimumDuration, CompactMaximumDuration);

        carRect.SetParent(slotRect, true);
        carRect.SetAsLastSibling();

        Tweener moveTween = carRect.DOMove(targetPosition, duration).SetEase(Ease.InOutSine);
        var completionSource = new UniTaskCompletionSource();
        
        _ = moveTween.SetLink(carRect.gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() => completionSource.TrySetResult())
            .OnKill(() => completionSource.TrySetResult());

        await completionSource.Task;
    }

    private static float AppendStraightMove(Sequence sequence, RectTransform carRect, Vector3 start, Vector3 target, float carHeight)
    {
        float distance = Vector3.Distance(start, target);
        
        if (distance < 0.01f)
        {
            return 0f;
        }

        float duration = Mathf.Max(MinimumSegmentDuration, distance / (carHeight * CarHeightsPerSecond));
        _ = sequence.Append(carRect.DOMove(target, duration).SetEase(Ease.Linear));
        return duration;
    }

    private static void AppendDirectedMove(Sequence sequence, RectTransform carRect, RectTransform visualRect, Vector3 start, Vector3 target, float carHeight, ref float facingAngle)
    {
        if (Vector3.Distance(start, target) < 0.01f)
        {
            return;
        }

        Vector3 direction = target - start;

        float targetAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 90f;

        if (Mathf.Abs(Mathf.DeltaAngle(facingAngle, targetAngle)) > 0.1f)
        {
            _ = sequence.AppendCallback(() => visualRect.rotation = Quaternion.Euler(0f, 0f, targetAngle));
        }

        float duration = AppendStraightMove(sequence, carRect, start, target, carHeight);
        _ = sequence.Join(visualRect.DOMove(target, duration).SetEase(Ease.Linear));
        
        facingAngle = targetAngle;
    }
}
