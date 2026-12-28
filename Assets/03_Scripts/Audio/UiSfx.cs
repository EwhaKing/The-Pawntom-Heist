using System.Collections.Generic;
using Hacking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 화면(UI) 소리. 버튼마다 붙이지 않고 한 곳에서 커서 아래의 버튼을 지켜보므로, 새로 만든 화면에도 저절로 소리가 난다.
/// </summary>
[DisallowMultipleComponent]
public sealed class UiSfx : MonoBehaviour
{
    private static readonly string[] BackWords = { "close", "back", "cancel", "exit", "quit", "leave" };

    private readonly List<RaycastResult> _results = new List<RaycastResult>(16);
    private PointerEventData _pointer;
    private EventSystem _pointerOwner;
    private Selectable _hovered;
    private Selectable _pressed;
    private Vector2 _lastCursor;
    private static int _panelFrame = -1; // 화면이 여닫히는 소리를 낸 프레임. 그 단추의 클릭 소리와 겹치지 않게 한다

    private void OnEnable()
    {
        MainbaseControlUI.Opened += HandleOpened;
        MainbaseControlUI.Closed += HandleClosed;
        HackingManager.HackingStarted += HandleHackingStarted;
        HackingManager.HackingFinished += HandleHackingFinished;
    }

    private void OnDisable()
    {
        MainbaseControlUI.Opened -= HandleOpened;
        MainbaseControlUI.Closed -= HandleClosed;
        HackingManager.HackingStarted -= HandleHackingStarted;
        HackingManager.HackingFinished -= HandleHackingFinished;
    }

    private void Update()
    {
        WatchKeyboard();
        WatchCursor();
    }

    private void WatchKeyboard()
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null || !keyboard.anyKey.wasPressedThisFrame)
        {
            return;
        }

        // 해킹 화면에서 치는 키, 이름·방 코드를 적는 칸.
        if (HackingManager.AnyHackingActive || IsTyping())
        {
            GameSfx.Play(SfxId.UiType);
        }
    }

    private static bool IsTyping()
    {
        EventSystem events = EventSystem.current;
        GameObject selected = events != null ? events.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    private void WatchCursor()
    {
        EventSystem events = EventSystem.current;
        Mouse mouse = Mouse.current;

        if (events == null || mouse == null || Cursor.lockState == CursorLockMode.Locked)
        {
            _hovered = null;
            _pressed = null;
            return;
        }

        Vector2 cursor = mouse.position.ReadValue();
        bool down = mouse.leftButton.wasPressedThisFrame;
        bool up = mouse.leftButton.wasReleasedThisFrame;

        // 가만히 있을 때는 다시 찾지 않는다.
        if (!down && !up && (cursor - _lastCursor).sqrMagnitude < 1f)
        {
            return;
        }

        _lastCursor = cursor;
        Selectable under = FindSelectable(events, cursor);

        if (under != _hovered)
        {
            _hovered = under;

            if (under != null && under.IsInteractable() && !mouse.leftButton.isPressed)
            {
                GameSfx.Play(SfxId.UiHover);
            }
        }

        if (down)
        {
            _pressed = under;
        }

        if (up)
        {
            // 누르자마자 제 화면을 닫은 단추는 이미 사라져 커서 아래에서 찾을 수 없다.
            bool clicked = _pressed != null && (under == _pressed || !_pressed.isActiveAndEnabled);

            if (clicked && _panelFrame != Time.frameCount)
            {
                GameSfx.Play(ClickSound(_pressed));
            }

            _pressed = null;
        }
    }

    private Selectable FindSelectable(EventSystem events, Vector2 cursor)
    {
        if (_pointer == null || _pointerOwner != events)
        {
            _pointer = new PointerEventData(events);
            _pointerOwner = events;
        }

        _pointer.position = cursor;
        _results.Clear();
        events.RaycastAll(_pointer, _results);
        return _results.Count > 0 ? _results[0].gameObject.GetComponentInParent<Selectable>() : null;
    }

    private static SfxId ClickSound(Selectable target)
    {
        if (target.isActiveAndEnabled && !target.IsInteractable())
        {
            return SfxId.UiError;
        }

        string objectName = target.name;

        for (int i = 0; i < BackWords.Length; i++)
        {
            if (objectName.IndexOf(BackWords[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return SfxId.UiBack;
            }
        }

        return SfxId.UiClick;
    }

    private static void HandleOpened()
    {
        _panelFrame = Time.frameCount;
        GameSfx.Play(SfxId.UiOpen);
        GameSfx.Play(SfxId.KeyboardType);
    }

    private static void HandleClosed()
    {
        _panelFrame = Time.frameCount;
        GameSfx.Play(SfxId.UiClose);
    }

    private static void HandleHackingStarted(SecurityLevel level, HackingGameType type)
    {
        GameSfx.Play(SfxId.KeyboardType);
    }

    private static void HandleHackingFinished(SecurityLevel level, bool success)
    {
        GameSfx.Play(success ? SfxId.UiSuccess : SfxId.UiError);
    }
}
