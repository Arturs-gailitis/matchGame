using System;

/// <summary>
/// A car placement entry from a level JSON file.
/// </summary>
[Serializable]
public sealed class LevelCarData
{
    public int id;
    public int x;
    public int y;
    public int type;
    public bool mystery;
}

/// <summary>
/// A table position used by level obstacles.
/// </summary>
[Serializable]
public sealed class LevelPositionData
{
    public int x;
    public int y;
}

/// <summary>
/// A pipe that hides its blocked cars until the key car is selected.
/// </summary>
[Serializable]
public sealed class LevelPipeData
{
    public string color;
    public LevelPositionData[] blockedPositions;
    public LevelPositionData keyPosition;
}

/// <summary>
/// A garage occupying one table cell and the car types stored inside it.
/// </summary>
[Serializable]
public sealed class LevelGarageData
{
    public LevelPositionData position;
    public int[] cars;
}

/// <summary>
/// A connected group of cells that receives replacement cars after its
/// original cars have all been removed.
/// </summary>
[Serializable]
public sealed class LevelElevatorData
{
    public LevelPositionData[] positions;
    public int[] cars;
}

/// <summary>
/// Level layout data loaded from a level JSON file.
/// </summary>
[Serializable]
public sealed class LevelData
{
    public int level;
    public int columns;
    public int rows;
    public LevelCarData[] cars;
    public LevelGarageData[] garages;
    public LevelPipeData[] pipes;
    public LevelElevatorData[] elevators;
}
