using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 武器拾取二选面板（运行时构建，最小版）：新武器 vs 当前武器对比 + [替换并丢弃旧武器] [放弃]。
    // 打开时停用 FPC 并释放鼠标（同 InventoryPanel.Open 口径），关闭恢复；战斗锁定期间不会走到这里（CombatEncounter 拦截）。
    public class WeaponChoiceUi : MonoBehaviour
    {
        private static WeaponChoiceUi _instance;
        private Canvas _canvas;
        private GameObject _panel;
        private TMP_Text _compare;
        private WeaponPickup _pickup;
        private PlayerWeaponSlot _slot;
        private FirstPersonController _fpc;
        private bool _wasFpcEnabled;

        public static bool IsOpen => _instance != null && _instance._panel != null && _instance._panel.activeSelf;

        public static WeaponChoiceUi Show(WeaponPickup pickup, PlayerWeaponSlot slot, WeaponDefinition next)
        {
            if (_instance == null)
            {
                var go = new GameObject("WeaponChoiceUi");
                _instance = go.AddComponent<WeaponChoiceUi>();
                _instance.Build();
            }
            _instance.Open(pickup, slot, next);
            return _instance;
        }

        // 玩家走出触发区：收起未决的二选（放弃）
        public static void CloseIfOpenFor(WeaponPickup pickup)
        {
            if (!IsOpen || _instance._pickup != pickup) return;
            _instance.Close();
        }

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 110;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem_WeaponChoice");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            var root = (RectTransform)transform;

            _panel = NewRect("Panel", root).gameObject;
            var rect = (RectTransform)_panel.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(720f, 380f);
            var image = _panel.AddComponent<Image>();
            image.color = new Color(0.07f, 0.06f, 0.09f, 0.95f);

            var title = NewText(rect, "Title", 34f, new Color(0.95f, 0.78f, 0.25f));
            title.text = "武器替换？";
            title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -24f);
            title.rectTransform.sizeDelta = new Vector2(600f, 60f);

            _compare = NewText(rect, "Compare", 27f, new Color(0.91f, 0.86f, 0.75f));
            _compare.rectTransform.anchorMin = _compare.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _compare.rectTransform.anchoredPosition = new Vector2(0f, 30f);
            _compare.rectTransform.sizeDelta = new Vector2(640f, 160f);

            var replace = NewButton(rect, "Replace", "替换（旧武器原地掉落）", new Vector2(360f, 62f),
                new Color(0.24f, 0.32f, 0.22f), OnReplaceClicked);
            replace.GetComponent<RectTransform>().anchorMin = replace.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0f);
            replace.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            replace.GetComponent<RectTransform>().anchoredPosition = new Vector2(-200f, 36f);

            var abandon = NewButton(rect, "Abandon", "放弃", new Vector2(200f, 62f),
                new Color(0.30f, 0.17f, 0.16f), OnAbandonClicked);
            abandon.GetComponent<RectTransform>().anchorMin = abandon.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0f);
            abandon.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            abandon.GetComponent<RectTransform>().anchoredPosition = new Vector2(220f, 36f);

            _panel.SetActive(false);
        }

        private void Open(WeaponPickup pickup, PlayerWeaponSlot slot, WeaponDefinition next)
        {
            _pickup = pickup;
            _slot = slot;

            _compare.text =
                "当前：" + slot.DisplayName + "（物伤 " + slot.WeaponPower + " · " + WeaponDefinition.TierName(slot.SpeedTier) + "）\n" +
                "新　：" + next.DisplayName + "（物伤 " + next.Power + " · " + WeaponDefinition.TierName(next.SpeedTier) + "）\n" +
                "替换后旧武器原地掉落（公开掉落物，谁拾到归谁）";

            _fpc = slot != null ? slot.GetComponent<FirstPersonController>() : null;
            _wasFpcEnabled = _fpc != null && _fpc.enabled;
            if (_fpc != null) _fpc.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _panel.SetActive(true);
        }

        private void Close()
        {
            if (_panel != null) _panel.SetActive(false);
            if (_fpc != null) _fpc.enabled = _wasFpcEnabled;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _pickup = null;
            _slot = null;
        }

        private void OnReplaceClicked()
        {
            var pickup = _pickup;
            Close();
            if (pickup != null) pickup.ApplyReplace();
        }

        private void OnAbandonClicked()
        {
            var pickup = _pickup;
            Close();
            if (pickup != null) pickup.ApplyAbandon();
        }

        // —— 构建辅助（CombatHud 同款口径）——

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static TMP_Text NewText(Transform parent, string name, float fontSize, Color color)
        {
            var rect = NewRect(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        private static Button NewButton(Transform parent, string name, string label, Vector2 size, Color normal,
            UnityEngine.Events.UnityAction onClick)
        {
            var rect = NewRect(name, parent);
            rect.sizeDelta = size;
            var img = rect.gameObject.AddComponent<Image>();
            img.color = Color.white; // targetGraphic 保持白，配色只进 Button.colors（相乘陷阱）

            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = Color.Lerp(normal, Color.white, 0.25f);
            colors.pressedColor = Color.Lerp(normal, Color.black, 0.35f);
            button.colors = colors;
            button.targetGraphic = img;
            button.onClick.AddListener(onClick);

            var text = NewText(rect, "Label", 26f, new Color(0.91f, 0.86f, 0.75f));
            text.text = label;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = Vector2.zero;
            text.rectTransform.offsetMax = Vector2.zero;
            return button;
        }
    }
}
