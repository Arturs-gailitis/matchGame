using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Creates and configures every object that is placed on the level table.
/// TableManager remains responsible for gameplay state and object lifetime.
/// </summary>
[DisallowMultipleComponent]
public sealed class TableObjectManager : MonoBehaviour
{
    [SerializeField] private Table table;
    [SerializeField] private GameObject carPrefab;
    [SerializeField] private GameObject wallPrefab;
    [SerializeField] private GameObject garagePrefab;
    [SerializeField] private Sprite pipeKeySprite;
    [SerializeField] private Sprite elevatorDoorSprite;
    [SerializeField] private TextAsset carSpriteConfig;
    [SerializeField] private Sprite[] carSprites;
    [SerializeField, Range(0.5f, 1f)] private float carScale = 0.8f;
    [SerializeField, Range(0f, 0.2f)] private float wallConnectionOverlap;

    public float CarScale => carScale;
    public bool IsConfigured => table != null && carPrefab != null && wallPrefab != null && garagePrefab != null && pipeKeySprite != null && elevatorDoorSprite != null && carSpriteConfig != null;

    public int CreateLevelObjects(LevelData level, TableManager tableManager, Dictionary<Vector2Int, TableObject> objectsByCell, Dictionary<CarInteraction, Vector2Int> originalCellsByCar, List<PipeObstacle> pipeObstacles, List<ElevatorObstacle> elevatorObstacles, Action<CarInteraction> removalHandler)
    {
        GridLayoutGroup layoutGroup = table.GetComponent<GridLayoutGroup>();

        if (layoutGroup != null)
        {
            layoutGroup.enabled = false;
        }

        Dictionary<int, CarSpriteConfig> configsByType = CreateConfigLookup();
        Dictionary<string, Sprite> spritesByName = CreateSpriteLookup();
        int nextRuntimeCarId = 1;

        foreach (LevelCarData carData in level.cars)
        {
            nextRuntimeCarId = Mathf.Max(nextRuntimeCarId, carData.id + 1);

            if (!TryGetCarSprite(carData.type, configsByType, spritesByName, out Sprite sprite))
            {
                continue;
            }

            if (!table.IsValidCell(carData.x, carData.y))
            {
                Debug.LogError($"TableObjectManager: car {carData.id} has invalid cell ({carData.x}, {carData.y}).", this);
                continue;
            }

            CreateAndRegisterCar(carData, sprite, objectsByCell, originalCellsByCar, removalHandler);
        }

        CreateGarageObstacles(level.garages, tableManager, objectsByCell);
        CreatePipeObstacles(level.pipes, tableManager, pipeObstacles);
        CreateElevatorObstacles(level.elevators, tableManager, elevatorObstacles);
        CreateWallsForEmptyCells(objectsByCell);
        return nextRuntimeCarId;
    }

    public bool TryCreateGarageCar(int carId, int carType, Vector2Int targetCell, Dictionary<Vector2Int, TableObject> objectsByCell, Dictionary<CarInteraction, Vector2Int> originalCellsByCar, Action<CarInteraction> removalHandler, out CarInteraction car)
    {
        return TryCreateRuntimeCar("GarageCar", carId, carType, targetCell, objectsByCell, originalCellsByCar, removalHandler, out car);
    }

    public bool TryCreateElevatorCar(int carId, int carType, Vector2Int targetCell, Dictionary<Vector2Int, TableObject> objectsByCell, Dictionary<CarInteraction, Vector2Int> originalCellsByCar, Action<CarInteraction> removalHandler, out CarInteraction car)
    {
        return TryCreateRuntimeCar("ElevatorCar", carId, carType, targetCell, objectsByCell, originalCellsByCar, removalHandler, out car);
    }

    private bool TryCreateRuntimeCar(string namePrefix, int carId, int carType, Vector2Int targetCell, Dictionary<Vector2Int, TableObject> objectsByCell, Dictionary<CarInteraction, Vector2Int> originalCellsByCar, Action<CarInteraction> removalHandler, out CarInteraction car)
    {
        car = null;

        if (!table.IsValidCell(targetCell.x, targetCell.y) || objectsByCell.ContainsKey(targetCell))
        {
            return false;
        }

        if (!TryGetCarSprite(carType, CreateConfigLookup(), CreateSpriteLookup(), out Sprite sprite))
        {
            return false;
        }

        var carData = new LevelCarData
        {
            id = carId,
            x = targetCell.x,
            y = targetCell.y,
            type = carType
        };

        car = CreateAndRegisterCar(carData, sprite, objectsByCell, originalCellsByCar, removalHandler);
        car.gameObject.name = $"{namePrefix}_{carId}";
        car.SetState(CarState.Blocked);
        return true;
    }

    private void CreateGarageObstacles(IEnumerable<LevelGarageData> garageDataEntries, TableManager tableManager, Dictionary<Vector2Int, TableObject> objectsByCell)
    {
        int garageIndex = 0;

        foreach (LevelGarageData garageData in garageDataEntries)
        {
            garageIndex++;

            if (garageData == null || garageData.position == null)
            {
                Debug.LogError($"TableObjectManager: garage {garageIndex} has no position and was skipped.", this);
                continue;
            }

            Vector2Int cell = new Vector2Int(garageData.position.x, garageData.position.y);

            if (!table.IsValidCell(cell.x, cell.y))
            {
                Debug.LogError($"TableObjectManager: garage {garageIndex} has invalid cell ({cell.x}, {cell.y}).", this);
                continue;
            }

            if (objectsByCell.ContainsKey(cell))
            {
                Debug.LogError($"TableObjectManager: garage {garageIndex} cell ({cell.x}, {cell.y}) is already occupied.", this);
                continue;
            }

            GameObject garageObject = Instantiate(garagePrefab, table.transform, false);
            garageObject.name = $"Garage_{garageIndex}";
            GarageObstacle garageObstacle = garageObject.GetComponent<GarageObstacle>();

            if (garageObstacle == null)
            {
                Debug.LogError($"TableObjectManager: garage prefab has no {nameof(GarageObstacle)} component.", this);
                Destroy(garageObject);
                continue;
            }

            garageObstacle.Initialize(tableManager, table, cell, garageData.cars);
            objectsByCell.Add(cell, garageObstacle);

            RectTransform garageRect = garageObject.GetComponent<RectTransform>();
            ConfigureRect(garageRect, table.CellSize, table.GetCellCenter(cell.x, cell.y));
            garageRect.SetAsLastSibling();
        }
    }

    private void CreatePipeObstacles(IEnumerable<LevelPipeData> pipeDataEntries, TableManager tableManager, List<PipeObstacle> pipeObstacles)
    {
        int pipeIndex = 0;

        foreach (LevelPipeData pipeData in pipeDataEntries)
        {
            pipeIndex++;
            GameObject pipeObject = new GameObject($"Pipe_{pipeIndex}", typeof(RectTransform), typeof(PipeObstacle));
            pipeObject.transform.SetParent(table.transform, false);
            PipeObstacle pipeObstacle = pipeObject.GetComponent<PipeObstacle>();

            if (pipeObstacle.TryInitialize(tableManager, table, pipeKeySprite, pipeData, pipeIndex))
            {
                pipeObstacles.Add(pipeObstacle);
            }
            else
            {
                Debug.LogError($"TableObjectManager: pipe {pipeIndex} has invalid configuration and was skipped.", this);
                Destroy(pipeObject);
            }
        }
    }

    private void CreateElevatorObstacles(IEnumerable<LevelElevatorData> elevatorDataEntries, TableManager tableManager, List<ElevatorObstacle> elevatorObstacles)
    {
        int elevatorIndex = 0;

        foreach (LevelElevatorData elevatorData in elevatorDataEntries)
        {
            elevatorIndex++;
            GameObject elevatorObject = new GameObject($"Elevator_{elevatorIndex}", typeof(RectTransform), typeof(ElevatorObstacle));
            elevatorObject.transform.SetParent(table.transform, false);
            ElevatorObstacle elevatorObstacle = elevatorObject.GetComponent<ElevatorObstacle>();

            if (elevatorObstacle.TryInitialize(tableManager, table, elevatorDoorSprite, elevatorData, elevatorIndex))
            {
                elevatorObstacles.Add(elevatorObstacle);
            }
            else
            {
                Debug.LogError($"TableObjectManager: elevator {elevatorIndex} has invalid configuration and was skipped.", this);
                Destroy(elevatorObject);
            }
        }
    }

    private void CreateWallsForEmptyCells(Dictionary<Vector2Int, TableObject> objectsByCell)
    {
        for (int row = 0; row < table.Rows; row++)
        {
            for (int column = 0; column < table.Columns; column++)
            {
                Vector2Int cell = new Vector2Int(column, row);

                if (objectsByCell.ContainsKey(cell))
                {
                    continue;
                }

                GameObject wallObject = Instantiate(wallPrefab, table.transform, false);
                wallObject.name = $"Wall_{column}_{row}";
                wallObject.transform.SetAsFirstSibling();
                WallObstacle wallObstacle = wallObject.GetComponent<WallObstacle>();

                wallObstacle.SetObjectState(ObjectState.Wall);
                objectsByCell.Add(cell, wallObstacle);
                ConfigureRect(wallObject.GetComponent<RectTransform>(), table.CellSize, table.GetCellCenter(column, row));
            }
        }

        WallTextureContinuity.ApplyWallConnections(table, objectsByCell, wallConnectionOverlap);
    }

    private CarInteraction CreateAndRegisterCar(LevelCarData carData, Sprite sprite, Dictionary<Vector2Int, TableObject> objectsByCell, Dictionary<CarInteraction, Vector2Int> originalCellsByCar, Action<CarInteraction> removalHandler)
    {
        GameObject carObject = Instantiate(carPrefab, table.transform, false);
        carObject.name = $"Car_{carData.id}";
        RectTransform carRect = carObject.GetComponent<RectTransform>();
        Image image = carObject.GetComponentInChildren<Image>(true);
        CarInteraction car = carObject.GetComponent<CarInteraction>();
        Vector2Int cell = new Vector2Int(carData.x, carData.y);

        car.SetCarType(carData.type);
        car.SetObjectState(ObjectState.Car);
        car.RemovalRequested += removalHandler;
        objectsByCell.Add(cell, car);
        originalCellsByCar.Add(car, cell);

        ConfigureRect(carRect, table.CellSize, table.GetCellCenter(carData.x, carData.y));
        carRect.localScale = Vector3.one * carScale;
        image.sprite = sprite;
        image.preserveAspect = false;
        image.raycastTarget = true;
        car.SetMystery(carData.mystery);
        return car;
    }

    private Dictionary<int, CarSpriteConfig> CreateConfigLookup()
    {
        var lookup = new Dictionary<int, CarSpriteConfig>();

        foreach (CarSpriteConfig config in CarSpriteReader.Read(carSpriteConfig.text))
        {
            lookup[config.type] = config;
        }

        return lookup;
    }

    private Dictionary<string, Sprite> CreateSpriteLookup()
    {
        var lookup = new Dictionary<string, Sprite>();

        foreach (Sprite sprite in carSprites)
        {
            if (sprite != null)
            {
                lookup[sprite.name] = sprite;
            }
        }

        return lookup;
    }

    private bool TryGetCarSprite(int carType, Dictionary<int, CarSpriteConfig> configsByType, Dictionary<string, Sprite> spritesByName, out Sprite sprite)
    {
        sprite = null;

        if (!configsByType.TryGetValue(carType, out CarSpriteConfig config))
        {
            Debug.LogError($"TableObjectManager: no CarSpriteConfig exists for car type {carType}.", this);
            return false;
        }

        foreach (KeyValuePair<string, Sprite> entry in spritesByName)
        {
            if (entry.Key.StartsWith(config.spriteName + "_", StringComparison.Ordinal))
            {
                sprite = entry.Value;
            }
        }

        if (sprite != null)
        {
            return true;
        }

        Debug.LogError($"TableObjectManager: no sprite was assigned for '{config.spriteName}'.", this);
        return false;
    }

    private static void ConfigureRect(RectTransform rect, Vector2 size, Vector2 position)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }
}
