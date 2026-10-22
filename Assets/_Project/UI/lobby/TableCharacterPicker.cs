using System.Collections.Generic;
using System.Reflection;
using FallTower.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 桌面选人（2026-10-10 场景重做版）：桌上的立牌/卡片即角色，鼠标点击选中（悬停抬升）。
    // 选中后牌匾飞到相机前给特写，同时渐显：牌匾左侧带边框的人物信息面板 + 牌匾右侧纯文字「进入游戏」
    // （两者位置按牌匾特写位的屏幕投影自动对齐，见 PositionHudAroundPlaque；菜单同款字体与点击音效）；
    // 点空白处牌匾落回桌面、HUD 渐隐并 Clear 选择，玩家可重新选择。
    // 结果写入 CharacterSelection 供对局侧（PlayerRoleBody 出身属性、SelectedPlayerCostume 换装）沿用；
    // 「进入游戏」经 SceneTransition.LeaveThrough 进 Game（doorId 留空=默认出生点；保留的主菜单 BGM 到此销毁）。
    // 摆件由编辑器菜单「FallTower/生成桌面选人卡片」生成进场景；卡片文字标签同样运行时自建
    // （UI.Editor 程序集不引用 TextMeshPro，编辑器侧只落纯几何与槽位数据）。
    public class TableCharacterPicker : MonoBehaviour
    {
        private const string GameSceneName = "Game";
        private const float MaxFrameDelta = 0.05f; // 项目记忆：编辑器低帧率下钳制单帧推进量
        private const float HoverLift = 0.03f;
        private const float LiftSpeed = 0.30f;
        private const float RayMaxDistance = 10f;
        private const float HudFadeSeconds = 0.35f;

        // 特写参数挂在 CharacterPicker 组件上，Inspector 可调
        [SerializeField] private float _closeupDistance = 0.35f; // 牌匾中心离相机的距离
        [SerializeField] private float _closeupLift = 0.03f;     // 特写中心沿相机 up 的上抬量
        [SerializeField] private float _moveSeconds = 0.5f;      // 牌匾飞行时长（UI 动画建议 ≥0.5s）

        private class Card
        {
            public Transform Root;
            public int Index;
            public string Job;
            public string Name;
            public Vector3 BasePos;
            public Quaternion BaseRot;
            public Vector3 BaseScale;
            public float Lift;
            public TMP_Text Label;         // 桌上名字标签，特写期间隐藏
            public Vector3 LocalCenter;    // pivot→渲染包围盒中心（root 本地系）
            public Vector3 LocalExtents;   // root 本地系包围盒尺寸，用于判定薄轴/长轴
            public Vector3 CloseupPos;
            public Quaternion CloseupRot;
            public bool Showcased;          // 停在特写位
            public bool InFlight;           // 飞行动画中
            public bool AnimToCloseup;
            public float AnimT;
            public Vector3 FromPos, ToPos;
            public Quaternion FromRot, ToRot;
        }

        private readonly List<Card> _cards = new List<Card>();
        private Camera _camera;
        private int _hover = -1;
        private int _selected = -1;
        private TMP_Text _nameText;
        private TMP_Text _metaText;
        private TMP_Text _statsText;
        private TMP_Text _personalityText;
        private TMP_Text _reasonText;
        private TMP_Text _hookText;
        private Button _enterButton;
        private CanvasGroup _hudGroup;
        private Canvas _canvas;
        private RectTransform _infoPanel;
        private RectTransform _enterRect;
        private MethodInfo _playClick;  // 反射缓存：菜单 UISfx.PlayClick，牌匾点击/收回同源音效
        private UISfx _playClickSfx;
        private float _hudAlphaTarget; // HUD 目标透明度：0=先不显示，1=特写中渐显

        public bool HasSelection => CharacterSelection.HasSelection;

        private void Start()
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                Debug.LogError("[选人] 场景没有 MainCamera 相机，桌面选人停用");
                enabled = false;
                return;
            }

            if (!CharacterCatalog.TryLoad())
            {
                Debug.LogError("[选人] 角色目录数据缺失（Resources/prisoners.json），桌面选人停用");
                enabled = false;
                return;
            }

            var prisoners = CharacterCatalog.Prisoners;
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (var slot in root.GetComponentsInChildren<CharacterCardSlot>(true))
                {
                    int index = slot.CharacterIndex;
                    if (index < 0 || index >= prisoners.Length) continue;
                    _cards.Add(new Card
                    {
                        Root = slot.transform,
                        Index = index,
                        Job = prisoners[index].job,
                        Name = prisoners[index].name,
                        BasePos = slot.transform.position,
                        BaseRot = slot.transform.rotation,
                        BaseScale = slot.transform.localScale,
                    });
                }
            }

            if (_cards.Count == 0)
            {
                Debug.LogWarning("[选人] 桌上没有 CharacterCardSlot 卡片（先跑菜单 FallTower/生成桌面选人卡片），桌面选人停用");
                enabled = false;
                return;
            }

            foreach (var card in _cards) CaptureCardMetrics(card);

            BuildHud();
            BuildLabels();
            HookMenuClickSounds();
            Debug.Log($"[选人] 桌面选人就绪：{_cards.Count} 张卡片（{_camera.name} 俯视）");
        }

        // —— 选择与进入 ——

        public void SelectIndex(int index)
        {
            var card = FindCard(index);
            if (card == null) return;
            if (index == _selected) return; // 已在特写中的牌匾再点一次：不动
            PlayMenuClickSound(); // 选牌与菜单按钮同一点击音效
            var def = CharacterCatalog.Prisoners[index];
            CharacterSelection.Select(index, card.Job, card.Name);
            var old = FindCard(_selected);
            if (old != null) BeginReturn(old); // 换选：旧牌匾先落回桌面
            _selected = index;
            _nameText.text = $"{def.job}·{def.name}";
            _metaText.text = string.IsNullOrEmpty(def.age) ? "" : def.age;
            _statsText.text = $"力{def.power}　敏{def.agility}　智{def.intellect}　神{def.spirit}";
            _personalityText.text = $"<color=#C9A227>性格</color>　{(def.personality ?? "")}";
            _reasonText.text = $"<color=#C9A227>入塔理由</color>　{(def.reason ?? "")}";
            _hookText.text = $"<color=#C9A227>钩子</color>　{(def.hook ?? "")}";
            LayoutDossier();
            _enterButton.interactable = true;
            ShowHud(true);
            BeginShowcase(card);
            PositionHudAroundPlaque(card); // 信息面板/进入游戏 贴着这张牌匾的特写位摆
            Debug.Log($"[选人] 特写 {card.Job}·{card.Name}");
        }

        // 收回特写：点空白处触发，牌匾落回桌面、HUD 渐隐、选择清空，玩家可重新选择
        private void RetractShowcase()
        {
            PlayMenuClickSound(); // 收回与菜单按钮同一点击音效
            var card = FindCard(_selected);
            CharacterSelection.Clear(); // 收回=未定选；进对局入口随 HUD 一并隐藏，必须重选才能进
            _selected = -1;
            _enterButton.interactable = false;
            ShowHud(false);
            if (card != null) BeginReturn(card);
            Debug.Log("[选人] 已收回牌匾，可重新选择");
        }

        public void EnterGame()
        {
            if (!CharacterSelection.HasSelection) return;
            // 主菜单音乐只沿用到人物选择：进对局销毁保留的 BGMPlayer（fake-null 自动跳过）
            var preserved = LobbyBootstrap.PreservedSfx;
            if (preserved != null) Destroy(preserved.gameObject);
            // 与 SceneDoor 同一场景流通路：doorId 留空 → SceneFlow 落到默认出生点
            SceneTransition.LeaveThrough(GameSceneName, string.Empty);
        }

        private Card FindCard(int index)
        {
            foreach (var c in _cards)
                if (c.Index == index) return c;
            return null;
        }

        // —— 特写飞行与 HUD 渐变（smoothstep + 钳制单帧推进量，同项目 UI 动画约定） ——

        // 渲染包围盒换算到 root 本地系：拿 pivot→中心偏移与各轴尺寸（立牌薄轴=Z、平放卡薄轴=Y，通用判定）
        private static void CaptureCardMetrics(Card card)
        {
            var r = card.Root.GetComponentInChildren<Renderer>();
            if (r == null) return;
            var b = r.bounds;
            var toLocal = card.Root.worldToLocalMatrix;
            var mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var mx = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            var ext = b.extents;
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + new Vector3(
                    (i & 1) == 0 ? -ext.x : ext.x,
                    (i & 2) == 0 ? -ext.y : ext.y,
                    (i & 4) == 0 ? -ext.z : ext.z);
                var lc = toLocal.MultiplyPoint3x4(c);
                mn = Vector3.Min(mn, lc);
                mx = Vector3.Max(mx, lc);
            }
            card.LocalCenter = (mn + mx) * 0.5f;
            card.LocalExtents = mx - mn;
        }

        // 特写位姿：薄轴(画面法线)→对相机，长轴(画面"上")→世界向上；中心对到相机前目标点
        private void ComputeCloseupPose(Card card)
        {
            var camT = _camera.transform;
            var center = camT.position + camT.forward * _closeupDistance + camT.up * _closeupLift;
            var e = card.LocalExtents;
            Vector3 artNormal, artUp;
            if (e.z <= e.y && e.z <= e.x) { artNormal = Vector3.forward; artUp = Vector3.up; }
            else if (e.y <= e.x && e.y <= e.z) { artNormal = Vector3.up; artUp = Vector3.forward; }
            else { artNormal = Vector3.right; artUp = Vector3.up; }
            var toCam = (camT.position - center).normalized;
            // 先把本地"画面系"旋成标准 Look 系，再对齐到相机的观察系
            var localFrame = Quaternion.LookRotation(artNormal, artUp);
            card.CloseupRot = Quaternion.LookRotation(toCam, Vector3.up) * Quaternion.Inverse(localFrame);
            // 根位置 = 目标中心 − 新姿态下 pivot→中心 的世界偏移（本地偏移按 root 缩放后随姿态旋转）
            var centerOffset = card.CloseupRot * Vector3.Scale(card.LocalCenter, card.Root.localScale);
            card.CloseupPos = center - centerOffset;
        }

        private void BeginShowcase(Card card)
        {
            ComputeCloseupPose(card);
            if (card.Label != null) card.Label.gameObject.SetActive(false); // 桌上标签留在原地会悬空，特写期间先藏
            card.FromPos = card.Root.position;
            card.FromRot = card.Root.rotation;
            card.ToPos = card.CloseupPos;
            card.ToRot = card.CloseupRot;
            card.AnimT = 0f;
            card.AnimToCloseup = true;
            card.Showcased = false;
            card.InFlight = true;
            card.Lift = 0f;
        }

        private void BeginReturn(Card card)
        {
            card.FromPos = card.Root.position;
            card.FromRot = card.Root.rotation;
            card.ToPos = card.BasePos;
            card.ToRot = card.BaseRot;
            card.AnimT = 0f;
            card.AnimToCloseup = false;
            card.Showcased = false;
            card.InFlight = true;
        }

        private void AdvanceAnim(Card card, float dt)
        {
            card.AnimT = Mathf.Min(1f, card.AnimT + dt / _moveSeconds);
            float s = Mathf.SmoothStep(0f, 1f, card.AnimT);
            card.Root.position = Vector3.Lerp(card.FromPos, card.ToPos, s);
            card.Root.rotation = Quaternion.Slerp(card.FromRot, card.ToRot, s);
            if (card.AnimT >= 1f)
            {
                card.InFlight = false;
                if (card.AnimToCloseup) card.Showcased = true;
                else
                {
                    card.Lift = 0f;
                    if (card.Label != null) card.Label.gameObject.SetActive(true); // 落回桌面，名字标签恢复
                }
            }
        }

        private void ShowHud(bool show)
        {
            _hudAlphaTarget = show ? 1f : 0f;
            if (_hudGroup == null) return;
            _hudGroup.blocksRaycasts = show; // 隐藏时立刻放行点击，空白点击才能传给场景
            _hudGroup.interactable = show;
        }

        private void UpdateHudFade(float dt)
        {
            if (_hudGroup == null) return;
            if (Mathf.Approximately(_hudGroup.alpha, _hudAlphaTarget)) return;
            _hudGroup.alpha = Mathf.MoveTowards(_hudGroup.alpha, _hudAlphaTarget, dt / HudFadeSeconds);
        }

        // —— 每帧：悬停射线 + 点击 + 抬升/飞行动画 + HUD 渐变 ——

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, MaxFrameDelta);

            int hover = -1;
            if (_camera != null && Physics.Raycast(_camera.ScreenPointToRay(Input.mousePosition), out var hit, RayMaxDistance))
            {
                var slot = hit.collider.GetComponentInParent<CharacterCardSlot>();
                if (slot != null) hover = slot.CharacterIndex;
            }
            _hover = hover;

            if (Input.GetMouseButtonDown(0))
            {
                var es = EventSystem.current;
                bool overGui = es != null && es.IsPointerOverGameObject();
                if (!overGui)
                {
                    if (hover >= 0) SelectIndex(hover);
                    else if (_selected >= 0) RetractShowcase(); // 点空白：收回特写，回桌重选
                }
            }

            foreach (var card in _cards)
            {
                if (card.InFlight) { AdvanceAnim(card, dt); continue; }
                if (card.Showcased) continue; // 特写位由展示位姿接管，不参与桌面抬升
                float target = card.Index == _hover ? HoverLift : 0f;
                if (Mathf.Approximately(card.Lift, target)) continue;
                card.Lift = Mathf.MoveTowards(card.Lift, target, LiftSpeed * dt);
                var p = card.BasePos;
                p.y += card.Lift;
                card.Root.position = p;
            }

            UpdateHudFade(dt);
        }

        // —— HUD（运行时构建：同 LobbyHud 建法，默认字体 + NotoSansSC 回退渲染中文） ——

        private void BuildHud()
        {
            EnsureEventSystem();
            var go = new GameObject("TablePickerHud");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 团结引擎默认 WorldSpace，必须显式改（项目记忆）
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            // 底栏先不显示：选中牌匾给特写后才渐显，点空白收回时渐隐
            _hudGroup = go.AddComponent<CanvasGroup>();
            _hudGroup.alpha = 0f;
            _hudGroup.interactable = false;
            _hudGroup.blocksRaycasts = false;
            _hudAlphaTarget = 0f;
            _canvas = canvas;

            // 角色信息面板：2px 羊皮纸色描边环 + 深色内芯（边框=外层 Image 露出的 2px 环，无九宫格精灵的纯程序做法）
            // 人物设定案 V0.1 档案卡：名称/年代年龄/四维/性格/入塔理由/钩子，块高按 preferredHeight 自动堆叠
            _infoPanel = NewRect("InfoPanel", go.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(560f, 420f));
            var borderImage = _infoPanel.gameObject.AddComponent<Image>();
            borderImage.color = new Color(0.847f, 0.788f, 0.639f, 0.55f); // 边框色：菜单 Toast 同款羊皮纸调
            var fillRect = NewRect("Fill", _infoPanel,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            fillRect.offsetMin = new Vector2(2f, 2f); // 四边内缩 2px，露出外圈当边框环
            fillRect.offsetMax = new Vector2(-2f, -2f);
            var fillImage = fillRect.gameObject.AddComponent<Image>();
            fillImage.color = new Color(0.10f, 0.10f, 0.14f, 0.92f);

            // 文本块用顶部点锚（anchorMin=anchorMax=(0.5,1)）：sizeDelta 才是绝对尺寸——
            // 拉伸锚点下 sizeDelta 是相对父级的增量，堆叠高度会算成 父高+sizeDelta（2026-10-13 实测正文溢出框外）
            _nameText = NewText("NameText", fillRect,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(500f, 40f), 28,
                new Color(0.93f, 0.91f, 0.84f, 1f), TextAlignmentOptions.MidlineLeft);
            _metaText = NewText("MetaText", fillRect,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(500f, 30f), 18,
                new Color(0.847f, 0.788f, 0.639f, 1f), TextAlignmentOptions.MidlineLeft);
            _statsText = NewText("StatsText", fillRect,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(500f, 34f), 20,
                new Color(0.95f, 0.94f, 0.90f, 1f), TextAlignmentOptions.MidlineLeft);
            _personalityText = NewText("PersonalityText", fillRect,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(500f, 60f), 17,
                new Color(0.85f, 0.83f, 0.78f, 1f), TextAlignmentOptions.TopLeft);
            _reasonText = NewText("ReasonText", fillRect,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(500f, 60f), 17,
                new Color(0.85f, 0.83f, 0.78f, 1f), TextAlignmentOptions.TopLeft);
            _hookText = NewText("HookText", fillRect,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(500f, 60f), 17,
                new Color(0.71f, 0.68f, 0.62f, 1f), TextAlignmentOptions.TopLeft);

            // 进入游戏：牌匾右侧纯文字（无背景），字体样式同菜单按钮——默认 LiberationSans SDF + 中文回退、32 号白字
            _enterRect = NewRect("EnterButton", go.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(240f, 54f));
            var enterText = _enterRect.gameObject.AddComponent<TextMeshProUGUI>(); // font 不设：默认字体 + 中文回退（项目记忆）
            enterText.fontSize = 32;
            enterText.color = Color.white; // Button ColorTint 与图形色相乘——文字保持白，配色走 Button.colors（项目记忆）
            enterText.alignment = TextAlignmentOptions.Center;
            enterText.text = "进入游戏";
            _enterButton = _enterRect.gameObject.AddComponent<Button>();
            var colors = _enterButton.colors;
            colors.normalColor = new Color(0.85f, 0.85f, 0.85f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.70f, 0.70f, 0.70f);
            colors.disabledColor = new Color(0.35f, 0.35f, 0.40f, 0.55f);
            _enterButton.colors = colors;
            _enterButton.targetGraphic = enterText; // 纯文字按钮：文字自身兼作 Raycast 目标与 Tint 载体
            _enterButton.interactable = false;
            _enterButton.onClick.AddListener(EnterGame);
        }

        // 按牌匾特写位的屏幕投影摆 UI：信息面板贴牌匾左缘、进入游戏贴右缘，垂直都居中对齐牌匾
        private void PositionHudAroundPlaque(Card card)
        {
            if (_canvas == null || _infoPanel == null || _enterRect == null) return;
            var ext = Vector3.Scale(card.LocalExtents, card.Root.localScale) * 0.5f;
            var ctr = Vector3.Scale(card.LocalCenter, card.Root.localScale); // pivot→中心偏移同样要按 root 缩放（立牌 pivot 在底部，漏乘会把框算高约 1m）
            float mnX = float.MaxValue, mxX = float.MinValue, mnY = float.MaxValue, mxY = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var local = ctr + new Vector3(
                    (i & 1) == 0 ? -ext.x : ext.x,
                    (i & 2) == 0 ? -ext.y : ext.y,
                    (i & 4) == 0 ? -ext.z : ext.z);
                var world = card.CloseupPos + card.CloseupRot * local;
                var sp = _camera.WorldToScreenPoint(world);
                if (sp.x < mnX) mnX = sp.x;
                if (sp.x > mxX) mxX = sp.x;
                if (sp.y < mnY) mnY = sp.y;
                if (sp.y > mxY) mxY = sp.y;
            }
            // 屏幕像素→画布参考单位（overlay 画布：除以 scaleFactor 再平移到画布中心）
            float scale = _canvas.scaleFactor;
            float plaqueMidX = (mnX + mxX) * 0.5f / scale - 960f;
            float plaqueMidY = (mnY + mxY) * 0.5f / scale - 540f;
            float plaqueHalfW = (mxX - mnX) * 0.5f / scale;
            const float Gap = 44f;
            _infoPanel.anchoredPosition = new Vector2(
                plaqueMidX - plaqueHalfW - Gap - _infoPanel.sizeDelta.x * 0.5f, plaqueMidY);
            _enterRect.anchoredPosition = new Vector2(
                plaqueMidX + plaqueHalfW + Gap + _enterRect.sizeDelta.x * 0.5f, plaqueMidY);
        }

        // 档案卡排版：各文本块先定宽再读 preferredHeight，自上而下堆叠，最后按总高定面板尺寸
        // （人物性格/入塔理由长度不一，固定行高会溢出；TMP 的 preferredHeight 在 ForceMeshUpdate 后才可信）
        private void LayoutDossier()
        {
            if (_infoPanel == null || _nameText == null) return;
            const float BlockWidth = 500f; // 顶部点锚：sizeDelta 即绝对尺寸（面板 560 − 边框与左右留边）
            const float Gap = 7f;          // 块间距
            const float Edge = 16f;        // 上下留边
            var blocks = new[] { _nameText, _metaText, _statsText, _personalityText, _reasonText, _hookText };
            float y = Edge;
            foreach (var b in blocks)
            {
                var rt = b.rectTransform;
                rt.sizeDelta = new Vector2(BlockWidth, 60f); // 先定宽（高占位），preferredHeight 才按此宽换行
                b.ForceMeshUpdate(true, true);
                float h = b.preferredHeight + 4f;
                rt.anchoredPosition = new Vector2(0f, -y);
                rt.sizeDelta = new Vector2(BlockWidth, h);
                y += h + Gap;
            }
            _infoPanel.sizeDelta = new Vector2(560f, y - Gap + Edge);
        }

        // 每张卡片上方一块面对相机的名字标签（运行时建，场景里零序列化引用）
        private void BuildLabels()
        {
            foreach (var card in _cards)
            {
                var labelGo = new GameObject($"CardLabel_{card.Index}");
                var label = labelGo.AddComponent<TextMeshPro>();
                label.fontSize = 30;
                label.enableWordWrapping = false; // 单行；3D TMP 的矩形尺寸不参与换行判定但先显式关掉
                label.color = new Color(0.93f, 0.91f, 0.84f, 0.92f);
                label.alignment = TextAlignmentOptions.Center;
                label.text = $"{card.Job}·{card.Name}";
                var rt = labelGo.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(0.5f, 0.14f);
                // 3D TMP 的 fontSize 不是世界单位：实测 fontSize 30 渲染行高约 19.6 单位（2026-10-10 探针），
                // 直接缩放 GO 把行高压到约 5.5cm（0.0028 ≈ 0.055 / 19.6）
                labelGo.transform.localScale = Vector3.one * 0.0028f;
                var pos = card.BasePos + new Vector3(0f, 0.07f, 0f);
                labelGo.transform.position = pos;
                // 标签正面对着相机（LookRotation 的目标方向=相机→标签反向）
                labelGo.transform.rotation = Quaternion.LookRotation(_camera.transform.position - pos, Vector3.up);
                card.Label = label;
            }
        }

        // 沿用主菜单点击音效（反射调 UISfx.HookAllButtons，冻结类不改——与旧导演同一模式）
        private void HookMenuClickSounds()
        {
            var sfx = LobbyBootstrap.PreservedSfx;
            if (sfx == null) return; // 直开 Lobby（未经主菜单）无保留音源，静默跳过
            typeof(UISfx).GetMethod("HookAllButtons", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(sfx, null);
            _playClick = typeof(UISfx).GetMethod("PlayClick", BindingFlags.NonPublic | BindingFlags.Instance);
            _playClickSfx = sfx;
            Debug.Log("[选人] 已沿用主菜单点击音效（按钮已挂接，牌匾点击同源）");
        }

        // 牌匾点击/收回走与菜单按钮同一音效通路（冻结类不可改，反射 Invoke；同 LobbyDirector 模式）
        private void PlayMenuClickSound()
        {
            if (_playClick == null || _playClickSfx == null) return;
            _playClick.Invoke(_playClickSfx, null);
        }

        // uGUI 点击依赖 EventSystem；Boot 场景那台随卸载销毁，此处按需补建
        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var esGo = new GameObject("TablePickerEventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();
        }

        private static RectTransform NewRect(string name, Transform parent,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            // 显式 AddComponent：new GameObject 自带普通 Transform，(RectTransform)go.transform 强转会抛 InvalidCastException
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return rt;
        }

        private static TMP_Text NewText(string name, Transform parent,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size,
            float fontSize, Color color, TextAlignmentOptions alignment)
        {
            var rt = NewRect(name, parent, anchorMin, anchorMax, pivot, anchoredPos, size);
            var text = rt.gameObject.AddComponent<TextMeshProUGUI>(); // font 不设：默认字体 + 中文回退（项目记忆）
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            return text;
        }
    }
}
