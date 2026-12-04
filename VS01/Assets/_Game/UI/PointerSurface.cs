using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Vs01
{
    internal sealed class PointerSurface : MonoBehaviour, IPointerDownHandler, IDragHandler,
        IPointerUpHandler, IInitializePotentialDragHandler
    {
        private int? pointer;
        public bool IsPressed => pointer.HasValue;
        public Action<PointerEventData> Pressed, Dragged, Released;

        public void OnInitializePotentialDrag(PointerEventData data) => data.useDragThreshold = false;

        public void OnPointerDown(PointerEventData data)
        {
            if (pointer.HasValue || data.button != PointerEventData.InputButton.Left) return;
            pointer = data.pointerId;
            Pressed?.Invoke(data);
        }

        public void OnDrag(PointerEventData data)
        {
            if (pointer == data.pointerId) Dragged?.Invoke(data);
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (pointer != data.pointerId) return;
            pointer = null;
            Released?.Invoke(data);
        }

        public void Cancel() => pointer = null;
        private void OnDisable() => Cancel();
    }
}
