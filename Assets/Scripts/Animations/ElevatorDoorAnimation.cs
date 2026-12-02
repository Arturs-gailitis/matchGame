using Cysharp.Threading.Tasks;
using DG.Tweening;

/// <summary>Slides the two halves of an elevator door away from its center.</summary>
public static class ElevatorDoorAnimation
{
    private const float OpenDuration = 0.55f;
    private const float CloseDuration = 0.45f;
    private const float DisappearDuration = 0.35f;

    public static async UniTask PlayOpenAsync(ElevatorObstacleGraphic door)
    {
        await PlayAsync(door, 0f, 1f, OpenDuration, Ease.InOutCubic);
    }

    public static async UniTask PlayCloseAsync(ElevatorObstacleGraphic door)
    {
        await PlayAsync(door, 1f, 0f, CloseDuration, Ease.OutCubic);
    }

    public static async UniTask PlayDisappearAsync(ElevatorObstacleGraphic door)
    {
        if (door == null)
        {
            return;
        }

        door.DOKill();
        door.gameObject.SetActive(true);

        var completionSource = new UniTaskCompletionSource();
        _ = door
            .DOFade(0f, DisappearDuration)
            .SetEase(Ease.InOutSine)
            .SetLink(door.gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() => completionSource.TrySetResult())
            .OnKill(() => completionSource.TrySetResult());

        await completionSource.Task;
    }

    private static async UniTask PlayAsync(ElevatorObstacleGraphic door, float startProgress, float endProgress, float duration, Ease ease)
    {
        if (door == null)
        {
            return;
        }

        DOTween.Kill(door);
        door.gameObject.SetActive(true);
        door.SetOpenProgress(startProgress);

        var completionSource = new UniTaskCompletionSource();
        _ = DOTween
            .To(() => door.OpenProgress, door.SetOpenProgress, endProgress, duration)
            .SetEase(ease)
            .SetTarget(door)
            .SetLink(door.gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() => completionSource.TrySetResult())
            .OnKill(() => completionSource.TrySetResult());

        await completionSource.Task;
    }
}
