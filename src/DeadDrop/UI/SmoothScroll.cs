using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DeadDrop
{
    // One wheel notch moves about one row, with a short glide.
    internal sealed class SmoothScroll : ScrollRect
    {
        private const float Step = 80f, Speed = 18f, MaxNotches = 5f;
        private bool gliding;
        private float target, last;

        private float Max => Mathf.Max(0f, content.rect.height - viewport.rect.height);

        public override void OnScroll(PointerEventData e)
        {
            if (!IsActive() || content == null) return;
            float move = -Notches(e.scrollDelta.y) * Step;
            if (move == 0f) return;
            float now = content.anchoredPosition.y;
            // Turning the wheel the other way starts from here, not from where the glide would end.
            bool same = gliding && Mathf.Abs(now - last) < 0.5f && (target - now) * move > 0f;
            target = Mathf.Clamp((same ? target : now) + move, 0f, Max);
            last = now;
            gliding = true;
        }

        // Input modules send different amounts for one notch. Touchpads send parts of one.
        private static float Notches(float delta)
        {
            var module = EventSystem.current != null ? EventSystem.current.currentInputModule as InputSystemUIInputModule : null;
            if (module != null && module.scrollDeltaPerTick > 0f) delta /= module.scrollDeltaPerTick;
            if (Mathf.Abs(delta) >= 60f) delta /= 120f; // some Windows settings send 120 per notch
            return Mathf.Clamp(delta, -MaxNotches, MaxNotches);
        }

        public override void StopMovement()
        {
            base.StopMovement();
            gliding = false;
        }

        protected override void OnDisable()
        {
            gliding = false;
            base.OnDisable();
        }

        protected override void LateUpdate()
        {
            if (gliding && content != null)
            {
                Vector2 at = content.anchoredPosition;
                // Something else moved it, like dragging the bar, so leave it there.
                if (Mathf.Abs(at.y - last) > 0.5f) gliding = false;
                else
                {
                    target = Mathf.Min(target, Max);
                    at.y = Mathf.Lerp(at.y, target, 1f - Mathf.Exp(-Speed * Time.unscaledDeltaTime));
                    if (Mathf.Abs(at.y - target) < 0.5f)
                    {
                        at.y = target;
                        gliding = false;
                    }
                    SetContentAnchoredPosition(at);
                    last = at.y;
                }
            }
            base.LateUpdate();
        }
    }
}
