using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Watches a connected group of occupied cells and replaces their cars after
/// every original car has left the table.
/// </summary>
[DisallowMultipleComponent]
public sealed class ElevatorObstacle : MonoBehaviour
{
    private readonly List<Vector2Int> cells = new List<Vector2Int>();
    private readonly List<int> replacementCarTypes = new List<int>();
    private RectTransform doorRect;
    private ElevatorObstacleGraphic doorGraphic;

    private TableManager tableManager;
    private bool isInitialized;
    private bool isOpening;
    private bool hasReleasedCars;

    public bool HasPendingCars => isInitialized && !hasReleasedCars;

    public bool TryInitialize(TableManager owner, Table table, Sprite doorSprite, LevelElevatorData data, int elevatorIndex)
    {
        if (owner == null || table == null || doorSprite == null || data == null || data.positions == null || data.cars == null || data.positions.Length < 2 || data.cars.Length != data.positions.Length)
        {
            Debug.LogError($"ElevatorObstacle: elevator {elevatorIndex} needs at least two positions and exactly one replacement car per position.", owner);
            return false;
        }

        var uniqueCells = new HashSet<Vector2Int>();

        foreach (LevelPositionData position in data.positions)
        {
            if (position == null)
            {
                return false;
            }

            Vector2Int cell = new Vector2Int(position.x, position.y);

            if (!table.IsValidCell(cell.x, cell.y) || !uniqueCells.Add(cell) || !owner.TryGetCarAtCell(cell, out _))
            {
                Debug.LogError($"ElevatorObstacle: elevator {elevatorIndex} position ({cell.x}, {cell.y}) must be unique, valid, and contain a car.", owner);
                return false;
            }

            cells.Add(cell);
        }

        if (!AreCellsConnected(uniqueCells))
        {
            Debug.LogError($"ElevatorObstacle: elevator {elevatorIndex} positions must form one connected group.", owner);
            cells.Clear();
            return false;
        }

        replacementCarTypes.AddRange(data.cars);
        tableManager = owner;
        CreateDoorVisuals(table, doorSprite);
        tableManager.CarRemovedFromCell += HandleCarRemoved;
        isInitialized = true;
        return true;
    }

    public void Dispose()
    {
        if (tableManager != null)
        {
            tableManager.CarRemovedFromCell -= HandleCarRemoved;
        }

        isInitialized = false;
    }

    private void HandleCarRemoved(Vector2Int removedCell, CarInteraction removedCar)
    {
        if (!isInitialized || isOpening || hasReleasedCars || !cells.Contains(removedCell))
        {
            return;
        }

        foreach (Vector2Int cell in cells)
        {
            if (!tableManager.IsCellFree(cell))
            {
                return;
            }
        }

        OpenAndReleaseCars().Forget();
    }

    private async UniTaskVoid OpenAndReleaseCars()
    {
        isOpening = true;
        tableManager.BeginElevatorTransition();
        await ElevatorDoorAnimation.PlayOpenAsync(doorGraphic);

        if (this == null || tableManager == null)
        {
            return;
        }

        var releasedCars = new List<CarInteraction>(cells.Count);

        for (int index = 0; index < cells.Count; index++)
        {
            if (tableManager.TryCreateElevatorCar(replacementCarTypes[index], cells[index], out CarInteraction car))
            {
                releasedCars.Add(car);
            }
        }

        hasReleasedCars = releasedCars.Count == cells.Count;

        await WaitingAreaMatchAnimation.PlayReverseAsync(releasedCars, Vector3.one * tableManager.CarScale);

        if (this == null || tableManager == null)
        {
            return;
        }

        await ElevatorDoorAnimation.PlayCloseAsync(doorGraphic);

        if (this == null || tableManager == null)
        {
            return;
        }

        await ElevatorDoorAnimation.PlayDisappearAsync(doorGraphic);

        if (this != null && tableManager != null)
        {
            if (doorRect != null)
            {
                doorRect.gameObject.SetActive(false);
            }

            isOpening = false;
            tableManager.CompleteElevatorTransition();
        }
    }

    private void CreateDoorVisuals(Table table, Sprite doorSprite)
    {
        int minimumColumn = cells[0].x;
        int maximumColumn = cells[0].x;
        int minimumRow = cells[0].y;
        int maximumRow = cells[0].y;

        foreach (Vector2Int cell in cells)
        {
            minimumColumn = Mathf.Min(minimumColumn, cell.x);
            maximumColumn = Mathf.Max(maximumColumn, cell.x);
            minimumRow = Mathf.Min(minimumRow, cell.y);
            maximumRow = Mathf.Max(maximumRow, cell.y);
        }

        GameObject doorObject = new GameObject("Door", typeof(RectTransform), typeof(ElevatorObstacleGraphic));
        doorObject.transform.SetParent(transform, false);
        doorRect = doorObject.GetComponent<RectTransform>();
        doorRect.anchorMin = new Vector2(0.5f, 0.5f);
        doorRect.anchorMax = new Vector2(0.5f, 0.5f);
        doorRect.pivot = new Vector2(0.5f, 0.5f);
        doorRect.sizeDelta = new Vector2(table.CellSize.x * (maximumColumn - minimumColumn + 1), table.CellSize.y * (maximumRow - minimumRow + 1));

        Vector2 minimumCenter = table.GetCellCenter(minimumColumn, minimumRow);
        Vector2 maximumCenter = table.GetCellCenter(maximumColumn, maximumRow);
        doorRect.anchoredPosition = (minimumCenter + maximumCenter) * 0.5f;

        doorRect.localScale = Vector3.one * 1.12f;

        doorGraphic = doorObject.GetComponent<ElevatorObstacleGraphic>();
        doorGraphic.color = Color.white;
        doorGraphic.Configure(doorSprite, cells, minimumColumn, minimumRow, maximumColumn - minimumColumn + 1, maximumRow - minimumRow + 1);

        transform.SetAsFirstSibling();
    }

    private static bool AreCellsConnected(HashSet<Vector2Int> allCells)
    {
        var visited = new HashSet<Vector2Int>();
        var pending = new Queue<Vector2Int>();
        Vector2Int firstCell = default;

        foreach (Vector2Int cell in allCells)
        {
            firstCell = cell;
            break;
        }

        pending.Enqueue(firstCell);
        visited.Add(firstCell);

        while (pending.Count > 0)
        {
            Vector2Int cell = pending.Dequeue();
            TryVisit(cell + Vector2Int.up, allCells, visited, pending);
            TryVisit(cell + Vector2Int.down, allCells, visited, pending);
            TryVisit(cell + Vector2Int.left, allCells, visited, pending);
            TryVisit(cell + Vector2Int.right, allCells, visited, pending);
        }

        return visited.Count == allCells.Count;
    }

    private static void TryVisit(Vector2Int cell, HashSet<Vector2Int> allCells, HashSet<Vector2Int> visited, Queue<Vector2Int> pending)
    {
        if (allCells.Contains(cell) && visited.Add(cell))
        {
            pending.Enqueue(cell);
        }
    }

    private void OnDestroy()
    {
        Dispose();
    }
}
