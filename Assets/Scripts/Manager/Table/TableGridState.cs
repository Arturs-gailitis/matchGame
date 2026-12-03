using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stores the mutable cell-to-object state for a table level.
/// </summary>
public sealed class TableGridState
{
    public Dictionary<Vector2Int, TableObject> ObjectsByCell { get; } = new Dictionary<Vector2Int, TableObject>();
    public Dictionary<CarInteraction, Vector2Int> OriginalCellsByCar { get; } = new Dictionary<CarInteraction, Vector2Int>();
    public HashSet<CarInteraction> ElevatorReplacementCars { get; } = new HashSet<CarInteraction>();

    public bool IsCellFree(Table table, Vector2Int cell)
    {
        return table != null && table.IsValidCell(cell.x, cell.y) && !ObjectsByCell.ContainsKey(cell);
    }

    public bool TryGetCarAtCell(Vector2Int cell, out CarInteraction car)
    {
        if (ObjectsByCell.TryGetValue(cell, out TableObject tableObject) && tableObject is CarInteraction carInteraction)
        {
            car = carInteraction;
            return true;
        }

        car = null;
        return false;
    }

    public bool TryGetCarCell(CarInteraction car, out Vector2Int cell)
    {
        foreach (KeyValuePair<Vector2Int, TableObject> entry in ObjectsByCell)
        {
            if (entry.Value == car)
            {
                cell = entry.Key;
                return true;
            }
        }

        cell = default;
        return false;
    }

    public bool IsCellBlocked(Vector2Int cell, CarInteraction movingCar)
    {
        if (!ObjectsByCell.TryGetValue(cell, out TableObject tableObject) || tableObject == null)
        {
            return false;
        }

        return tableObject.ObjectState == ObjectState.Wall || tableObject.ObjectState == ObjectState.Garage || (tableObject.ObjectState == ObjectState.Car && tableObject != movingCar);
    }

    public bool IsCellOccupiedByElevatorReplacement(Vector2Int cell)
    {
        return ObjectsByCell.TryGetValue(cell, out TableObject tableObject) && tableObject is CarInteraction car && ElevatorReplacementCars.Contains(car);
    }

    public void RemoveCarTracking(CarInteraction car)
    {
        OriginalCellsByCar.Remove(car);
        ElevatorReplacementCars.Remove(car);
    }

    public void Clear()
    {
        ObjectsByCell.Clear();
        OriginalCellsByCar.Clear();
        ElevatorReplacementCars.Clear();
    }
}
