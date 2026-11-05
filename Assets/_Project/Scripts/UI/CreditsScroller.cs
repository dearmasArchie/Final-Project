using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SignalLost
{
    /// <summary>
    /// Scrolls the Credits list with the mouse wheel and the keyboard (Up/Down, PageUp/PageDown, Home/End) wherever the pointer is,
    /// and starts at the top each time the screen opens. The ScrollRect's own wheel handling only works while the pointer is over a
    /// clickable graphic inside it, which the credits text is not, so the wheel is read directly here. Dragging still works.
    /// </summary>
    [RequireComponent(typeof(ScrollRect))]
    public class CreditsScroller : MonoBehaviour
    {
        [SerializeField, Tooltip("Pixels scrolled per wheel notch")] float wheelPixels = 90f;
        [SerializeField, Tooltip("Pixels per second while an arrow key is held")] float keyPixelsPerSecond = 420f;
        [SerializeField, Tooltip("Pixels per Page Up / Page Down press")] float pagePixels = 380f;

        ScrollRect scroll;

        void Awake()
        {
            scroll = GetComponent<ScrollRect>();
            scroll.scrollSensitivity = 0f;     // the wheel is handled below, so it does not scroll twice when the pointer is over the list
        }

        void OnEnable()
        {
            if (scroll == null) scroll = GetComponent<ScrollRect>();
            Canvas.ForceUpdateCanvases();
            if (scroll.content != null) scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, 0f);
            scroll.velocity = Vector2.zero;
        }

        void Update()
        {
            var content = scroll.content;
            if (content == null) return;

            float delta = 0f;                          // positive moves down the list
            var mouse = Mouse.current;
            if (mouse != null) delta -= mouse.scroll.ReadValue().y / 120f * wheelPixels;

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.downArrowKey.isPressed) delta += keyPixelsPerSecond * Time.unscaledDeltaTime;
                if (keyboard.upArrowKey.isPressed) delta -= keyPixelsPerSecond * Time.unscaledDeltaTime;
                if (keyboard.pageDownKey.wasPressedThisFrame) delta += pagePixels;
                if (keyboard.pageUpKey.wasPressedThisFrame) delta -= pagePixels;
                if (keyboard.homeKey.wasPressedThisFrame) delta -= 100000f;
                if (keyboard.endKey.wasPressedThisFrame) delta += 100000f;
            }
            if (Mathf.Approximately(delta, 0f)) return;

            float max = Mathf.Max(0f, content.rect.height - scroll.viewport.rect.height);
            float y = Mathf.Clamp(content.anchoredPosition.y + delta, 0f, max);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, y);
            scroll.velocity = Vector2.zero;
        }
    }
}
