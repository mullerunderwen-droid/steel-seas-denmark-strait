using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using SteelSeas.Core;

namespace SteelSeas.CameraSystem
{
    // A drag owns the finger that began outside UI; touching a button never edits aim.
    public class MobileNavalInput : MonoBehaviour
    {
        private NavalCameraRig _rig;
        private readonly HashSet<int> _worldFingers = new HashSet<int>();
        private bool _mouseDrag;
        private Vector2 _lastMouse;
        private void Awake() => _rig = GetComponent<NavalCameraRig>();
        private void OnApplicationFocus(bool focused) { _worldFingers.Clear(); _mouseDrag = false; }
        private void OnApplicationPause(bool paused) { _worldFingers.Clear(); _mouseDrag = false; }
        private bool OverUI(Vector2 position)
        {
            if (EventSystem.current == null) return false;
            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, results);
            return results.Count > 0;
        }
        private void Update()
        {
            if (!DemoPlatform.TouchControls || Time.timeScale < 0.01f || !Application.isFocused)
            { _worldFingers.Clear(); _mouseDrag = false; return; }
            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.phase == TouchPhase.Began && !OverUI(t.position)) _worldFingers.Add(t.fingerId);
                    if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) _worldFingers.Remove(t.fingerId);
                }
                if (Input.touchCount == 2)
                {
                    var a = Input.GetTouch(0); var b = Input.GetTouch(1);
                    if (_worldFingers.Contains(a.fingerId) && _worldFingers.Contains(b.fingerId))
                    {
                        float before = ((a.position-a.deltaPosition) - (b.position-b.deltaPosition)).magnitude;
                        _rig.ZoomMobile((a.position-b.position).magnitude-before);
                    }
                }
                else if (Input.touchCount == 1)
                {
                    var t = Input.GetTouch(0);
                    if (t.phase == TouchPhase.Moved && _worldFingers.Contains(t.fingerId)) _rig.DragMobile(t.deltaPosition);
                }
                return;
            }
            // Desktop preview uses the same normalized drag path without emulating touch presses on UI.
            Vector2 mouse = Input.mousePosition;
            if (Input.GetMouseButtonDown(0)) { _mouseDrag = !OverUI(mouse); _lastMouse = mouse; }
            if (Input.GetMouseButton(0) && _mouseDrag) _rig.DragMobile(mouse - _lastMouse);
            _lastMouse = mouse;
            if (Input.GetMouseButtonUp(0)) _mouseDrag = false;
        }
    }
}
