using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// Finds a clear route to the bottom row and animates a car through its cells.
/// </summary>
public static class CarRemovalAnimation
{
    private const float SecondsPerCell = 0.12f;
    private const float MinimumStepDuration = 0.07f;

    private static readonly Vector2Int[] SearchDirections =
    {
        Vector2Int.down,
        Vector2Int.left,
        Vector2Int.right,
        Vector2Int.up
    };

    public static bool TryFindPath(Vector2Int startCell, Table table, Func<Vector2Int, bool> isBlocked, out List<Vector2Int> path)
    {
        path = null;

        if (table == null || isBlocked == null || !table.IsValidCell(startCell.x, startCell.y))
        {
            return false;
        }

        var cellsToVisit = new Queue<Vector2Int>();
        var previousCells = new Dictionary<Vector2Int, Vector2Int>();

        cellsToVisit.Enqueue(startCell);
        previousCells.Add(startCell, startCell);

        while (cellsToVisit.Count > 0)
        {
            Vector2Int currentCell = cellsToVisit.Dequeue();

            if (currentCell.y == 0)
            {
                path = BuildPath(startCell, currentCell, previousCells);
                return true;
            }

            foreach (Vector2Int direction in SearchDirections)
            {
                Vector2Int nextCell = currentCell + direction;

                if (!table.IsValidCell(nextCell.x, nextCell.y) || previousCells.ContainsKey(nextCell) || isBlocked(nextCell))
                {
                    continue;
                }

                previousCells.Add(nextCell, currentCell);
                cellsToVisit.Enqueue(nextCell);
            }
        }

        return false;
    }

    public static async UniTask PlayAsync(RectTransform carRect, RectTransform visualRect, Table table, IReadOnlyList<Vector2Int> path, RectTransform tireMarksPrefab)
    {
        if (carRect == null || visualRect == null || table == null || path == null || path.Count <= 1)
        {
            return;
        }

        Canvas canvas = carRect.GetComponentInParent<Canvas>();
        RectTransform canvasRect = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;

        if (canvasRect == null)
        {
            return;
        }

        Transform visualParent = visualRect.parent;
        Vector3 startPosition = carRect.position;

        float visualWidth = visualRect.rect.width * Mathf.Abs(visualRect.lossyScale.x);
        float visualHeight = visualRect.rect.height * Mathf.Abs(visualRect.lossyScale.y);

        visualRect.SetParent(canvasRect, true);
        visualRect.SetAsLastSibling();

        visualRect.anchorMin = new Vector2(0.5f, 0.5f);
        visualRect.anchorMax = new Vector2(0.5f, 0.5f);
        visualRect.pivot = new Vector2(0.5f, 0.5f);
        visualRect.sizeDelta = new Vector2(visualWidth / Mathf.Abs(canvasRect.lossyScale.x), visualHeight / Mathf.Abs(canvasRect.lossyScale.y));
        visualRect.localScale = Vector3.one;

        visualRect.position = startPosition;

        var trailWaypoints = new List<Vector3>(path.Count) { startPosition };

        for (int index = 1; index < path.Count; index++)
        {
            Vector2 cellCenter = table.GetCellCenter(path[index].x, path[index].y);
            trailWaypoints.Add(((RectTransform)table.transform).TransformPoint(cellCenter));
        }

        TireMarksTrail tireMarks = new TireMarksTrail(tireMarksPrefab, canvasRect, table.GetComponent<RectTransform>(), visualRect, trailWaypoints, visualWidth);

        float stepDuration = Mathf.Max(MinimumStepDuration, SecondsPerCell);
        Sequence sequence = DOTween.Sequence();
        float facingAngle = visualRect.eulerAngles.z;

        for (int index = 1; index < path.Count; index++)
        {
            Vector2Int direction = path[index] - path[index - 1];
            float targetAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 90f;

            if (Mathf.Abs(Mathf.DeltaAngle(facingAngle, targetAngle)) > 0.1f)
            {
                _ = sequence.AppendCallback(() => visualRect.rotation = Quaternion.Euler(0f, 0f, targetAngle));
            }

            Vector2 targetPosition = table.GetCellCenter(path[index].x, path[index].y);
            _ = sequence.Append(carRect.DOAnchorPos(targetPosition, stepDuration).SetEase(Ease.Linear));
            
            Vector3 visualTarget = ((RectTransform)table.transform).TransformPoint(targetPosition);
            _ = sequence.Join(visualRect.DOMove(visualTarget, stepDuration).SetEase(Ease.Linear));
            
            facingAngle = targetAngle;
        }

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

    private static List<Vector2Int> BuildPath(Vector2Int startCell, Vector2Int destinationCell, IReadOnlyDictionary<Vector2Int, Vector2Int> previousCells)
    {
        var path = new List<Vector2Int>();
        Vector2Int currentCell = destinationCell;

        while (currentCell != startCell)
        {
            path.Add(currentCell);
            currentCell = previousCells[currentCell];
        }

        path.Add(startCell);
        path.Reverse();
        return path;
    }
}
