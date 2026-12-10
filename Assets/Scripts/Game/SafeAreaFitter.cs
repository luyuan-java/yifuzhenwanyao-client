using System.Runtime.InteropServices;
using UnityEngine;

namespace YifuGame.Game
{
    /// <summary>
    /// 统一安全区适配组件：兼容移动端刘海屏/折叠屏、小游戏右上胶囊避让、PC 16:9 / 16:10（Steam Deck）以及主机过扫描安全区。
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform rectTransform;
        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern float YifuGetMiniGameTopInsetRatio();
#else
        private static float YifuGetMiniGameTopInsetRatio() => 0f;
#endif

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
            Apply();
        }

        private void Update()
        {
            if (Screen.safeArea != lastSafeArea || Screen.width != lastScreenSize.x || Screen.height != lastScreenSize.y)
            {
                Apply();
            }
        }

        public void Apply()
        {
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
            lastSafeArea = Screen.safeArea;
            lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            if (Screen.width <= 0 || Screen.height <= 0) return;

            Vector2 min = lastSafeArea.position;
            Vector2 max = lastSafeArea.position + lastSafeArea.size;
            min.x /= Screen.width;
            min.y /= Screen.height;
            max.x /= Screen.width;
            max.y /= Screen.height;

            float capsuleTopInset = Mathf.Clamp(YifuGetMiniGameTopInsetRatio(), 0f, 0.14f);
            if (capsuleTopInset > 0f)
            {
                max.y = Mathf.Min(max.y, 1f - capsuleTopInset);
            }

            rectTransform.anchorMin = min;
            rectTransform.anchorMax = max;
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
        }
    }
}
