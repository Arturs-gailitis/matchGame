using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

/// <summary>
/// Draws one continuous elevator sprite only inside its configured cells.
/// A single Graphic and sprite are used even for multi-row or irregular forms.
/// </summary>
[DisallowMultipleComponent]
public sealed class ElevatorObstacleGraphic : Image
{
    private const float FrameThickness = 0.09f;
    private static readonly Color ShaftColor = new Color(0.015f, 0.02f, 0.035f, 1f);

    private readonly List<Vector2Int> localCells = new List<Vector2Int>();

    private int columnCount = 1;
    private int rowCount = 1;
    private float openProgress;

    public float OpenProgress => openProgress;

    public void Configure(Sprite sourceSprite, IReadOnlyList<Vector2Int> occupiedCells, int minimumColumn, int minimumRow, int columns, int rows)
    {
        sprite = sourceSprite;
        type = Type.Simple;
        preserveAspect = false;
        columnCount = Mathf.Max(1, columns);
        rowCount = Mathf.Max(1, rows);
        localCells.Clear();

        foreach (Vector2Int cell in occupiedCells)
        {
            localCells.Add(new Vector2Int(cell.x - minimumColumn, cell.y - minimumRow));
        }

        raycastTarget = false;
        SetAllDirty();
    }

    public void SetOpenProgress(float progress)
    {
        openProgress = Mathf.Clamp01(progress);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vertexHelper)
    {
        vertexHelper.Clear();

        if (sprite == null || localCells.Count == 0)
        {
            return;
        }

        Rect drawingRect = rectTransform.rect;
        Vector4 spriteUv = DataUtility.GetOuterUV(sprite);
        float cellWidth = drawingRect.width / columnCount;
        float cellHeight = drawingRect.height / rowCount;
        float uvWidth = spriteUv.z - spriteUv.x;
        float uvHeight = spriteUv.w - spriteUv.y;
        float center = drawingRect.center.x;
        Rect innerRect = Rect.MinMaxRect(
            drawingRect.xMin + drawingRect.width * FrameThickness,
            drawingRect.yMin + drawingRect.height * FrameThickness,
            drawingRect.xMax - drawingRect.width * FrameThickness,
            drawingRect.yMax - drawingRect.height * FrameThickness);
        float openingOffset = innerRect.width * 0.5f * openProgress;

        // The dark shaft is always behind the panels and is gradually exposed
        // as the two doors slide into their side frames.
        foreach (Vector2Int cell in localCells)
        {
            Rect cellRect = GetCellRect(drawingRect, cell, cellWidth, cellHeight);
            Rect cellUv = GetCellUv(spriteUv, cell, uvWidth, uvHeight);
            AddStaticIntersection(vertexHelper, cellRect, cellUv, innerRect, ShaftColor);
        }

        // Draw the moving door panels first. Their geometry is clipped to the
        // inner opening, so neither half can enter adjacent table cells.
        foreach (Vector2Int cell in localCells)
        {
            Rect cellRect = GetCellRect(drawingRect, cell, cellWidth, cellHeight);
            Rect cellUv = GetCellUv(spriteUv, cell, uvWidth, uvHeight);
            Rect doorSection = Intersect(cellRect, innerRect);

            if (doorSection.width <= 0f || doorSection.height <= 0f)
            {
                continue;
            }

            if (doorSection.xMin < center)
            {
                Rect leftDoor = Rect.MinMaxRect(doorSection.xMin, doorSection.yMin, Mathf.Min(doorSection.xMax, center), doorSection.yMax);
                AddMovingSection(vertexHelper, cellRect, cellUv, leftDoor, -openingOffset, innerRect);
            }

            if (doorSection.xMax > center)
            {
                Rect rightDoor = Rect.MinMaxRect(Mathf.Max(doorSection.xMin, center), doorSection.yMin, doorSection.xMax, doorSection.yMax);
                AddMovingSection(vertexHelper, cellRect, cellUv, rightDoor, openingOffset, innerRect);
            }
        }

        // Redraw the four outer frame strips without any offset. The frame
        // therefore stays fixed while both door panels disappear beneath it.
        Rect bottomFrame = Rect.MinMaxRect(drawingRect.xMin, drawingRect.yMin, drawingRect.xMax, innerRect.yMin);
        Rect topFrame = Rect.MinMaxRect(drawingRect.xMin, innerRect.yMax, drawingRect.xMax, drawingRect.yMax);
        Rect leftFrame = Rect.MinMaxRect(drawingRect.xMin, innerRect.yMin, innerRect.xMin, innerRect.yMax);
        Rect rightFrame = Rect.MinMaxRect(innerRect.xMax, innerRect.yMin, drawingRect.xMax, innerRect.yMax);

        foreach (Vector2Int cell in localCells)
        {
            Rect cellRect = GetCellRect(drawingRect, cell, cellWidth, cellHeight);
            Rect cellUv = GetCellUv(spriteUv, cell, uvWidth, uvHeight);
            AddStaticIntersection(vertexHelper, cellRect, cellUv, bottomFrame, color);
            AddStaticIntersection(vertexHelper, cellRect, cellUv, topFrame, color);
            AddStaticIntersection(vertexHelper, cellRect, cellUv, leftFrame, color);
            AddStaticIntersection(vertexHelper, cellRect, cellUv, rightFrame, color);
        }
    }

    private Rect GetCellRect(Rect drawingRect, Vector2Int cell, float cellWidth, float cellHeight)
    {
        float left = drawingRect.xMin + cell.x * cellWidth;
        float bottom = drawingRect.yMin + cell.y * cellHeight;
        return new Rect(left, bottom, cellWidth, cellHeight);
    }

    private Rect GetCellUv(Vector4 spriteUv, Vector2Int cell, float uvWidth, float uvHeight)
    {
        float left = spriteUv.x + (float)cell.x / columnCount * uvWidth;
        float bottom = spriteUv.y + (float)cell.y / rowCount * uvHeight;
        return new Rect(left, bottom, uvWidth / columnCount, uvHeight / rowCount);
    }

    private void AddMovingSection(VertexHelper vertexHelper, Rect cellRect, Rect cellUv, Rect sourceRect, float offset, Rect clipRect)
    {
        float movedLeft = sourceRect.xMin + offset;
        float movedRight = sourceRect.xMax + offset;
        float visibleLeft = Mathf.Max(movedLeft, clipRect.xMin);
        float visibleRight = Mathf.Min(movedRight, clipRect.xMax);

        if (visibleRight <= visibleLeft)
        {
            return;
        }

        float sourceLeft = visibleLeft - offset;
        float sourceRight = visibleRight - offset;
        float uvLeft = Remap(sourceLeft, cellRect.xMin, cellRect.xMax, cellUv.xMin, cellUv.xMax);
        float uvRight = Remap(sourceRight, cellRect.xMin, cellRect.xMax, cellUv.xMin, cellUv.xMax);
        float uvBottom = Remap(sourceRect.yMin, cellRect.yMin, cellRect.yMax, cellUv.yMin, cellUv.yMax);
        float uvTop = Remap(sourceRect.yMax, cellRect.yMin, cellRect.yMax, cellUv.yMin, cellUv.yMax);
        AddSection(vertexHelper, visibleLeft, visibleRight, sourceRect.yMin, sourceRect.yMax, uvLeft, uvRight, uvBottom, uvTop);
    }

    private void AddStaticIntersection(VertexHelper vertexHelper, Rect cellRect, Rect cellUv, Rect targetRect, Color sectionColor)
    {
        Rect visibleRect = Intersect(cellRect, targetRect);

        if (visibleRect.width <= 0f || visibleRect.height <= 0f)
        {
            return;
        }

        float uvLeft = Remap(visibleRect.xMin, cellRect.xMin, cellRect.xMax, cellUv.xMin, cellUv.xMax);
        float uvRight = Remap(visibleRect.xMax, cellRect.xMin, cellRect.xMax, cellUv.xMin, cellUv.xMax);
        float uvBottom = Remap(visibleRect.yMin, cellRect.yMin, cellRect.yMax, cellUv.yMin, cellUv.yMax);
        float uvTop = Remap(visibleRect.yMax, cellRect.yMin, cellRect.yMax, cellUv.yMin, cellUv.yMax);
        AddSection(vertexHelper, visibleRect.xMin, visibleRect.xMax, visibleRect.yMin, visibleRect.yMax, uvLeft, uvRight, uvBottom, uvTop, sectionColor);
    }

    private static Rect Intersect(Rect first, Rect second)
    {
        float left = Mathf.Max(first.xMin, second.xMin);
        float right = Mathf.Min(first.xMax, second.xMax);
        float bottom = Mathf.Max(first.yMin, second.yMin);
        float top = Mathf.Min(first.yMax, second.yMax);
        return right > left && top > bottom ? Rect.MinMaxRect(left, bottom, right, top) : default;
    }

    private static float Remap(float value, float inputMin, float inputMax, float outputMin, float outputMax)
    {
        return Mathf.Lerp(outputMin, outputMax, Mathf.InverseLerp(inputMin, inputMax, value));
    }

    private void AddSection(VertexHelper vertexHelper, float left, float right, float bottom, float top, float uvLeft, float uvRight, float uvBottom, float uvTop)
    {
        AddSection(vertexHelper, left, right, bottom, top, uvLeft, uvRight, uvBottom, uvTop, color);
    }

    private static void AddSection(VertexHelper vertexHelper, float left, float right, float bottom, float top, float uvLeft, float uvRight, float uvBottom, float uvTop, Color sectionColor)
    {
        int firstVertex = vertexHelper.currentVertCount;
        vertexHelper.AddVert(new Vector3(left, bottom), sectionColor, new Vector2(uvLeft, uvBottom));
        vertexHelper.AddVert(new Vector3(left, top), sectionColor, new Vector2(uvLeft, uvTop));
        vertexHelper.AddVert(new Vector3(right, top), sectionColor, new Vector2(uvRight, uvTop));
        vertexHelper.AddVert(new Vector3(right, bottom), sectionColor, new Vector2(uvRight, uvBottom));
        vertexHelper.AddTriangle(firstVertex, firstVertex + 1, firstVertex + 2);
        vertexHelper.AddTriangle(firstVertex + 2, firstVertex + 3, firstVertex);
    }
}
