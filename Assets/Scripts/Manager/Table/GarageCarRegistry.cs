using System.Collections.Generic;

/// <summary>
/// Remembers which garage produced each runtime car and in which order.
/// </summary>
public sealed class GarageCarRegistry
{
    private readonly Dictionary<CarInteraction, GarageObstacle> originsByCar = new Dictionary<CarInteraction, GarageObstacle>();
    private readonly Dictionary<CarInteraction, int> releaseOrdersByCar = new Dictionary<CarInteraction, int>();
    private int nextReleaseOrder = 1;

    public IEnumerable<KeyValuePair<CarInteraction, GarageObstacle>> Cars => originsByCar;

    public void Register(CarInteraction car, GarageObstacle garage)
    {
        if (car == null || garage == null)
        {
            return;
        }

        originsByCar[car] = garage;
        releaseOrdersByCar[car] = nextReleaseOrder++;
    }

    public bool TryGetOrigin(CarInteraction car, out GarageObstacle garage)
    {
        return originsByCar.TryGetValue(car, out garage);
    }

    public int GetReleaseOrder(CarInteraction car)
    {
        return releaseOrdersByCar[car];
    }

    public bool TryGetReleaseOrder(CarInteraction car, out int order)
    {
        return releaseOrdersByCar.TryGetValue(car, out order);
    }

    public void Remove(CarInteraction car)
    {
        originsByCar.Remove(car);
        releaseOrdersByCar.Remove(car);
    }

    public void Clear()
    {
        originsByCar.Clear();
        releaseOrdersByCar.Clear();
        nextReleaseOrder = 1;
    }
}
