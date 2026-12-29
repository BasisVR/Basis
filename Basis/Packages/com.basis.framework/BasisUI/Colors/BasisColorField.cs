using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// A field or strip a pointer is dragged over, with a mark where it stands. It keeps following a pointer that has slipped off
    /// its edge. With the keyboard or a stick the arrows move the mark, and leave the field at its end.
    /// </summary>
    public sealed class BasisColorField : Selectable, IInitializePotentialDragHandler, IDragHandler
    {
        private const float Step = 0.02f;

        /// <summary>From the lower left corner, 0 to 1 each way. A strip only uses the height.</summary>
        public Vector2 Position { get; private set; }
        public bool IsStrip { get; set; }
        public RectTransform Mark { get; set; }

        public Action Pressed, Moved, Released;

        private bool _held;

        public void Show(Vector2 position)
        {
            Position = new Vector2(Mathf.Clamp01(position.x), Mathf.Clamp01(position.y));
            if (Mark != null)
            {
                Mark.anchorMin = Mark.anchorMax = new Vector2(IsStrip ? 0.5f : Position.x, Position.y);
                Mark.anchoredPosition = Vector2.zero;
            }
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public override void OnPointerDown(PointerEventData eventData)
        {
            base.OnPointerDown(eventData);
            if (eventData.button != PointerEventData.InputButton.Left || !IsInteractable())
            {
                return;
            }
            _held = true;
            Pressed?.Invoke();
            Follow(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_held)
            {
                Follow(eventData);
            }
        }

        public override void OnPointerUp(PointerEventData eventData)
        {
            base.OnPointerUp(eventData);
            LetGo();
        }

        protected override void OnDisable()
        {
            LetGo();
            base.OnDisable();
        }

        private void LetGo()
        {
            if (_held)
            {
                _held = false;
                Released?.Invoke();
            }
        }

        private void Follow(PointerEventData eventData)
        {
            RectTransform rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out Vector2 point))
            {
                return;
            }
            Rect area = rect.rect;
            Vector2 position = new Vector2((point.x - area.xMin) / area.width, (point.y - area.yMin) / area.height);
            Show(IsStrip ? new Vector2(0.5f, position.y) : position);
            Moved?.Invoke();
        }

        public override void OnMove(AxisEventData eventData)
        {
            Vector2 step = Vector2.zero;
            switch (eventData.moveDir)
            {
                case MoveDirection.Left: step.x = IsStrip ? 0f : -Step; break;
                case MoveDirection.Right: step.x = IsStrip ? 0f : Step; break;
                case MoveDirection.Up: step.y = Step; break;
                case MoveDirection.Down: step.y = -Step; break;
            }
            Vector2 before = Position;
            if (step != Vector2.zero && IsInteractable())
            {
                Show(before + step);
            }
            if (Position == before)
            {
                base.OnMove(eventData);
                return;
            }
            Pressed?.Invoke();
            Moved?.Invoke();
            Released?.Invoke();
        }
    }
}
