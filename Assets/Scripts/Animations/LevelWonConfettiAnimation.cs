using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Plays a non-interactive confetti burst above the level-won popup.</summary>
[DisallowMultipleComponent]
public sealed class LevelWonConfettiAnimation : MonoBehaviour
{
    private const int PieceCount = 56;

    private static readonly Color[] Colors =
    {
        new Color(1f, 0.25f, 0.35f),
        new Color(1f, 0.78f, 0.12f),
        new Color(0.18f, 0.82f, 0.98f),
        new Color(0.35f, 0.95f, 0.52f),
        new Color(0.72f, 0.36f, 1f),
        new Color(1f, 0.42f, 0.78f)
    };

    private RectTransform confettiLayer;
    private Sequence animationSequence;
    private System.Random random;

    private void OnEnable()
    {
        Play();
    }

    private void OnDisable()
    {
        Stop();
    }

    private void OnDestroy()
    {
        Stop();

        if (confettiLayer != null)
        {
            Destroy(confettiLayer.gameObject);
        }
    }

    private void Play()
    {
        EnsureLayer();
        StopAnimation();
        ClearPieces();

        confettiLayer.gameObject.SetActive(true);
        confettiLayer.SetAsLastSibling();
        random = new System.Random(Environment.TickCount);

        animationSequence = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDestroy);

        for (int index = 0; index < PieceCount; index++)
        {
            AddPiece(index);
        }

        animationSequence.OnComplete(() =>
        {
            ClearPieces();
            confettiLayer.gameObject.SetActive(false);
            animationSequence = null;
        });
    }

    private void AddPiece(int index)
    {
        GameObject pieceObject = new GameObject($"Confetti_{index}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform piece = pieceObject.GetComponent<RectTransform>();
        Image image = pieceObject.GetComponent<Image>();

        piece.SetParent(confettiLayer, false);
        piece.anchorMin = new Vector2(0.5f, 0.5f);
        piece.anchorMax = new Vector2(0.5f, 0.5f);
        piece.pivot = new Vector2(0.5f, 0.5f);
        piece.sizeDelta = new Vector2(RandomRange(7f, 14f), RandomRange(15f, 27f));
        piece.localRotation = Quaternion.Euler(0f, 0f, RandomRange(0f, 360f));

        image.color = Colors[random.Next(Colors.Length)];
        image.raycastTarget = false;

        float halfWidth = confettiLayer.rect.width * 0.5f;
        float halfHeight = confettiLayer.rect.height * 0.5f;
        float delay = RandomRange(0f, 0.75f);
        float fallDuration = RandomRange(2.4f, 3.4f);
        float horizontalDrift = RandomRange(-220f, 220f);
        Vector2 start = new Vector2(
            RandomRange(-halfWidth, halfWidth),
            halfHeight + piece.sizeDelta.y);
        Vector2 middle = new Vector2(
            start.x + (horizontalDrift * 0.6f),
            RandomRange(-halfHeight * 0.05f, halfHeight * 0.2f));
        Vector2 end = new Vector2(
            start.x + horizontalDrift,
            -halfHeight - piece.sizeDelta.y);
        piece.anchoredPosition = start;

        Sequence pieceSequence = DOTween.Sequence()
            .Append(piece.DOAnchorPos(middle, fallDuration * 0.45f).SetEase(Ease.Linear))
            .Append(piece.DOAnchorPos(end, fallDuration * 0.55f).SetEase(Ease.Linear))
            .Insert(0f, piece.DOLocalRotate(
                new Vector3(RandomRange(-360f, 360f), RandomRange(-360f, 360f), RandomRange(-900f, 900f)),
                fallDuration,
                RotateMode.FastBeyond360).SetEase(Ease.Linear))
            .Insert(fallDuration - 0.45f, image.DOFade(0f, 0.45f));

        animationSequence.Insert(delay, pieceSequence);
    }

    private void EnsureLayer()
    {
        if (confettiLayer != null)
        {
            return;
        }

        Transform parent = transform.parent != null ? transform.parent : transform;
        GameObject layerObject = new GameObject("LevelWonConfetti", typeof(RectTransform));
        confettiLayer = layerObject.GetComponent<RectTransform>();
        confettiLayer.SetParent(parent, false);
        confettiLayer.anchorMin = Vector2.zero;
        confettiLayer.anchorMax = Vector2.one;
        confettiLayer.offsetMin = Vector2.zero;
        confettiLayer.offsetMax = Vector2.zero;
        confettiLayer.pivot = new Vector2(0.5f, 0.5f);
    }

    private void Stop()
    {
        StopAnimation();
        ClearPieces();

        if (confettiLayer != null)
        {
            confettiLayer.gameObject.SetActive(false);
        }
    }

    private void StopAnimation()
    {
        if (animationSequence != null && animationSequence.IsActive())
        {
            animationSequence.Kill();
        }

        animationSequence = null;
    }

    private void ClearPieces()
    {
        if (confettiLayer == null)
        {
            return;
        }

        for (int index = confettiLayer.childCount - 1; index >= 0; index--)
        {
            Destroy(confettiLayer.GetChild(index).gameObject);
        }
    }

    private float RandomRange(float minimum, float maximum)
    {
        return minimum + ((float)random.NextDouble() * (maximum - minimum));
    }
}
