using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Executes table mutations initiated by match, reset, and reshuffle power-ups.
/// </summary>
public sealed class TablePowerUpController
{
    private static readonly Vector2Int[] AdjacentDirections =
    {
        Vector2Int.up,
        Vector2Int.down,
        Vector2Int.left,
        Vector2Int.right
    };

    private readonly TableManager owner;
    private readonly Table table;
    private readonly WaitingAreaManager waitingAreaManager;
    private readonly TableObjectManager tableObjectManager;
    private readonly TableGridState grid;
    private readonly TablePipeLockRegistry pipeLocks;
    private readonly GarageCarRegistry garageCars;
    private readonly Func<bool> isBusy;
    private readonly Action<bool> setBusy;
    private readonly Action<HashSet<CarInteraction>> refreshCarStates;
    private readonly Action checkLevelCompleted;
    private readonly Action<CarInteraction> removalHandler;
    private readonly Action<Vector2Int, CarInteraction> carRemoved;
    private readonly HashSet<CarInteraction> lockedNeighbors = new HashSet<CarInteraction>();
    private readonly Dictionary<CarInteraction, Vector2Int> pendingRemovalCells = new Dictionary<CarInteraction, Vector2Int>();

    public TablePowerUpController(TableManager owner, Table table, WaitingAreaManager waitingAreaManager, TableObjectManager tableObjectManager, TableGridState grid, TablePipeLockRegistry pipeLocks, GarageCarRegistry garageCars, Func<bool> isBusy, Action<bool> setBusy, Action<HashSet<CarInteraction>> refreshCarStates, Action checkLevelCompleted, Action<CarInteraction> removalHandler, Action<Vector2Int, CarInteraction> carRemoved)
    {
        this.owner = owner;
        this.table = table;
        this.waitingAreaManager = waitingAreaManager;
        this.tableObjectManager = tableObjectManager;
        this.grid = grid;
        this.pipeLocks = pipeLocks;
        this.garageCars = garageCars;
        this.isBusy = isBusy;
        this.setBusy = setBusy;
        this.refreshCarStates = refreshCarStates;
        this.checkLevelCompleted = checkLevelCompleted;
        this.removalHandler = removalHandler;
        this.carRemoved = carRemoved;
    }

    public List<CarInteraction> TakeNearestCars(int carType, int count, Vector3 referencePosition)
    {
        var matchingCars = new List<CarInteraction>();

        if (count <= 0)
        {
            return matchingCars;
        }

        foreach (TableObject tableObject in grid.ObjectsByCell.Values)
        {
            if (tableObject is CarInteraction car && car.CarType == carType && car.State != CarState.Matched && !pipeLocks.IsLocked(car) && !pipeLocks.IsActiveKey(car))
            {
                matchingCars.Add(car);
            }
        }

        matchingCars.Sort((first, second) => (first.transform.position - referencePosition).sqrMagnitude.CompareTo((second.transform.position - referencePosition).sqrMagnitude));

        if (matchingCars.Count > count)
        {
            matchingCars.RemoveRange(count, matchingCars.Count - count);
        }

        foreach (CarInteraction car in matchingCars)
        {
            if (!grid.TryGetCarCell(car, out Vector2Int cell))
            {
                continue;
            }

            if (IsSurroundedByCarsOrWalls(cell))
            {
                RememberBlockedAdjacentCars(cell);
            }

            pendingRemovalCells[car] = cell;
            car.RemovalRequested -= removalHandler;
            car.SetState(CarState.Matched);
        }

        return matchingCars;
    }

    public async UniTask ResetWaitingCars()
    {
        if (isBusy() || waitingAreaManager == null)
        {
            return;
        }

        List<CarInteraction> waitingCars = waitingAreaManager.GetWaitingCars();
        waitingCars.RemoveAll(car => car == null || !grid.OriginalCellsByCar.ContainsKey(car));

        if (waitingCars.Count == 0)
        {
            return;
        }

        setBusy(true);
        HashSet<CarInteraction> carsToReturnToGarages = FindCarsToReturnToGarages(waitingCars);
        var carsToAnimate = new List<CarInteraction>(waitingCars);

        foreach (CarInteraction car in carsToReturnToGarages)
        {
            if (car != null && !carsToAnimate.Contains(car))
            {
                carsToAnimate.Add(car);
            }
        }

        foreach (CarInteraction car in carsToAnimate)
        {
            car.SetState(CarState.Moving);
        }

        await WaitingAreaMatchAnimation.PlayAsync(carsToAnimate);

        if (owner == null)
        {
            return;
        }

        ReturnCarsToGarages(carsToReturnToGarages);

        var carsToRestore = new List<CarInteraction>();
        var carsRestoredToTable = new HashSet<CarInteraction>();
        var carsBlockedByElevatorReplacements = new List<CarInteraction>();

        foreach (CarInteraction car in waitingCars)
        {
            if (car == null || carsToReturnToGarages.Contains(car))
            {
                continue;
            }

            carsToRestore.Add(car);
            Vector2Int originalCell = grid.OriginalCellsByCar[car];

            if (grid.ObjectsByCell.ContainsKey(originalCell))
            {
                car.GetComponent<RectTransform>().localScale = Vector3.one * tableObjectManager.CarScale;

                if (grid.IsCellOccupiedByElevatorReplacement(originalCell))
                {
                    carsBlockedByElevatorReplacements.Add(car);
                }
                else
                {
                    car.SetState(CarState.Waiting);
                }

                continue;
            }

            RestoreCarToTable(car, originalCell);
            carsRestoredToTable.Add(car);
        }

        HashSet<CarInteraction> movedToStorage = waitingAreaManager.MoveCarsToExtraStorageAfterReset(carsBlockedByElevatorReplacements);

        foreach (CarInteraction car in carsBlockedByElevatorReplacements)
        {
            if (car != null && !movedToStorage.Contains(car))
            {
                car.SetState(CarState.Waiting);
            }
        }

        waitingAreaManager.CompactAfterReset();
        refreshCarStates(carsRestoredToTable);
        await WaitingAreaMatchAnimation.PlayReverseAsync(carsToRestore, Vector3.one * tableObjectManager.CarScale);

        if (owner == null)
        {
            return;
        }

        setBusy(false);
        refreshCarStates(null);
    }

    public bool TryReshuffleCars()
    {
        if (isBusy())
        {
            return false;
        }

        var carCells = new List<Vector2Int>();
        var cars = new List<CarInteraction>();

        foreach (KeyValuePair<Vector2Int, TableObject> entry in grid.ObjectsByCell)
        {
            if (entry.Value is CarInteraction car && car.ObjectState == ObjectState.Car && !pipeLocks.IsLocked(car) && !pipeLocks.IsActiveKey(car))
            {
                carCells.Add(entry.Key);
                cars.Add(car);
            }
        }

        if (cars.Count < 2)
        {
            return false;
        }

        setBusy(true);

        foreach (CarInteraction car in cars)
        {
            car.SetState(CarState.Blocked);
        }

        ReshuffleCarsAfterAnimation(carCells, cars).Forget();
        return true;
    }

    public void CompleteRemoval()
    {
        foreach (KeyValuePair<CarInteraction, Vector2Int> entry in pendingRemovalCells)
        {
            CarInteraction car = entry.Key;
            Vector2Int cell = entry.Value;

            if (grid.ObjectsByCell.TryGetValue(cell, out TableObject tableObject) && tableObject == car)
            {
                grid.ObjectsByCell.Remove(cell);
                carRemoved(cell, car);
            }

            grid.RemoveCarTracking(car);
            garageCars.Remove(car);
        }

        pendingRemovalCells.Clear();
        refreshCarStates(null);

        foreach (CarInteraction car in lockedNeighbors)
        {
            if (car != null && grid.TryGetCarCell(car, out _))
            {
                car.SetState(CarState.Blocked);
            }
        }

        lockedNeighbors.Clear();
        checkLevelCompleted();
    }

    public void Clear()
    {
        lockedNeighbors.Clear();
        pendingRemovalCells.Clear();
    }

    private async UniTask ReshuffleCarsAfterAnimation(List<Vector2Int> carCells, List<CarInteraction> cars)
    {
        await WaitingAreaMatchAnimation.PlayAsync(cars);

        if (owner == null)
        {
            return;
        }

        for (int index = cars.Count - 1; index > 0; index--)
        {
            int swapIndex = UnityEngine.Random.Range(0, index + 1);
            (cars[index], cars[swapIndex]) = (cars[swapIndex], cars[index]);
        }

        bool anyCarMoved = false;

        for (int index = 0; index < cars.Count; index++)
        {
            if (grid.ObjectsByCell[carCells[index]] != cars[index])
            {
                anyCarMoved = true;
                break;
            }
        }

        if (!anyCarMoved)
        {
            (cars[0], cars[1]) = (cars[1], cars[0]);
        }

        foreach (Vector2Int cell in carCells)
        {
            grid.ObjectsByCell.Remove(cell);
        }

        for (int index = 0; index < cars.Count; index++)
        {
            Vector2Int cell = carCells[index];
            CarInteraction car = cars[index];
            grid.ObjectsByCell.Add(cell, car);

            RectTransform carRect = car.GetComponent<RectTransform>();
            carRect.anchoredPosition = table.GetCellCenter(cell.x, cell.y);
            carRect.SetAsLastSibling();
        }

        await WaitingAreaMatchAnimation.PlayReverseAsync(cars, Vector3.one * tableObjectManager.CarScale);

        if (owner == null)
        {
            return;
        }

        setBusy(false);
        refreshCarStates(null);
    }

    private void RestoreCarToTable(CarInteraction car, Vector2Int cell)
    {
        RectTransform carRect = car.GetComponent<RectTransform>();
        carRect.SetParent(table.transform, false);
        carRect.anchorMin = new Vector2(0.5f, 0.5f);
        carRect.anchorMax = new Vector2(0.5f, 0.5f);
        carRect.pivot = new Vector2(0.5f, 0.5f);
        carRect.sizeDelta = table.CellSize;
        carRect.anchoredPosition = table.GetCellCenter(cell.x, cell.y);
        carRect.SetAsLastSibling();

        grid.ObjectsByCell.Add(cell, car);
        car.RemovalRequested -= removalHandler;
        car.RemovalRequested += removalHandler;
    }

    private bool IsSurroundedByCarsOrWalls(Vector2Int cell)
    {
        foreach (Vector2Int direction in AdjacentDirections)
        {
            Vector2Int adjacentCell = cell + direction;

            if (!table.IsValidCell(adjacentCell.x, adjacentCell.y) || !grid.ObjectsByCell.TryGetValue(adjacentCell, out TableObject adjacentObject) || adjacentObject == null || (adjacentObject.ObjectState != ObjectState.Car && adjacentObject.ObjectState != ObjectState.Wall && adjacentObject.ObjectState != ObjectState.Garage))
            {
                return false;
            }
        }

        return true;
    }

    private void RememberBlockedAdjacentCars(Vector2Int cell)
    {
        foreach (Vector2Int direction in AdjacentDirections)
        {
            Vector2Int adjacentCell = cell + direction;

            if (grid.ObjectsByCell.TryGetValue(adjacentCell, out TableObject adjacentObject) && adjacentObject is CarInteraction adjacentCar && adjacentCar.State == CarState.Blocked)
            {
                lockedNeighbors.Add(adjacentCar);
            }
        }
    }

    private HashSet<CarInteraction> FindCarsToReturnToGarages(IReadOnlyList<CarInteraction> waitingCars)
    {
        var waitingCarSet = new HashSet<CarInteraction>(waitingCars);
        var earliestResetOrderByGarage = new Dictionary<GarageObstacle, int>();

        foreach (CarInteraction car in waitingCars)
        {
            if (!TryGetGarageResetPoint(car, out GarageObstacle garage, out int releaseOrder))
            {
                continue;
            }

            if (!earliestResetOrderByGarage.TryGetValue(garage, out int earliestOrder) || releaseOrder < earliestOrder)
            {
                earliestResetOrderByGarage[garage] = releaseOrder;
            }
        }

        var carsToReturn = new HashSet<CarInteraction>();

        foreach (KeyValuePair<CarInteraction, GarageObstacle> entry in garageCars.Cars)
        {
            CarInteraction car = entry.Key;
            GarageObstacle garage = entry.Value;

            if (car == null || garage == null || !earliestResetOrderByGarage.TryGetValue(garage, out int earliestResetOrder) || !garageCars.TryGetReleaseOrder(car, out int releaseOrder) || releaseOrder <= earliestResetOrder)
            {
                continue;
            }

            if (waitingCarSet.Contains(car) || grid.TryGetCarCell(car, out _))
            {
                carsToReturn.Add(car);
            }
        }

        return carsToReturn;
    }

    private bool TryGetGarageResetPoint(CarInteraction car, out GarageObstacle garage, out int releaseOrder)
    {
        garage = null;
        releaseOrder = 0;

        if (car == null)
        {
            return false;
        }

        if (garageCars.TryGetOrigin(car, out garage) && garage != null && garageCars.TryGetReleaseOrder(car, out releaseOrder))
        {
            return true;
        }

        if (!grid.OriginalCellsByCar.TryGetValue(car, out Vector2Int originalCell))
        {
            return false;
        }

        Vector2Int garageCell = originalCell + Vector2Int.up;

        if (grid.ObjectsByCell.TryGetValue(garageCell, out TableObject tableObject) && tableObject is GarageObstacle garageAbove)
        {
            garage = garageAbove;
            return true;
        }

        return false;
    }

    private void ReturnCarsToGarages(HashSet<CarInteraction> carsToReturn)
    {
        var orderedCars = new List<CarInteraction>(carsToReturn);
        orderedCars.Sort((first, second) => garageCars.GetReleaseOrder(second).CompareTo(garageCars.GetReleaseOrder(first)));

        foreach (CarInteraction car in orderedCars)
        {
            if (car == null || !garageCars.TryGetOrigin(car, out GarageObstacle garage) || garage == null)
            {
                continue;
            }

            if (grid.TryGetCarCell(car, out Vector2Int cell))
            {
                grid.ObjectsByCell.Remove(cell);
            }

            garage.ReturnCar(car.CarType);
            grid.OriginalCellsByCar.Remove(car);
            garageCars.Remove(car);
            car.RemovalRequested -= removalHandler;
            UnityEngine.Object.Destroy(car.gameObject);
        }
    }
}
