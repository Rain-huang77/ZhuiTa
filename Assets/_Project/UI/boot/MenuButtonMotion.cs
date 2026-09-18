using UnityEngine;
using UnityEngine.EventSystems;

namespace FallTower.UI
{
    // 主菜单文字按钮的悬停位移：还原参考稿 hover 时的右移效果（偏移量走序列化，不进代码）。
    public class MenuButtonMotion : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private float _hoverOffsetX;

        private RectTransform _rectTransform;
        private Vector2 _basePosition;

        private void Awake()
        {
            _rectTransform = (RectTransform)transform;
            _basePosition = _rectTransform.anchoredPosition;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _rectTransform.anchoredPosition = _basePosition + Vector2.right * _hoverOffsetX;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _rectTransform.anchoredPosition = _basePosition;
        }

        private void OnDisable()
        {
            // 所在组隐藏时重置悬停位移，防止按钮残留在偏移位置
            if (_rectTransform != null)
                _rectTransform.anchoredPosition = _basePosition;
        }
    }
}
