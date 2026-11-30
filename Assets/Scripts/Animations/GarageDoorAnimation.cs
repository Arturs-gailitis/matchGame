using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;

/// <summary>Animates a garage door sliding down after its final car is released.</summary>
public static class GarageDoorAnimation
{
    private const float CloseDuration = 0.45f;
    private const float SettleDuration = 0.1f;

    public static async UniTask PlayCloseAsync(RectTransform door)
    {
        if (door == null)
        {
            return;
        }

        Vector3 closedScale = new Vector3(door.localScale.x, 1f, door.localScale.z);
        door.gameObject.SetActive(true);

        Sequence sequence = DOTween.Sequence();
        _ = sequence.Append(door
            .DOScaleY(1f, CloseDuration)
            .SetEase(Ease.InOutCubic));
        _ = sequence.Append(door
            .DOScaleY(0.94f, SettleDuration)
            .SetEase(Ease.OutQuad));
        _ = sequence.Append(door
            .DOScaleY(closedScale.y, SettleDuration)
            .SetEase(Ease.OutBack));

        var completionSource = new UniTaskCompletionSource();
        _ = sequence
            .SetLink(door.gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() => completionSource.TrySetResult())
            .OnKill(() => completionSource.TrySetResult());

        await completionSource.Task;
    }
}
