using System;
using UnityEngine;
using UnityEngine.UI;

namespace SteelSeas.Core
{
    public static class DemoPlatform
    {
        public const string Version = "1.1.0";
        public const string GameTitleEN = "ATLANTIC FLEET";
        public const string GameTitleCN = "大西洋舰队";
        private static readonly bool Preview = Array.IndexOf(System.Environment.GetCommandLineArgs(), "-mobile-preview") >= 0;
        public static bool TouchControls => Application.isMobilePlatform || Preview;

        public static void ApplySafeArea(GameObject canvas)
        {
            if (!TouchControls) return;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var children = new Transform[canvas.transform.childCount];
            for (int i = 0; i < children.Length; i++) children[i] = canvas.transform.GetChild(i);
            var safe = new GameObject("SafeArea", typeof(RectTransform));
            safe.transform.SetParent(canvas.transform, false);
            foreach (var child in children) child.SetParent(safe.transform, false);
            safe.AddComponent<SafeAreaLayout>();
        }
    }

    public class SafeAreaLayout : MonoBehaviour
    {
        private Rect _previous;
        private Vector2Int _size;
        private void OnEnable() => Refresh();
        private void Update()
        {
            if (_previous != Screen.safeArea || _size.x != Screen.width || _size.y != Screen.height) Refresh();
        }
        private void Refresh()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return;
            _previous = Screen.safeArea;
            _size = new Vector2Int(Screen.width, Screen.height);
            GetComponentInParent<CanvasScaler>().scaleFactor = Mathf.Max(0.1f, Mathf.Min(_previous.width / 1920f, _previous.height / 1080f));
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(_previous.xMin / Screen.width, _previous.yMin / Screen.height);
            rt.anchorMax = new Vector2(_previous.xMax / Screen.width, _previous.yMax / Screen.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
