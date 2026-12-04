using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>Draws the two wheel tracks along a rounded version of the car's route.</summary>
public sealed class TireMarksTrail
{
    private const float Lifetime = 0.25f;
    private const float PointSpacing = 5f;
    private const float TurnAngleStep = 5f;
    private const float TurnRadiusInCarWidths = 0.65f;
    private const float WheelOffsetInCarWidths = 0.27f;

    private readonly RectTransform prefab;
    private readonly RectTransform canvasRect;
    private readonly RectTransform marksParent;
    private readonly RectTransform carVisual;
    private readonly float wheelOffset;
    private readonly List<PathPoint> path = new List<PathPoint>();
    private Vector3 previousPosition;
    private float travelledDistance;
    private int nextPoint = 1;

    private struct PathPoint
    {
        public Vector3 Position;
        public Vector3 Direction;
        public float Distance;

        public PathPoint(Vector3 position, Vector3 direction, float distance)
        {
            Position = position;
            Direction = direction;
            Distance = distance;
        }
    }

    public TireMarksTrail(RectTransform prefab, RectTransform canvasRect, RectTransform tableRect, RectTransform carVisual, IReadOnlyList<Vector3> waypoints, float carWidth)
    {
        this.prefab = prefab;
        this.canvasRect = canvasRect;
        this.carVisual = carVisual;
        marksParent = tableRect;
        wheelOffset = carWidth * WheelOffsetInCarWidths;
        previousPosition = waypoints[0];
        BuildPath(waypoints, carWidth);
    }

    public void Sample(Vector3 currentPosition)
    {
        if (prefab == null || canvasRect == null || carVisual == null)
        {
            return;
        }

        travelledDistance += Vector3.Distance(previousPosition, currentPosition);
        previousPosition = currentPosition;

        while (nextPoint < path.Count && path[nextPoint].Distance <= travelledDistance + 0.01f)
        {
            DrawPair(path[nextPoint - 1], path[nextPoint]);
            nextPoint++;
        }
    }

    private void BuildPath(IReadOnlyList<Vector3> waypoints, float carWidth)
    {
        int count = waypoints.Count;
        var radii = new float[count];

        for (int i = 1; i < count - 1; i++)
        {
            Vector3 incoming = waypoints[i] - waypoints[i - 1];
            Vector3 outgoing = waypoints[i + 1] - waypoints[i];
            float incomingLength = incoming.magnitude;
            float outgoingLength = outgoing.magnitude;

            if (incomingLength < 0.01f || outgoingLength < 0.01f)
            {
                continue;
            }

            float turn = Vector3.Angle(incoming, outgoing);

            if (Mathf.Abs(turn - 90f) < 1f)
            {
                radii[i] = Mathf.Min(carWidth * TurnRadiusInCarWidths, incomingLength * 0.45f, outgoingLength * 0.45f);
            }
        }

        float routeDistance = 0f;

        for (int i = 0; i < count - 1; i++)
        {
            Vector3 segment = waypoints[i + 1] - waypoints[i];
            float length = segment.magnitude;

            if (length < 0.01f)
            {
                continue;
            }

            Vector3 direction = segment / length;

            float straightStart = radii[i];
            float straightEnd = length - radii[i + 1];
            float straightLength = straightEnd - straightStart;

            int straightSteps = Mathf.Max(1, Mathf.CeilToInt(straightLength / PointSpacing));

            for (int step = 0; step <= straightSteps; step++)
            {
                float distance = Mathf.Lerp(straightStart, straightEnd, (float)step / straightSteps);
                AddPoint(waypoints[i] + direction * distance, direction, routeDistance + distance);
            }

            routeDistance += length;
            float radius = radii[i + 1];

            if (radius <= 0f)
            {
                continue;
            }

            Vector3 nextDirection = (waypoints[i + 2] - waypoints[i + 1]).normalized;
            Vector3 entry = waypoints[i + 1] - direction * radius;
            Vector3 center = entry + nextDirection * radius;

            float signedAngle = Mathf.Atan2(Vector3.Cross(direction, nextDirection).z, Vector3.Dot(direction, nextDirection)) * Mathf.Rad2Deg;
            int turnSteps = Mathf.CeilToInt(Mathf.Abs(signedAngle) / TurnAngleStep);

            for (int step = 1; step <= turnSteps; step++)
            {
                float t = (float) step / turnSteps;

                Quaternion rotation = Quaternion.Euler(0f, 0f, signedAngle * t);
                Vector3 position = center + rotation * (-nextDirection * radius);
                
                AddPoint(position, rotation * direction, routeDistance - radius + 2f * radius * t);
            }
        }
    }

    private void AddPoint(Vector3 position, Vector3 direction, float distance)
    {
        if (path.Count > 0 && Vector3.Distance(path[path.Count - 1].Position, position) < 0.01f)
        {
            return;
        }

        path.Add(new PathPoint(position, direction, distance));
    }

    private void DrawPair(PathPoint start, PathPoint end)
    {
        RectTransform mark = Object.Instantiate(prefab, marksParent, false);

        mark.anchorMin = new Vector2(0.5f, 0.5f);
        mark.anchorMax = new Vector2(0.5f, 0.5f);
        mark.pivot = new Vector2(0.5f, 0.5f);

        mark.localScale = new Vector3(canvasRect.lossyScale.x / marksParent.lossyScale.x, canvasRect.lossyScale.y / marksParent.lossyScale.y, 1f);
        
        mark.position = (start.Position + end.Position) * 0.5f;
        
        mark.rotation = Quaternion.identity;
        
        int marksIndex = 0;

        for (int index = 0; index < marksParent.childCount; index++)
        {
            if (marksParent.GetChild(index).GetComponent<ElevatorObstacle>() != null)
            {
                marksIndex = index + 1;
            }
        }

        mark.SetSiblingIndex(marksIndex);

        Vector3 startNormal = new Vector3(-start.Direction.y, start.Direction.x);
        Vector3 endNormal = new Vector3(-end.Direction.y, end.Direction.x);
        float straightOverlap = Vector3.Dot(start.Direction, end.Direction) > 0.999f ? PointSpacing : 0f;
        
        DrawWheel(mark.GetChild(0) as RectTransform, start.Position + startNormal * wheelOffset, end.Position + endNormal * wheelOffset, straightOverlap);
        DrawWheel(mark.GetChild(1) as RectTransform, start.Position - startNormal * wheelOffset, end.Position - endNormal * wheelOffset, straightOverlap);

        CanvasGroup group = mark.gameObject.AddComponent<CanvasGroup>();

        _ = group.DOFade(0f, Lifetime)
            .SetEase(Ease.Linear)
            .SetLink(mark.gameObject, LinkBehaviour.KillOnDestroy)
            .OnComplete(() =>
            {
                if (mark != null)
                {
                    Object.Destroy(mark.gameObject);
                }
            });
    }

    private void DrawWheel(RectTransform wheel, Vector3 start, Vector3 end, float overlap)
    {
        Vector3 delta = end - start;

        wheel.anchorMin = new Vector2(0.5f, 0.5f);
        wheel.anchorMax = new Vector2(0.5f, 0.5f);
        wheel.pivot = new Vector2(0.5f, 0.5f);

        wheel.sizeDelta = new Vector2(wheel.rect.width, (delta.magnitude + overlap) / Mathf.Abs(canvasRect.lossyScale.y) + 0.5f);
        
        wheel.position = (start + end) * 0.5f;
        
        wheel.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90f);
    }
}
