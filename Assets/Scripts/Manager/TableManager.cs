using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Coordinates level objects and delegates specialized table behavior to focused services.
/// </summary>
public sealed class TableManager : MonoBehaviour
{
    [SerializeField] private Table table;
    [SerializeField] private WaitingAreaManager waitingAreaManager;
    [SerializeField] private TableObjectManager tableObjectManager;

    public event Action LevelCompleted;
    public event Action<Vector2Int, CarInteraction> CarRemovedFromCell;

    private readonly TableGridState grid = new TableGridState();
    private readonly TablePipeLockRegistry pipeLocks = new TablePipeLockRegistry();
    private readonly GarageCarRegistry garageCars = new GarageCarRegistry();
    private readonly List<PipeObstacle> pipeObstacles = new List<PipeObstacle>();
    private readonly List<ElevatorObstacle> elevatorObstacles = new List<ElevatorObstacle>();

    private TablePowerUpController powerUps;
    private bool levelCompletionRaised;
    private bool isCarRemovalInProgress;
    private int nextRuntimeCarId = 1;

    public bool IsCarRemovalInProgress => isCarRemovalInProgress;
    public float CarScale => tableObjectManager != null ? tableObjectManager.CarScale : 1f;

    private void Awake()
    {
        powerUps = new TablePowerUpController(this, table, waitingAreaManager, tableObjectManager, grid, pipeLocks, garageCars, () => isCarRemovalInProgress, value => isCarRemovalInProgress = value, RefreshCarStates, CheckLevelCompleted, HandleCarRemoval, RaiseCarRemoved);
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

    public void SetLevel(int level)
    {
        levelCompletionRaised = false;
        BuildGrid(Mathf.Max(1, level));
    }

    public bool IsCellFree(Vector2Int cell)
    {
        return grid.IsCellFree(table, cell);
    }

    public bool TryGetCarAtCell(Vector2Int cell, out CarInteraction car)
    {
        return grid.TryGetCarAtCell(cell, out car);
    }

    public bool TryCreateGarageCar(int carType, Vector2Int targetCell, out CarInteraction car)
    {
        car = null;

        if (!IsCellFree(targetCell) || !tableObjectManager.TryCreateGarageCar(nextRuntimeCarId, carType, targetCell, grid.ObjectsByCell, grid.OriginalCellsByCar, HandleCarRemoval, out car))
        {
            return false;
        }

        nextRuntimeCarId++;
        return true;
    }

    public bool TryCreateElevatorCar(int carType, Vector2Int targetCell, out CarInteraction car)
    {
        car = null;

        if (!IsCellFree(targetCell) || !tableObjectManager.TryCreateElevatorCar(nextRuntimeCarId, carType, targetCell, grid.ObjectsByCell, grid.OriginalCellsByCar, HandleCarRemoval, out car))
        {
            return false;
        }

        grid.ElevatorReplacementCars.Add(car);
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
        garageCars.Register(car, garage);
    }

    public void RegisterPipe(CarInteraction keyCar, IReadOnlyList<CarInteraction> blockedCars)
    {
        pipeLocks.Register(keyCar, blockedCars);
    }

    public List<CarInteraction> UnlockPipe(CarInteraction keyCar, IReadOnlyList<CarInteraction> blockedCars)
    {
        return pipeLocks.Unlock(keyCar, blockedCars);
    }

    public void CompletePipeUnlock(IReadOnlyList<CarInteraction> revealedCars)
    {
        pipeLocks.CompleteUnlock(revealedCars);
        RefreshCarStates();
    }

    public List<CarInteraction> TakeNearestCarsForPowerUp(int carType, int count, Vector3 referencePosition)
    {
        return powerUps.TakeNearestCars(carType, count, referencePosition);
    }

    public UniTask ResetWaitingCarsForPowerUp()
    {
        return powerUps.ResetWaitingCars();
    }

    public bool TryReshuffleCarsForPowerUp()
    {
        return powerUps.TryReshuffleCars();
    }

    public void NotifyPowerUpRemovalCompleted()
    {
        powerUps.CompleteRemoval();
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

        nextRuntimeCarId = tableObjectManager.CreateLevelObjects(level, this, grid.ObjectsByCell, grid.OriginalCellsByCar, pipeObstacles, elevatorObstacles, HandleCarRemoval);

        if (table.TryGetComponent(out WallSurface wallSurface))
        {
            wallSurface.Show(table, grid.ObjectsByCell);
        }

        RefreshCarStates();
    }

    private void HandleCarRemoval(CarInteraction car)
    {
        if (isCarRemovalInProgress || car == null || waitingAreaManager == null || !waitingAreaManager.HasFreeSlot)
        {
            return;
        }

        if (!grid.TryGetCarCell(car, out Vector2Int occupiedCell) || !TryGetRemovalPath(occupiedCell, car, out List<Vector2Int> path))
        {
            RefreshCarStates();
            return;
        }

        isCarRemovalInProgress = true;
        car.SetState(CarState.Moving);
        RemoveCarAfterAnimation(car, occupiedCell, path).Forget();
    }

    private async UniTask RemoveCarAfterAnimation(CarInteraction car, Vector2Int occupiedCell, IReadOnlyList<Vector2Int> path)
    {
        await CarRemovalAnimation.PlayAsync(car.GetComponent<RectTransform>(), car.VisualTransform, table, path, car.TireMarksPrefab);

        if (this == null || car == null)
        {
            return;
        }

        bool movedToWaitingArea = await waitingAreaManager.TryMoveCar(car, table.GetComponent<RectTransform>());

        if (this == null || car == null)
        {
            return;
        }

        if (!movedToWaitingArea)
        {
            isCarRemovalInProgress = false;
            RefreshCarStates();
            return;
        }

        grid.ObjectsByCell.Remove(occupiedCell);
        car.RemovalRequested -= HandleCarRemoval;
        isCarRemovalInProgress = false;
        RaiseCarRemoved(occupiedCell, car);
        RefreshCarStates();
        CheckLevelCompleted();
    }

    private void RefreshCarStates(HashSet<CarInteraction> carsWithoutMysteryAnimation = null)
    {
        foreach (KeyValuePair<Vector2Int, TableObject> entry in grid.ObjectsByCell)
        {
            if (!(entry.Value is CarInteraction car))
            {
                continue;
            }

            CarState state = !pipeLocks.IsLocked(car) && TryGetRemovalPath(entry.Key, car, out _) ? CarState.Removable : CarState.Blocked;
            bool animateMysteryTransition = carsWithoutMysteryAnimation == null || !carsWithoutMysteryAnimation.Contains(car);
            car.SetState(state, animateMysteryTransition);
        }
    }

    private bool TryGetRemovalPath(Vector2Int startCell, CarInteraction movingCar, out List<Vector2Int> path)
    {
        return CarRemovalAnimation.TryFindPath(startCell, table, cell => grid.IsCellBlocked(cell, movingCar), out path);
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

        foreach (TableObject tableObject in grid.ObjectsByCell.Values)
        {
            if (tableObject != null && (tableObject.ObjectState == ObjectState.Car || (tableObject is GarageObstacle garage && garage.HasStoredCars)))
            {
                return true;
            }
        }

        return false;
    }

    private void ClearGrid()
    {
        if (table != null && table.TryGetComponent(out WallSurface wallSurface))
        {
            wallSurface.Clear();
        }

        DisposeObstacles(pipeObstacles, obstacle => obstacle.Dispose());
        DisposeObstacles(elevatorObstacles, obstacle => obstacle.Dispose());

        foreach (TableObject tableObject in grid.ObjectsByCell.Values)
        {
            if (tableObject == null)
            {
                continue;
            }

            if (tableObject is CarInteraction car)
            {
                car.RemovalRequested -= HandleCarRemoval;
            }

            Destroy(tableObject.gameObject);
        }

        grid.Clear();
        pipeLocks.Clear();
        garageCars.Clear();
        powerUps.Clear();
        levelCompletionRaised = false;
        isCarRemovalInProgress = false;
        nextRuntimeCarId = 1;
    }

    private void DisposeObstacles<T>(List<T> obstacles, Action<T> dispose) where T : MonoBehaviour
    {
        foreach (T obstacle in obstacles)
        {
            if (obstacle == null)
            {
                continue;
            }

            dispose(obstacle);
            Destroy(obstacle.gameObject);
        }

        obstacles.Clear();
    }

    private void RaiseCarRemoved(Vector2Int cell, CarInteraction car)
    {
        CarRemovedFromCell?.Invoke(cell, car);
    }
}
