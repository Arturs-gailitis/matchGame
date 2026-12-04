using UnityEngine;
using UnityEngine.UI;

/// <summary>Draws the parking tray across the top row of the waiting area's slot grid.</summary>
[RequireComponent(typeof(Table))]
public sealed class WaitingTrayGraphic : Image
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        base.OnPopulateMesh(mesh);

        float rowFraction = 1f / GetComponent<Table>().Rows;
        float top = GetPixelAdjustedRect().yMax;
        var vertex = new UIVertex();
        for (int index = 0; index < mesh.currentVertCount; index++)
        {
            mesh.PopulateUIVertex(ref vertex, index);
            vertex.position.y = Mathf.LerpUnclamped(top, vertex.position.y, rowFraction);
            mesh.SetUIVertex(vertex, index);
        }
    }
}
