using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Manages gameplay state for all objects occupying cells in the level table.
/// </summary>
public sealed class TableManager : MonoBehaviour
{
    private static readonly Vector2Int[] AdjacentDirections =
    {
        Vector2Int.up,
        Vector2Int.down,
        Vector2Int.left,
        Vector2Int.right
    };

    [SerializeField] private Table table;
    [SerializeField] private WaitingAreaManager waitingAreaManager;
    [SerializeField] private TableObjectManager tableObjectManager;

    public event Action LevelCompleted;
    public event Action<Vector2Int, CarInteraction> CarRemovedFromCell;

    private readonly Dictionary<Vector2Int, TableObject> objectsByCell = new Dictionary<Vector2Int, TableObject>();
    private readonly Dictionary<CarInteraction, Vector2Int> originalCellsByCar = new Dictionary<CarInteraction, Vector2Int>();
    private readonly Dictionary<CarInteraction, GarageObstacle> garageOriginsByCar = new Dictionary<CarInteraction, GarageObstacle>();
    private readonly Dictionary<CarInteraction, int> garageReleaseOrdersByCar = new Dictionary<CarInteraction, int>();
    private readonly Dictionary<CarInteraction, int> pipeLockCounts = new Dictionary<CarInteraction, int>();
    private readonly Dictionary<CarInteraction, int> activePipeKeyCounts = new Dictionary<CarInteraction, int>();
    private readonly HashSet<CarInteraction> pipeRevealLockedCars = new HashSet<CarInteraction>();
    private readonly List<PipeObstacle> pipeObstacles = new List<PipeObstacle>();
    private readonly List<ElevatorObstacle> elevatorObstacles = new List<ElevatorObstacle>();
    private readonly HashSet<CarInteraction> elevatorReplacementCars = new HashSet<CarInteraction>();
    private readonly HashSet<CarInteraction> powerUpLockedNeighbors = new HashSet<CarInteraction>();
    private readonly Dictionary<CarInteraction, Vector2Int> pendingPowerUpRemovalCells = new Dictionary<CarInteraction, Vector2Int>();
    private bool levelCompletionRaised;
    private bool isCarRemovalInProgress;
    private int nextRuntimeCarId = 1;
    private int nextGarageReleaseOrder = 1;

    public bool IsCarRemovalInProgress => isCarRemovalInProgress;
    public float CarScale => tableObjectManager != null ? tableObjectManager.CarScale : 1f;

    public void SetLevel(int level)
    {
        var levelNumber = Mathf.Max(1, level);

        levelCompletionRaised = false;
        BuildGrid(levelNumber);
    }

    private void OnEnable()
    {
        if (waitingAreaManager != null)
        {
            waitingAreaManager.BecameEmpty += CheckLevelCompleted;
        }
    }

    private void OnDisable()
    {
        if (waitingAreaManager != null)
        {
            waitingAreaManager.BecameEmpty -= CheckLevelCompleted;
        }
    }

    private void BuildGrid(int levelNumber)
    {
        ClearGrid();

        if (table == null || waitingAreaManager == null || tableObjectManager == null || !tableObjectManager.IsConfigured)
        {
            Debug.LogError("TableManager: something is missing.", this);
            return;
        }

        LevelData level = LevelJsonReader.Read(levelNumber);
        
        if (level == null)
        {
            return;
        }

        nextRuntimeCarId = tableObjectManager.CreateLevelObjects(level, this, objectsByCell, originalCellsByCar, pipeObstacles, elevatorObstacles, HandleCarRemoval);
        RefreshCarStates();
    }

    public bool IsCellFree(Vector2Int cell)
    {
        return table != null && table.IsValidCell(cell.x, cell.y) && !objectsByCell.ContainsKey(cell);
    }

    public bool TryCreateGarageCar(int carType, Vector2Int targetCell, out CarInteraction car)
    {
        car = null;

        if (!IsCellFree(targetCell))
        {
            return false;
        }

        if (!tableObjectManager.TryCreateGarageCar(nextRuntimeCarId, carType, targetCell, objectsByCell, originalCellsByCar, HandleCarRemoval, out car))
        {
            return false;
        }

        nextRuntimeCarId++;
        return true;
    }

    public bool TryCreateElevatorCar(int carType, Vector2Int targetCell, out CarInteraction car)
    {
        car = null;

        if (!IsCellFree(targetCell))
        {
            return false;
        }

        if (!tableObjectManager.TryCreateElevatorCar(nextRuntimeCarId, carType, targetCell, objectsByCell, originalCellsByCar, HandleCarRemoval, out car))
        {
            return false;
        }

        elevatorReplacementCars.Add(car);
        nextRuntimeCarId++;
        return true;
    }

    public void BeginElevatorTransition()
    {
        isCarRemovalInProgress = true;
    }

    public void CompleteElevatorTransition()
    {
        isCarRemovalInProgress = false;
        RefreshCarStates();
        CheckLevelCompleted();
    }

    public void CompleteGarageCarRelease(CarInteraction car)
    {
        if (car == null)
        {
            return;
        }

        RefreshCarStates();
        CheckLevelCompleted();
    }

    public void RegisterGarageCar(CarInteraction car, GarageObstacle garage)
    {
        if (car != null && garage != null)
        {
            garageOriginsByCar[car] = garage;
            garageReleaseOrdersByCar[car] = nextGarageReleaseOrder++;
        }
    }

    private void HandleCarRemoval(CarInteraction carInteraction)
    {
        if (isCarRemovalInProgress || carInteraction == null || waitingAreaManager == null || !waitingAreaManager.HasFreeSlot)
        {
            return;
        }

        if (!TryGetCarCell(carInteraction, out Vector2Int occupiedCell) || !TryGetRemovalPath(occupiedCell, carInteraction, out List<Vector2Int> path))
        {
            RefreshCarStates();
            return;
        }

        isCarRemovalInProgress = true;
        carInteraction.SetState(CarState.Moving);
        RemoveCarAfterAnimation(carInteraction, occupiedCell, path).Forget();
    }

    private async UniTask RemoveCarAfterAnimation(CarInteraction carInteraction, Vector2Int occupiedCell, IReadOnlyList<Vector2Int> path)
    {
        RectTransform carRect = carInteraction.GetComponent<RectTransform>();
        await CarRemovalAnimation.PlayAsync(carRect, table, path);

        if (this == null || carInteraction == null)
        {
            return;
        }

        bool movedToWaitingArea = await waitingAreaManager.TryMoveCar(carInteraction);

        if (this == null || carInteraction == null)
        {
            return;
        }

        if (!movedToWaitingArea)
        {
            isCarRemovalInProgress = false;
            RefreshCarStates();
            return;
        }

        objectsByCell.Remove(occupiedCell);
        carInteraction.RemovalRequested -= HandleCarRemoval;
        isCarRemovalInProgress = false;
        CarRemovedFromCell?.Invoke(occupiedCell, carInteraction);
        RefreshCarStates();

        CheckLevelCompleted();
    }

    private void CheckLevelCompleted()
    {
        if (levelCompletionRaised || HasRemainingCarObjects() || waitingAreaManager == null || !waitingAreaManager.IsEmpty)
        {
            return;
        }

        levelCompletionRaised = true;
        LevelCompleted?.Invoke();
    }

    private bool HasRemainingCarObjects()
    {
        foreach (ElevatorObstacle elevator in elevatorObstacles)
        {
            if (elevator != null && elevator.HasPendingCars)
            {
                return true;
            }
        }

        foreach (TableObject tableObject in objectsByCell.Values)
        {
            if (tableObject != null && (tableObject.ObjectState == ObjectState.Car || (tableObject is GarageObstacle garage && garage.HasStoredCars)))
            {
                return true;
            }
        }

        return false;
    }

    public List<CarInteraction> TakeNearestCarsForPowerUp(int carType, int count, Vector3 referencePosition)
    {
        var matchingCars = new List<CarInteraction>();

        if (count <= 0)
        {
            return matchingCars;
        }

        foreach (TableObject tableObject in objectsByCell.Values)
        {
            if (tableObject is CarInteraction car && car.CarType == carType && car.State != CarState.Matched && !IsPipeLocked(car) && !IsActivePipeKey(car))
            {
                matchingCars.Add(car);
            }
        }

        matchingCars.Sort((first, second) =>
        {
            float firstDistance = (first.transform.position - referencePosition).sqrMagnitude;
            float secondDistance = (second.transform.position - referencePosition).sqrMagnitude;
            return firstDistance.CompareTo(secondDistance);
        });

        if (matchingCars.Count > count)
        {
            matchingCars.RemoveRange(count, matchingCars.Count - count);
        }

        foreach (CarInteraction car in matchingCars)
        {
            if (!TryGetCarCell(car, out Vector2Int cell))
            {
                continue;
            }

            if (IsSurroundedByCarsOrWalls(cell))
            {
                RememberBlockedAdjacentCars(cell);
            }

            pendingPowerUpRemovalCells[car] = cell;
            car.RemovalRequested -= HandleCarRemoval;
            car.SetState(CarState.Matched);
        }

        return matchingCars;
    }

    public async UniTask ResetWaitingCarsForPowerUp()
    {
        if (isCarRemovalInProgress || waitingAreaManager == null)
        {
            return;
        }

        List<CarInteraction> waitingCars = waitingAreaManager.GetWaitingCars();
        waitingCars.RemoveAll(car => car == null || !originalCellsByCar.ContainsKey(car));

        if (waitingCars.Count == 0)
        {
            return;
        }

        isCarRemovalInProgress = true;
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

        if (this == null)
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

            Vector2Int originalCell = originalCellsByCar[car];

            if (objectsByCell.ContainsKey(originalCell))
            {
                car.GetComponent<RectTransform>().localScale = Vector3.one * tableObjectManager.CarScale;

                if (IsCellOccupiedByElevatorReplacement(originalCell))
                {
                    carsBlockedByElevatorReplacements.Add(car);
                }
                else
                {
                    car.SetState(CarState.Waiting);
                }

                continue;
            }

            RectTransform carRect = car.GetComponent<RectTransform>();
            carRect.SetParent(table.transform, false);
            carRect.anchorMin = new Vector2(0.5f, 0.5f);
            carRect.anchorMax = new Vector2(0.5f, 0.5f);
            carRect.pivot = new Vector2(0.5f, 0.5f);
            carRect.sizeDelta = table.CellSize;
            carRect.anchoredPosition = table.GetCellCenter(originalCell.x, originalCell.y);
            carRect.SetAsLastSibling();

            objectsByCell.Add(originalCell, car);
            carsRestoredToTable.Add(car);
            car.RemovalRequested -= HandleCarRemoval;
            car.RemovalRequested += HandleCarRemoval;
        }

        HashSet<CarInteraction> carsMovedToExtraStorage = waitingAreaManager.MoveCarsToExtraStorageAfterReset(carsBlockedByElevatorReplacements);

        foreach (CarInteraction car in carsBlockedByElevatorReplacements)
        {
            if (car != null && !carsMovedToExtraStorage.Contains(car))
            {
                car.SetState(CarState.Waiting);
            }
        }

        waitingAreaManager.CompactAfterReset();
        RefreshCarStates(carsRestoredToTable);
        await WaitingAreaMatchAnimation.PlayReverseAsync(carsToRestore, Vector3.one * tableObjectManager.CarScale);

        if (this == null)
        {
            return;
        }

        isCarRemovalInProgress = false;
        RefreshCarStates();
    }

    public bool TryReshuffleCarsForPowerUp()
    {
        if (isCarRemovalInProgress)
        {
            return false;
        }

        var carCells = new List<Vector2Int>();
        var cars = new List<CarInteraction>();

        foreach (KeyValuePair<Vector2Int, TableObject> entry in objectsByCell)
        {
            if (entry.Value is CarInteraction car && car.ObjectState == ObjectState.Car && !IsPipeLocked(car) && !IsActivePipeKey(car))
            {
                carCells.Add(entry.Key);
                cars.Add(car);
            }
        }

        if (cars.Count < 2)
        {
            return false;
        }

        isCarRemovalInProgress = true;

        foreach (CarInteraction car in cars)
        {
            car.SetState(CarState.Blocked);
        }

        ReshuffleCarsAfterAnimation(carCells, cars).Forget();
        return true;
    }

    private async UniTask ReshuffleCarsAfterAnimation(List<Vector2Int> carCells, List<CarInteraction> cars)
    {
        await WaitingAreaMatchAnimation.PlayAsync(cars);

        if (this == null)
        {
            return;
        }

        for (int index = cars.Count - 1; index > 0; index--)
        {
            int swapIndex = UnityEngine.Random.Range(0, index + 1);
            CarInteraction temporary = cars[index];
            cars[index] = cars[swapIndex];
            cars[swapIndex] = temporary;
        }

        bool anyCarMoved = false;

        for (int index = 0; index < cars.Count; index++)
        {
            if (objectsByCell[carCells[index]] != cars[index])
            {
                anyCarMoved = true;
                break;
            }
        }

        if (!anyCarMoved)
        {
            CarInteraction temporary = cars[0];
            cars[0] = cars[1];
            cars[1] = temporary;
        }

        foreach (Vector2Int cell in carCells)
        {
            objectsByCell.Remove(cell);
        }

        for (int index = 0; index < cars.Count; index++)
        {
            Vector2Int cell = carCells[index];
            CarInteraction car = cars[index];
            objectsByCell.Add(cell, car);

            RectTransform carRect = car.GetComponent<RectTransform>();
            carRect.anchoredPosition = table.GetCellCenter(cell.x, cell.y);
            carRect.SetAsLastSibling();
        }

        await WaitingAreaMatchAnimation.PlayReverseAsync(cars, Vector3.one * tableObjectManager.CarScale);

        if (this == null)
        {
            return;
        }

        isCarRemovalInProgress = false;
        RefreshCarStates();
    }

    public void NotifyPowerUpRemovalCompleted()
    {
        foreach (KeyValuePair<CarInteraction, Vector2Int> entry in pendingPowerUpRemovalCells)
        {
            CarInteraction car = entry.Key;
            Vector2Int cell = entry.Value;

            if (objectsByCell.TryGetValue(cell, out TableObject tableObject) && tableObject == car)
            {
                objectsByCell.Remove(cell);
                CarRemovedFromCell?.Invoke(cell, car);
            }

            originalCellsByCar.Remove(car);
            garageOriginsByCar.Remove(car);
            garageReleaseOrdersByCar.Remove(car);
            elevatorReplacementCars.Remove(car);
        }

        pendingPowerUpRemovalCells.Clear();
        RefreshCarStates();

        foreach (CarInteraction car in powerUpLockedNeighbors)
        {
            if (car != null && TryGetCarCell(car, out _))
            {
                car.SetState(CarState.Blocked);
            }
        }

        powerUpLockedNeighbors.Clear();
        CheckLevelCompleted();
    }

    private bool IsSurroundedByCarsOrWalls(Vector2Int cell)
    {
        foreach (Vector2Int direction in AdjacentDirections)
        {
            Vector2Int adjacentCell = cell + direction;

            if (!table.IsValidCell(adjacentCell.x, adjacentCell.y) || !objectsByCell.TryGetValue(adjacentCell, out TableObject adjacentObject) || adjacentObject == null || (adjacentObject.ObjectState != ObjectState.Car && adjacentObject.ObjectState != ObjectState.Wall && adjacentObject.ObjectState != ObjectState.Garage))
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

            if (objectsByCell.TryGetValue(adjacentCell, out TableObject adjacentObject) && adjacentObject is CarInteraction adjacentCar && adjacentCar.State == CarState.Blocked)
            {
                powerUpLockedNeighbors.Add(adjacentCar);
            }
        }
    }

    private void RefreshCarStates(HashSet<CarInteraction> carsWithoutMysteryAnimation = null)
    {
        foreach (KeyValuePair<Vector2Int, TableObject> entry in objectsByCell)
        {
            if (entry.Value == null || entry.Value.ObjectState != ObjectState.Car || !(entry.Value is CarInteraction carInteraction))
            {
                continue;
            }

            CarState state = !IsPipeLocked(carInteraction) && TryGetRemovalPath(entry.Key, carInteraction, out _) ? CarState.Removable : CarState.Blocked;
            bool animateMysteryTransition = carsWithoutMysteryAnimation == null || !carsWithoutMysteryAnimation.Contains(carInteraction);

            carInteraction.SetState(state, animateMysteryTransition);
        }
    }

    public void RegisterPipe(CarInteraction keyCar, IReadOnlyList<CarInteraction> blockedCars)
    {
        ChangeCount(activePipeKeyCounts, keyCar, 1);

        foreach (CarInteraction car in blockedCars)
        {
            ChangeCount(pipeLockCounts, car, 1);
            car.SetState(CarState.Blocked);
            car.gameObject.SetActive(false);
        }
    }

    public List<CarInteraction> UnlockPipe(CarInteraction keyCar, IReadOnlyList<CarInteraction> blockedCars)
    {
        var revealedCars = new List<CarInteraction>();
        ChangeCount(activePipeKeyCounts, keyCar, -1);

        foreach (CarInteraction car in blockedCars)
        {
            ChangeCount(pipeLockCounts, car, -1);

            if (car != null && !IsPipeLocked(car))
            {
                car.gameObject.SetActive(true);
                pipeRevealLockedCars.Add(car);
                revealedCars.Add(car);
            }
        }

        return revealedCars;
    }

    public void CompletePipeUnlock(IReadOnlyList<CarInteraction> revealedCars)
    {
        foreach (CarInteraction car in revealedCars)
        {
            pipeRevealLockedCars.Remove(car);
        }

        RefreshCarStates();
    }

    public bool TryGetCarAtCell(Vector2Int cell, out CarInteraction car)
    {
        if (objectsByCell.TryGetValue(cell, out TableObject tableObject) && tableObject is CarInteraction carInteraction)
        {
            car = carInteraction;
            return true;
        }

        car = null;
        return false;
    }

    private bool IsPipeLocked(CarInteraction car)
    {
        return car != null && ((pipeLockCounts.TryGetValue(car, out int count) && count > 0) || pipeRevealLockedCars.Contains(car));
    }

    private bool IsActivePipeKey(CarInteraction car)
    {
        return car != null && activePipeKeyCounts.TryGetValue(car, out int count) && count > 0;
    }

    private static void ChangeCount(Dictionary<CarInteraction, int> counts, CarInteraction car, int change)
    {
        if (car == null)
        {
            return;
        }

        counts.TryGetValue(car, out int currentCount);
        int newCount = currentCount + change;

        if (newCount > 0)
        {
            counts[car] = newCount;
        }
        else
        {
            counts.Remove(car);
        }
    }

    private bool TryGetRemovalPath(Vector2Int startCell, CarInteraction movingCar, out List<Vector2Int> path)
    {
        return CarRemovalAnimation.TryFindPath(startCell, table, cell => IsCellBlocked(cell, movingCar), out path);
    }

    private bool IsCellBlocked(Vector2Int cell, CarInteraction movingCar)
    {
        if (!objectsByCell.TryGetValue(cell, out TableObject tableObject) || tableObject == null)
        {
            return false;
        }

        return tableObject.ObjectState == ObjectState.Wall || tableObject.ObjectState == ObjectState.Garage || (tableObject.ObjectState == ObjectState.Car && tableObject != movingCar);
    }

    private bool TryGetCarCell(CarInteraction carInteraction, out Vector2Int cell)
    {
        foreach (KeyValuePair<Vector2Int, TableObject> entry in objectsByCell)
        {
            if (entry.Value != carInteraction)
            {
                continue;
            }

            cell = entry.Key;
            return true;
        }

        cell = default;
        return false;
    }

    private void ClearGrid()
    {
        foreach (PipeObstacle pipeObstacle in pipeObstacles)
        {
            if (pipeObstacle == null)
            {
                continue;
            }

            pipeObstacle.Dispose();
            Destroy(pipeObstacle.gameObject);
        }

        pipeObstacles.Clear();

        foreach (ElevatorObstacle elevatorObstacle in elevatorObstacles)
        {
            if (elevatorObstacle == null)
            {
                continue;
            }

            elevatorObstacle.Dispose();
            Destroy(elevatorObstacle.gameObject);
        }

        elevatorObstacles.Clear();
        elevatorReplacementCars.Clear();

        foreach (TableObject tableObject in objectsByCell.Values)
        {
            if (tableObject == null)
            {
                continue;
            }

            if (tableObject.ObjectState == ObjectState.Car && tableObject is CarInteraction carInteraction)
            {
                carInteraction.RemovalRequested -= HandleCarRemoval;
            }

            Destroy(tableObject.gameObject);
        }

        objectsByCell.Clear();
        originalCellsByCar.Clear();
        garageOriginsByCar.Clear();
        garageReleaseOrdersByCar.Clear();
        pipeLockCounts.Clear();
        activePipeKeyCounts.Clear();
        pipeRevealLockedCars.Clear();
        powerUpLockedNeighbors.Clear();
        pendingPowerUpRemovalCells.Clear();
        levelCompletionRaised = false;
        isCarRemovalInProgress = false;
        nextRuntimeCarId = 1;
        nextGarageReleaseOrder = 1;
    }

    private bool IsCellOccupiedByElevatorReplacement(Vector2Int cell)
    {
        return objectsByCell.TryGetValue(cell, out TableObject tableObject) && tableObject is CarInteraction car && elevatorReplacementCars.Contains(car);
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

        foreach (KeyValuePair<CarInteraction, GarageObstacle> entry in garageOriginsByCar)
        {
            CarInteraction car = entry.Key;
            GarageObstacle garage = entry.Value;

            if (car == null || garage == null || !earliestResetOrderByGarage.TryGetValue(garage, out int earliestResetOrder) || !garageReleaseOrdersByCar.TryGetValue(car, out int releaseOrder) || releaseOrder <= earliestResetOrder)
            {
                continue;
            }

            if (waitingCarSet.Contains(car) || TryGetCarCell(car, out _))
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

        if (garageOriginsByCar.TryGetValue(car, out garage) && garage != null && garageReleaseOrdersByCar.TryGetValue(car, out releaseOrder))
        {
            return true;
        }

        if (!originalCellsByCar.TryGetValue(car, out Vector2Int originalCell))
        {
            return false;
        }

        Vector2Int garageCell = originalCell + Vector2Int.up;

        if (objectsByCell.TryGetValue(garageCell, out TableObject tableObject) && tableObject is GarageObstacle garageAbove)
        {
            garage = garageAbove;
            releaseOrder = 0;
            return true;
        }

        return false;
    }

    private void ReturnCarsToGarages(HashSet<CarInteraction> carsToReturn)
    {
        var orderedCars = new List<CarInteraction>(carsToReturn);
        orderedCars.Sort((first, second) => garageReleaseOrdersByCar[second].CompareTo(garageReleaseOrdersByCar[first]));

        foreach (CarInteraction car in orderedCars)
        {
            if (car == null || !garageOriginsByCar.TryGetValue(car, out GarageObstacle garage) || garage == null)
            {
                continue;
            }

            if (TryGetCarCell(car, out Vector2Int cell))
            {
                objectsByCell.Remove(cell);
            }

            garage.ReturnCar(car.CarType);
            originalCellsByCar.Remove(car);
            garageOriginsByCar.Remove(car);
            garageReleaseOrdersByCar.Remove(car);
            car.RemovalRequested -= HandleCarRemoval;
            Destroy(car.gameObject);
        }
    }

}
