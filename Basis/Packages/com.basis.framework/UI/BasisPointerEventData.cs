using UnityEngine;
using UnityEngine.EventSystems;

namespace Basis.Scripts.UI
{
public class BasisPointerEventData : PointerEventData
{
    public bool WasLastDown = false;
    public Transform DragPlaneTransform;
    public Camera DragEventCamera;
    public GameObject HapticHoverTarget;
    /// <summary>The press rests on its point, and <see cref="SteadyDragging"/> says when it has become a drag.</summary>
    public bool SteadyHolding;
    public bool SteadyDragging;
    public BasisPointerEventData(EventSystem eventSystem) : base(eventSystem)
    {
    }
}
}