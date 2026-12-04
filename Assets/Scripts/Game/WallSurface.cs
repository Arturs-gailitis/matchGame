using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Draws the sidewalk islands over the wall cells already registered by the level.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Table))]
public sealed class WallSurface : MaskableGraphic
{
    // The mask has an empty one-cell border so wall shadows can extend past the table.
    private static readonly Vector2Int[] Sides =
    {
        Vector2Int.left, Vector2Int.right, Vector2Int.down, Vector2Int.up
    };

    private static readonly Vector2Int[] Corners =
    {
        new Vector2Int(-1, -1), new Vector2Int(1, -1),
        new Vector2Int(-1, 1), new Vector2Int(1, 1)
    };

    private Texture2D wallMask;
    private Color32[] pixels;
    private bool hasWalls;

    public override Texture mainTexture => wallMask != null ? wallMask : Texture2D.blackTexture;

    public void Show(Table table, IReadOnlyDictionary<Vector2Int, TableObject> objectsByCell)
    {
        int width = table.Columns + 2;
        int height = table.Rows + 2;

        if (wallMask == null || wallMask.width != width || wallMask.height != height)
        {
            Destroy(wallMask);
            wallMask = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                name = "Wall cell mask",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            pixels = new Color32[width * height];
        }

        hasWalls = false;
        for (int y = -1; y <= table.Rows; y++)
        {
            for (int x = -1; x <= table.Columns; x++)
            {
                var cell = new Vector2Int(x, y);
                bool occupied = IsWall(objectsByCell, cell);
                hasWalls |= occupied;
                pixels[(y + 1) * width + x + 1] = new Color32(
                    occupied ? (byte)255 : (byte)0,
                    EncodeNeighbors(objectsByCell, cell, Sides),
                    EncodeNeighbors(objectsByCell, cell, Corners),
                    255);
            }
        }

        wallMask.SetPixels32(pixels);
        wallMask.Apply(false);
        SetAllDirty();
    }

    public void Clear()
    {
        hasWalls = false;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (!hasWalls || wallMask == null)
        {
            return;
        }

        Rect bounds = rectTransform.rect;
        var cell = new Vector2(bounds.width / (wallMask.width - 2), bounds.height / (wallMask.height - 2));
        Vector2 min = bounds.min - cell;
        Vector2 max = bounds.max + cell;
        mesh.AddVert(min, color, Vector2.zero);
        mesh.AddVert(new Vector2(min.x, max.y), color, Vector2.up);
        mesh.AddVert(max, color, Vector2.one);
        mesh.AddVert(new Vector2(max.x, min.y), color, Vector2.right);
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(2, 3, 0);
    }

    protected override void OnDestroy()
    {
        Destroy(wallMask);
        base.OnDestroy();
    }

    private static byte EncodeNeighbors(IReadOnlyDictionary<Vector2Int, TableObject> objectsByCell,
        Vector2Int cell, Vector2Int[] offsets)
    {
        int bits = 0;
        for (int index = 0; index < offsets.Length; index++)
        {
            if (IsWall(objectsByCell, cell + offsets[index]))
            {
                bits |= 1 << index;
            }
        }
        return (byte)bits;
    }

    private static bool IsWall(IReadOnlyDictionary<Vector2Int, TableObject> objectsByCell, Vector2Int cell)
    {
        return objectsByCell.TryGetValue(cell, out TableObject tableObject) &&
               tableObject != null && tableObject.ObjectState == ObjectState.Wall;
    }
}
