using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 人物选择界面 HUD（运行时构建，灰盒同 HotbarHUD 模式）：标题、左右翻组箭头、右侧档案面板
    // （表面罪行 + 基础数值）、进入游戏按钮。只做表现与输入转发（DEVELOPMENT §1 UI 约束），
    // 翻组/选中状态机在 LobbyDirector；渐隐全部钳制单帧推进量（编辑器低帧率不会一帧跳完）。
    // 中文字体走 TMP Settings 默认字体 + NotoSansSC fallback 表，无需序列化引用。
    public class LobbyHud : MonoBehaviour
    {
        private const float FadeDuration = 0.35f;

        // 条形图上限仅用于显示归一化（当前出身表四维最大 18），不是规则数值（DEVELOPMENT §2.6）
        private const float StatBarMax = 18f;
        private const float StatBarWidth = 170f;
        private static readonly string[] StatLabels = { "力量", "敏捷", "智力", "神志" };
        private static readonly Color AccentColor = new Color(0.79f, 0.71f, 0.35f);

        // 按钮与文本引用全部序列化：编辑器「生成人物选择场景摆件」菜单构建时写入、随 LobbyHud.prefab
        // 持久化——场景/预制体里可以直接选中微调（用户 2026-10-03 需求）
        [SerializeField] private Button _leftArrow;
        [SerializeField] private Button _rightArrow;
        [SerializeField] private Button _enterGame;
        [SerializeField] private TextMeshProUGUI _jobText;
        [SerializeField] private TextMeshProUGUI _nameText;
        [SerializeField] private TextMeshProUGUI _crimeText;
        [SerializeField] private TextMeshProUGUI[] _statNumbers = new TextMeshProUGUI[4];
        [SerializeField] private Image[] _statFills = new Image[4];
        [SerializeField] private CanvasGroup _dossierGroup;
        [SerializeField] private CanvasGroup _enterGroup;
        [SerializeField] private CanvasGroup[] _arrowGroups = new CanvasGroup[2]; // 左右翻组箭头同进同出

        public Button LeftArrow => _leftArrow;
        public Button RightArrow => _rightArrow;
        public Button EnterGame => _enterGame;

        private float _dossierTarget;
        private float _enterTarget;
        private float _arrowTarget = 1f;

        public static LobbyHud Create()
        {
            EnsureEventSystem();

            // 场景里已有生成好的 HUD（编辑器菜单产出、存在 Lobby.scene 里的预制体实例）→ 直接驱动；
            // 找不到（未跑生成菜单/直开场景）→ 运行时自建，两条路径共用同一套 BuildVisuals
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                var existing = root.GetComponentInChildren<LobbyHud>(true);
                if (existing != null) return existing;
            }

            var go = new GameObject("LobbyHudCanvas");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 团结引擎默认 WorldSpace，必须显式改（项目记忆）
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            var hud = go.AddComponent<LobbyHud>();
            hud.BuildVisuals();
            return hud;
        }

        private static void EnsureEventSystem()
        {
            // uGUI 点击依赖 EventSystem；Boot 场景的那台随卸载销毁，此处按需补建
            if (EventSystem.current != null) return;
            var esGo = new GameObject("LobbyEventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();
        }

        public void ShowDossier(PrisonerDef def)
        {
            _jobText.text = def.job;
            _nameText.text = def.name;
            _crimeText.text = def.crime;

            var accent = CharacterCatalog.ParseColor(def.accentColor, AccentColor);
            int[] stats = { def.power, def.agility, def.intellect, def.spirit };
            for (int i = 0; i < 4; i++)
            {
                _statNumbers[i].text = stats[i].ToString();
                _statFills[i].color = accent;
                var rect = _statFills[i].rectTransform;
                var size = rect.sizeDelta;
                size.x = StatBarWidth * Mathf.Clamp01(stats[i] / StatBarMax);
                rect.sizeDelta = size;
            }
            _dossierTarget = 1f;
        }

        public void HideDossier() => _dossierTarget = 0f;

        public void ShowEnterButton() => _enterTarget = 1f;

        // 取消选择时收回进入按钮：目标透明度归零并立刻关闭交互，渐隐动画由 Update 推进
        public void HideEnterButton()
        {
            _enterTarget = 0f;
            if (_enterGroup == null) return;
            _enterGroup.interactable = false;
            _enterGroup.blocksRaycasts = false;
        }

        // 进入按钮只有选完角色才可点；渐隐未完成时不可交互
        public void SetEnterInteractable(bool value)
        {
            if (_enterGroup == null) return;
            bool on = value && _enterTarget > 0.5f;
            _enterGroup.interactable = on;
            _enterGroup.blocksRaycasts = on;
        }

        // 箭头显隐跟随镜头状态：特写期间隐藏（不可交互立即生效，渐隐动画同步推进）
        public void SetArrowsVisible(bool visible)
        {
            _arrowTarget = visible ? 1f : 0f;
            bool on = visible;
            for (int i = 0; i < _arrowGroups.Length; i++)
            {
                if (_arrowGroups[i] == null) continue;
                _arrowGroups[i].interactable = on;
                _arrowGroups[i].blocksRaycasts = on;
            }
        }

        private void Update()
        {
            // 项目记忆：所有渐变必须钳制单帧推进量，编辑器低帧率/卡顿时不能一帧跳完
            float step = Mathf.Min(Time.unscaledDeltaTime, 0.05f) / FadeDuration;
            StepFade(_dossierGroup, _dossierTarget, step);
            StepFade(_enterGroup, _enterTarget, step);
            for (int i = 0; i < _arrowGroups.Length; i++)
                StepFade(_arrowGroups[i], _arrowTarget, step);
        }

        private static void StepFade(CanvasGroup group, float target, float step)
        {
            if (group == null || Mathf.Approximately(group.alpha, target)) return;
            group.alpha = Mathf.MoveTowards(group.alpha, target, step);
        }

        // 构建整棵 HUD 树并写入本组件的序列化引用。运行时（找不到场景实例的兜底）与
        // 编辑器生成菜单共用此入口，保证两条路径的产出完全一致
        public void BuildVisuals()
        {
            BuildTitle();
            _leftArrow = BuildArrowButton("LeftArrow", new Vector2(0f, 0.5f), new Vector2(88f, 0f), true, 0);
            _rightArrow = BuildArrowButton("RightArrow", new Vector2(1f, 0.5f), new Vector2(-88f, 0f), false, 1);
            BuildDossier();
            BuildEnterButton();
        }

        private void BuildTitle()
        {
            var title = NewText("Title", transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(900f, 64f), 46,
                new Color(0.91f, 0.90f, 0.86f), TextAlignmentOptions.Center);
            title.text = "人物选择";

            var hint = NewText("Hint", transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(900f, 30f), 21,
                new Color(0.60f, 0.59f, 0.66f), TextAlignmentOptions.Center);
            hint.text = "左键选中角色查看档案 · 点击空白处重新挑选";
        }

        private Button BuildArrowButton(string name, Vector2 anchor, Vector2 pos, bool pointLeft, int slot)
        {
            var rect = NewRect(name, transform, anchor, anchor, new Vector2(0.5f, 0.5f), new Vector2(64f, 110f), pos);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = MakeTriangleSprite(pointLeft);
            image.color = Color.white; // 状态色走 Button.colors，与 targetGraphic 相乘（项目记忆）
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = new Color(0.82f, 0.83f, 0.88f);
            colors.highlightedColor = new Color(1f, 1f, 1f);
            colors.pressedColor = new Color(0.55f, 0.56f, 0.62f);
            colors.disabledColor = new Color(0.35f, 0.36f, 0.40f);
            button.colors = colors;
            _arrowGroups[slot] = rect.gameObject.AddComponent<CanvasGroup>();
            return button;
        }

        // 档案面板：锚屏幕右缘垂直居中。子元素以面板中心为原点（半高 310）布局。
        private void BuildDossier()
        {
            var panel = NewRect("DossierPanel", transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f), new Vector2(430f, 620f), new Vector2(-36f, 0f));
            var border = panel.gameObject.AddComponent<Image>();
            border.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.55f);
            border.raycastTarget = false;

            var inner = NewRect("DossierBg", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(422f, 612f), Vector2.zero);
            var bg = inner.gameObject.AddComponent<Image>();
            bg.color = new Color(0.055f, 0.06f, 0.08f, 0.94f);
            bg.raycastTarget = false;

            _dossierGroup = panel.gameObject.AddComponent<CanvasGroup>();
            _dossierGroup.alpha = 0f;
            _dossierGroup.interactable = false;
            _dossierGroup.blocksRaycasts = false; // 档案纯展示，绝不拦截背后角色的悬停射线

            _jobText = NewText("Job", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 1f), new Vector2(0f, 246f), new Vector2(380f, 30f), 25, AccentColor, TextAlignmentOptions.Center);
            _nameText = NewText("Name", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 1f), new Vector2(0f, 192f), new Vector2(400f, 48f), 42,
                new Color(0.96f, 0.95f, 0.92f), TextAlignmentOptions.Center);

            NewDivider(panel, 120f);

            var crimeLabel = NewText("CrimeLabel", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 1f), new Vector2(0f, 96f), new Vector2(380f, 26f), 20,
                new Color(0.64f, 0.63f, 0.70f), TextAlignmentOptions.Center);
            crimeLabel.text = "表面罪行";

            _crimeText = NewText("Crime", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 1f), new Vector2(0f, 62f), new Vector2(374f, 96f), 24,
                new Color(0.92f, 0.91f, 0.88f), TextAlignmentOptions.TopLeft);

            NewDivider(panel, -52f);

            var statLabel = NewText("StatLabel", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 1f), new Vector2(0f, -72f), new Vector2(380f, 26f), 20,
                new Color(0.64f, 0.63f, 0.70f), TextAlignmentOptions.Center);
            statLabel.text = "基础数值";

            for (int i = 0; i < 4; i++)
            {
                float rowY = -116f - i * 50f;
                var label = NewText("StatLabel" + i, panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f), new Vector2(-108f, rowY), new Vector2(120f, 30f), 24,
                    new Color(0.85f, 0.85f, 0.88f), TextAlignmentOptions.MidlineRight);
                label.text = StatLabels[i];

                var barBg = NewRect("BarBg" + i, panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f), new Vector2(StatBarWidth, 12f), new Vector2(0f, rowY));
                var barBgImage = barBg.gameObject.AddComponent<Image>();
                barBgImage.color = new Color(0.16f, 0.17f, 0.20f, 0.9f);
                barBgImage.raycastTarget = false;

                var fill = NewRect("BarFill" + i, barBg, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(0f, 0.5f), new Vector2(0f, 12f), Vector2.zero);
                _statFills[i] = fill.gameObject.AddComponent<Image>();
                _statFills[i].color = AccentColor;
                _statFills[i].raycastTarget = false;

                _statNumbers[i] = NewText("StatNum" + i, panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f), new Vector2(108f, rowY), new Vector2(80f, 30f), 24,
                    new Color(0.96f, 0.95f, 0.92f), TextAlignmentOptions.MidlineLeft);
            }
        }

        private void NewDivider(RectTransform parent, float centerY)
        {
            var rect = NewRect("Divider", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(380f, 2f), new Vector2(0f, centerY));
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.55f, 0.55f, 0.60f, 0.35f);
            image.raycastTarget = false;
        }

        private void BuildEnterButton()
        {
            var rect = NewRect("EnterGameButton", transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0.5f), new Vector2(380f, 66f), new Vector2(0f, 96f));
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white; // 状态色走 Button.colors，避免二次相乘变黑（项目记忆）
            image.raycastTarget = true;
            _enterGame = rect.gameObject.AddComponent<Button>();
            var colors = _enterGame.colors;
            colors.normalColor = new Color(0.17f, 0.17f, 0.24f);
            colors.highlightedColor = new Color(0.26f, 0.25f, 0.36f);
            colors.pressedColor = new Color(0.10f, 0.10f, 0.15f);
            colors.disabledColor = new Color(0.30f, 0.30f, 0.36f, 0.6f);
            _enterGame.colors = colors;

            var label = NewText("Label", rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(360f, 44f), 34, Color.white, TextAlignmentOptions.Center);
            label.text = "进入游戏";

            _enterGroup = rect.gameObject.AddComponent<CanvasGroup>();
            _enterGroup.alpha = 0f;
            _enterGroup.interactable = false;
            _enterGroup.blocksRaycasts = false;
        }

        // —— 布局帮手（HotbarHUD 同款）——

        private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size, Vector2 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = pos;
            return rect;
        }

        private static TextMeshProUGUI NewText(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, float fontSize, Color color, TextAlignmentOptions alignment)
        {
            var rect = NewRect(name, parent, anchorMin, anchorMax, pivot, size, pos);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        // 程序化三角贴图：箭头字形不依赖任何字体 glyph（避免中文/符号字体缺字形变豆腐块）
        private static Sprite MakeTriangleSprite(bool pointLeft)
        {
            const int Size = 32;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color32[Size * Size];
            var clear = new Color32(0, 0, 0, 0);
            var solid = new Color32(255, 255, 255, 255);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float half = Mathf.Abs(y - (Size - 1) * 0.5f);
                    bool inside = pointLeft
                        ? half <= (x - 2f) * (11f / 28f) && x <= 30
                        : half <= (29f - x) * (11f / 28f) && x >= 2;
                    pixels[y * Size + x] = inside ? solid : clear;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), Size);
        }
    }
}
