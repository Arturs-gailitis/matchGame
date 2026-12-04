using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Handles clicking a car while it is removable.
/// </summary>
[DisallowMultipleComponent]
public sealed class CarInteraction : TableObject
{
    [SerializeField] private CarState state = CarState.Blocked;
    [SerializeField] private int carType = -1;
    [SerializeField] private Button button;
    [SerializeField] private RectTransform visualTransform;
    [SerializeField] private RectTransform tireMarksPrefab;

    private MysteryObstacle mysteryObstacle;

    public CarState State => state;
    public int CarType => carType;
    public RectTransform VisualTransform => visualTransform;
    public RectTransform TireMarksPrefab => tireMarksPrefab;
    public event Action<CarInteraction> RemovalRequested;
    public event Action<CarInteraction> WaitingSelectionRequested;
    public event Action<CarInteraction> ExtraStorageSelectionRequested;

    private void Awake()
    {
        button.onClick.AddListener(HandleClick);
        mysteryObstacle = GetComponent<MysteryObstacle>();

        if (mysteryObstacle != null)
        {
            mysteryObstacle.Initialize(GetComponentInChildren<Image>(true), state);
        }
    }

    private void OnDestroy()
    {
        button.onClick.RemoveListener(HandleClick);
    }

    public void SetState(CarState newState)
    {
        SetState(newState, true);
    }

    public void SetState(CarState newState, bool animateMysteryTransition)
    {
        state = newState;

        // Blocked shows the silhouette, every other state shows the real sprite.
        mysteryObstacle?.SetCarState(state, animateMysteryTransition);
    }

    public void SetCarType(int type)
    {
        carType = type;
    }

    public void SetMystery(bool enabled)
    {
        if (enabled && mysteryObstacle == null)
        {
            mysteryObstacle = gameObject.AddComponent<MysteryObstacle>();
            mysteryObstacle.Initialize(GetComponentInChildren<Image>(true), state);
        }

        mysteryObstacle?.SetMysteryEnabled(enabled, state);
    }

    private void HandleClick()
    {
        if (state == CarState.Waiting)
        {
            WaitingSelectionRequested?.Invoke(this);
            return;
        }

        if (state == CarState.ExtraStorage)
        {
            ExtraStorageSelectionRequested?.Invoke(this);
            return;
        }

        if (state != CarState.Removable)
        {
            return;
        }

        RemovalRequested?.Invoke(this);
    }
}
