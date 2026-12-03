using System.Collections.Generic;

/// <summary>
/// Tracks pipe keys, hidden cars, and cars waiting for their reveal animation.
/// </summary>
public sealed class TablePipeLockRegistry
{
    private readonly Dictionary<CarInteraction, int> lockCounts = new Dictionary<CarInteraction, int>();
    private readonly Dictionary<CarInteraction, int> activeKeyCounts = new Dictionary<CarInteraction, int>();
    private readonly HashSet<CarInteraction> revealLockedCars = new HashSet<CarInteraction>();

    public bool IsLocked(CarInteraction car)
    {
        return car != null && ((lockCounts.TryGetValue(car, out int count) && count > 0) || revealLockedCars.Contains(car));
    }

    public bool IsActiveKey(CarInteraction car)
    {
        return car != null && activeKeyCounts.TryGetValue(car, out int count) && count > 0;
    }

    public void Register(CarInteraction keyCar, IReadOnlyList<CarInteraction> blockedCars)
    {
        ChangeCount(activeKeyCounts, keyCar, 1);

        foreach (CarInteraction car in blockedCars)
        {
            ChangeCount(lockCounts, car, 1);
            car.SetState(CarState.Blocked);
            car.gameObject.SetActive(false);
        }
    }

    public List<CarInteraction> Unlock(CarInteraction keyCar, IReadOnlyList<CarInteraction> blockedCars)
    {
        var revealedCars = new List<CarInteraction>();
        ChangeCount(activeKeyCounts, keyCar, -1);

        foreach (CarInteraction car in blockedCars)
        {
            ChangeCount(lockCounts, car, -1);

            if (car != null && !IsLocked(car))
            {
                car.gameObject.SetActive(true);
                revealLockedCars.Add(car);
                revealedCars.Add(car);
            }
        }

        return revealedCars;
    }

    public void CompleteUnlock(IReadOnlyList<CarInteraction> revealedCars)
    {
        foreach (CarInteraction car in revealedCars)
        {
            revealLockedCars.Remove(car);
        }
    }

    public void Clear()
    {
        lockCounts.Clear();
        activeKeyCounts.Clear();
        revealLockedCars.Clear();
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
}
