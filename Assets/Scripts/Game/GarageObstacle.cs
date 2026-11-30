using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Occupies one table cell and stores the ordered car types configured for a garage.
/// </summary>
[DisallowMultipleComponent]
public sealed class GarageObstacle : TableObject
{
    [SerializeField] private Text remainingCarsText;
    [SerializeField] private RectTransform garageDoor;

    private List<int> storedCarTypes = new List<int>();

    public IReadOnlyList<int> StoredCarTypes => storedCarTypes;
    public int RemainingCarCount => storedCarTypes.Count;
    public bool HasStoredCars => storedCarTypes.Count > 0;

    private TableManager tableManager;
    private Table table;
    private Vector2Int cell;
    private bool isInitialized;
    private bool isReleasing;

    private void Awake()
    {
        SetObjectState(ObjectState.Garage);
    }

    public void Initialize(TableManager owner, Table ownerTable, Vector2Int garageCell, int[] carTypes)
    {
        SetObjectState(ObjectState.Garage);
        tableManager = owner;
        table = ownerTable;
        cell = garageCell;
        storedCarTypes.Clear();
        ResetDoor();

        if (carTypes != null)
        {
            foreach (int carType in carTypes)
            {
                storedCarTypes.Add(carType);
            }
        }

        RefreshRemainingCarsText();
        isInitialized = tableManager != null && table != null;
    }

    private void Update()
    {
        if (!isInitialized || isReleasing || storedCarTypes.Count == 0 || tableManager.IsCarRemovalInProgress)
        {
            return;
        }

        Vector2Int exitCell = cell + Vector2Int.down;

        if (!table.IsValidCell(exitCell.x, exitCell.y) || !tableManager.IsCellFree(exitCell))
        {
            return;
        }

        ReleaseNextCar(exitCell).Forget();
    }

    private async UniTaskVoid ReleaseNextCar(Vector2Int exitCell)
    {
        isReleasing = true;
        int carType = storedCarTypes[0];

        if (!tableManager.TryCreateGarageCar(carType, exitCell, out CarInteraction car))
        {
            isReleasing = false;
            return;
        }

        storedCarTypes.RemoveAt(0);
        RefreshRemainingCarsText();
        await GarageReleaseAnimation.PlayAsync(car, transform, table, cell, exitCell);

        if (this == null)
        {
            return;
        }

        if (!HasStoredCars)
        {
            await GarageDoorAnimation.PlayCloseAsync(garageDoor);
        }

        if (this != null && tableManager != null && car != null)
        {
            tableManager.CompleteGarageCarRelease(car);
        }

        isReleasing = false;
    }

    private void RefreshRemainingCarsText()
    {
        if (remainingCarsText == null)
        {
            return;
        }

        remainingCarsText.text = RemainingCarCount.ToString();
        remainingCarsText.gameObject.SetActive(HasStoredCars);
    }

    private void ResetDoor()
    {
        if (garageDoor == null)
        {
            return;
        }

        Vector3 scale = garageDoor.localScale;
        scale.y = 0f;
        garageDoor.localScale = scale;
        garageDoor.gameObject.SetActive(true);
    }
}
