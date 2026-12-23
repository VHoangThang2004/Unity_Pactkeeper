using UnityEngine;
using UnityEngine.EventSystems;

public class PrepDragItem : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
{
    private FormationPrepManager manager;
    private OwnedUnitDto unit;
    private GameObject dragVisual;

    public void Init(FormationPrepManager manager, OwnedUnitDto unit)
    {
        this.manager = manager;
        this.unit = unit;
    }

    // A drag never counts as a click
    public void OnPointerClick(PointerEventData e)
    {
        if (e.button == PointerEventData.InputButton.Left) manager.OpenUnit(unit.ownedUnitId);
    }

    // Drag shows the unit itself at map size (not the whole card), standing just above the pointer
    public void OnBeginDrag(PointerEventData e)
    {
        dragVisual = manager.CreateDragGhost(unit.unitDefinitionUId, e.position);
    }

    public void OnDrag(PointerEventData e)
    {
        manager.MoveDragGhost(dragVisual, e.position);
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (dragVisual != null) Destroy(dragVisual);
        dragVisual = null;
        manager.DropUnit(unit, e.position);
    }
}
