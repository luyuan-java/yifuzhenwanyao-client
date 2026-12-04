using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace YifuGame.Game
{
    /// <summary>
    /// 统一多端输入与手柄焦点导航抽象（键鼠 + 手柄 + 触控虚拟摇杆 + Switch/PS5/Xbox 焦点导航）。
    /// 不写死纯鼠标交互，确保场景中始终挂载有效 UGUI EventSystem 与输入模块。
    /// </summary>
    public sealed class UnifiedInputController : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private Vector2 touchOrigin;
        private Vector2 touchDir;
        private bool dragging;

        public Vector2 ReadMoveVector()
        {
            Vector2 v = dragging ? touchDir : Vector2.zero;

            // 键鼠 WASD / 方向键
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) v.x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) v.x += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v.y -= 1f;

            // 通用手柄左摇杆（Steam Deck / Xbox / PS5 / Switch Pro）
            float axisX = Input.GetAxisRaw("Horizontal");
            float axisY = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(axisX) > 0.15f) v.x = axisX;
            if (Mathf.Abs(axisY) > 0.15f) v.y = axisY;

            return Vector2.ClampMagnitude(v, 1f);
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            DontDestroyOnLoad(es);
        }

        /// <summary>
        /// 为手柄 / 主机端自动恢复首个可交互按钮焦点，避免出现无焦点的纯鼠标界面死锁。
        /// </summary>
        public static void FocusFirstSelectable(Transform root)
        {
            if (root == null || EventSystem.current == null) return;
            var selectables = root.GetComponentsInChildren<Selectable>(false);
            for (int i = 0; i < selectables.Length; i++)
            {
                if (selectables[i].interactable && selectables[i].gameObject.activeInHierarchy)
                {
                    EventSystem.current.SetSelectedGameObject(selectables[i].gameObject);
                    return;
                }
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            dragging = true;
            touchOrigin = eventData.position;
            touchDir = Vector2.zero;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging) return;
            touchDir = Vector2.ClampMagnitude((eventData.position - touchOrigin) / 110f, 1f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            dragging = false;
            touchDir = Vector2.zero;
        }
    }
}
