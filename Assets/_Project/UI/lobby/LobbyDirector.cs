using System.Collections.Generic;
using System.Reflection;
using FallTower.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace FallTower.UI
{
    // 人物选择场景导演：分页陈列（一组四人、首尾环形相接）、不足四人时的平衡站位、悬停特写运镜、
    // 左键选中与进入游戏。场景文件不挂任何脚本——由 LobbyBootstrap 在 sceneLoaded 后动态挂载
    // （初始化引导类模式，同 ExplorationCountdown），正式联机版由 Lobby 流程状态机接管时整体替换。
    // 本类只做表现与选择输入转发，不含任何对局规则判定（DEVELOPMENT §1 UI 约束）。
    public class LobbyDirector : MonoBehaviour
    {
        private const string GameSceneName = "Game";

        // 可微调参数：编辑器「FallTower/生成人物选择场景摆件」把本组件放进 LobbyRoot 后，
        // 全部可在 Inspector 直接调（2026-10-03 用户需求）；未生成时用这里的默认值
        [Header("翻组传送带")]
        [SerializeField] private float _slideSeconds = 0.5f;      // 翻组滑动时长（秒）
        [SerializeField] private float _slideGapMargin = 1.2f;    // 传送带恒定行间距：新旧行全程互不穿插
        [SerializeField] private float _initialEntryEdge = 6.5f;  // 首屏滑入的虚拟退场缘（约视野右缘外）
        [Header("相机")]
        [SerializeField] private float _cameraEaseSeconds = 0.45f; // 相机缓动时长（秒）
        [SerializeField] private Vector3 _closeupOffset = new Vector3(0.62f, 1.18f, -1.95f); // 特写机位 = 角色位置 + 此偏移
        [SerializeField] private Vector3 _closeupLook = new Vector3(0f, 1.12f, 0.25f);        // 特写注视点 = 角色位置 + 此偏移

        private static readonly Vector3 OverviewCamPos = new Vector3(0f, 1.55f, -5.8f);
        private static readonly Vector3 OverviewCamLook = new Vector3(0f, 1.05f, 0f);
        private static readonly Color StageColor = new Color(0.14f, 0.15f, 0.18f);
        private static readonly Color RingColor = new Color(0.79f, 0.71f, 0.35f);

        private PrisonerDef[] _prisoners;
        private LobbyHud _hud;
        private Camera _camera;
        private Light _focusLight;
        private GameObject _ring;
        private readonly Dictionary<Collider, int> _colliderToIndex = new Dictionary<Collider, int>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private readonly List<PrisonerFigureBuilder.PrisonerFigure> _pageFigures = new List<PrisonerFigureBuilder.PrisonerFigure>();
        private readonly List<int> _pageCharIndices = new List<int>();
        private readonly List<float> _pageFinalX = new List<float>();
        // 退场页：翻组时旧组不立即销毁，与新一组同帧反向滑出（传送带式过渡），滑完才销毁
        private readonly List<PrisonerFigureBuilder.PrisonerFigure> _leavingFigures = new List<PrisonerFigureBuilder.PrisonerFigure>();
        private readonly List<float> _leavingStartX = new List<float>();

        // 单角色的渐变状态：换上的透明克隆材质 + 原始不透明材质（进场结束还原、退场结束销毁）
        private struct FigureFade
        {
            public Renderer[] Renderers;
            public Material[] Originals;
            public Material[] Clones; // 克隆为 null 表示透明 shader 不可用：该部件不渐隐、保持原材质
        }
        private readonly List<FigureFade> _pageFades = new List<FigureFade>();
        private readonly List<FigureFade> _leavingFades = new List<FigureFade>();

        private int _page;
        private int _pageCount = 1;
        private int _hover = -1;     // 当前悬停的全局角色索引
        private int _selected = -1;  // 已选中的全局角色索引
        private float _slideT = 1f;  // 1=滑入结束（可翻页）
        private float _slideFromOffset;

        // 全景机位：默认取常量，场景里生成了 Camera_Overview 标记则改用标记的位置与朝向（可微调）
        private Vector3 _overviewPos = OverviewCamPos;
        private Quaternion _overviewRot = Quaternion.LookRotation(OverviewCamLook - OverviewCamPos, Vector3.up);
        private Vector3 _camTargetPos = OverviewCamPos;
        private Quaternion _camTargetRot = Quaternion.LookRotation(OverviewCamLook - OverviewCamPos, Vector3.up);

        // "展示态"=选中角色且其在当前页（特写镜头在追）：驱动档案面板、聚光灯、箭头显隐。
        // 用转迁检测而非每帧直写，避免每帧重复刷档案文本与按钮状态。
        private bool _showcase;

        // 沿用主菜单点击音效（反射调用保留 UISfx 的私有方法，冻结类不改，DEVELOPMENT §3）
        private MethodInfo _playClick;
        private UISfx _playClickSfx;

        private void Start()
        {
            if (!CharacterCatalog.TryLoad())
            {
                Debug.LogError("[Lobby] 角色目录为空：请检查 Assets/_Project/UI/lobby/Resources/prisoners.json");
                return;
            }
            _prisoners = CharacterCatalog.Prisoners;
            _pageCount = CharacterCatalog.PageCount(_prisoners.Length);
            _selected = -1;
            CharacterSelection.Clear();

            // 编辑态预览小人（生成菜单产出的占位排）只负责编辑器里的构图微调，
            // 运行时整组删除，让位给按 prisoners.json 动态生成的真实角色
            var preview = FindLobbyProp("PreviewFigures");
            if (preview != null) Destroy(preview.gameObject);

            SetupCamera();
            BuildStage();
            BuildFeedback();

            _hud = LobbyHud.Create();
            _hud.LeftArrow.onClick.AddListener(() => TurnPage(-1));
            _hud.RightArrow.onClick.AddListener(() => TurnPage(1));
            _hud.EnterGame.onClick.AddListener(EnterGame);
            _hud.HideDossier();
            HookMenuClickSounds();

            BuildPage(0);
            // 首屏也走同一传送带：自视野右缘外整行滑入
            StartSlide(_initialEntryEdge + _slideGapMargin - _pageFinalX[0]);
        }

        // 沿用主菜单点击音效：①反射调 UISfx.HookAllButtons 给本场景全部按钮（箭头/进入）挂同款音效；
        // ②缓存 PlayClick 供人物点击走同一音效通路（冻结类不可改，与按钮接管同一反射模式）
        private void HookMenuClickSounds()
        {
            var sfx = LobbyBootstrap.PreservedSfx;
            if (sfx == null) return; // 直开 Lobby 场景（未经主菜单）时无保留音源，静默跳过
            var hook = typeof(UISfx).GetMethod("HookAllButtons", BindingFlags.NonPublic | BindingFlags.Instance);
            hook?.Invoke(sfx, null);
            _playClick = typeof(UISfx).GetMethod("PlayClick", BindingFlags.NonPublic | BindingFlags.Instance);
            _playClickSfx = sfx;
            Debug.Log("[Lobby] 已沿用主菜单点击音效（按钮已挂接，人物点击同源）");
        }

        private void PlayMenuClickSound()
        {
            if (_playClick == null || _playClickSfx == null) return;
            _playClick.Invoke(_playClickSfx, null);
        }

        // —— 摄像机 ——

        private void SetupCamera()
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                var go = new GameObject("LobbyCamera");
                go.tag = "MainCamera";
                _camera = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            // 场景生成了 Camera_Overview 机位标记则沿用其位置与朝向（生成菜单产出，可微调）
            var marker = FindLobbyProp("Camera_Overview");
            if (marker != null)
            {
                _overviewPos = marker.position;
                _overviewRot = marker.rotation;
            }
            _camera.transform.SetPositionAndRotation(_overviewPos, _overviewRot);
        }

        private void BuildStage()
        {
            if (FindLobbyProp("Stage") != null) return; // 场景已生成展台，沿用其摆位（Inspector 微调生效）
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Stage";
            Object.Destroy(floor.GetComponent<Collider>()); // 展台无物理职责，不进悬停射线
            floor.transform.SetParent(transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.16f, 0.6f);
            floor.transform.localScale = new Vector3(16f, 0.3f, 6.5f);
            var renderer = floor.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = PrisonerFigureBuilder.MakeMaterial(StageColor);
        }

        private void BuildFeedback()
        {
            // 场景生成了 FocusLight 就直接驱动它（灯光颜色/范围可在 Inspector 微调）；
            // 强度归零：聚光灯只由运行时的展示态/悬停逻辑点亮
            var existing = FindLobbyProp("FocusLight");
            if (existing != null)
            {
                _focusLight = existing.GetComponent<Light>();
            }
            else
            {
                var lightGo = new GameObject("FocusLight");
                lightGo.transform.SetParent(transform, false);
                _focusLight = lightGo.AddComponent<Light>();
                _focusLight.type = LightType.Point;
                _focusLight.color = new Color(1f, 0.92f, 0.78f);
                _focusLight.range = 4.5f;
            }
            _focusLight.intensity = 0f;

            _ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _ring.name = "SelectionRing";
            Object.Destroy(_ring.GetComponent<Collider>());
            _ring.transform.SetParent(transform, false);
            _ring.transform.localScale = new Vector3(0.9f, 0.02f, 0.9f);
            _ring.GetComponent<MeshRenderer>().sharedMaterial = PrisonerFigureBuilder.MakeMaterial(RingColor);
            _ring.SetActive(false);
        }

        // 在场景根的 LobbyRoot 下按名查找子物体（生成菜单产出的摆件）；
        // 逐层显式遍历比对名字，不用 GameObject.Find 全局字符串查找（DEVELOPMENT §3）
        private static Transform FindLobbyProp(string name)
        {
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (!string.Equals(root.name, "LobbyRoot", System.StringComparison.Ordinal)) continue;
                var found = FindDescendant(root.transform, name);
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindDescendant(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (string.Equals(child.name, name, System.StringComparison.Ordinal)) return child;
                var found = FindDescendant(child, name);
                if (found != null) return found;
            }
            return null;
        }

        // —— 分页陈列 ——

        // 不足整组（如最后一组只有两人）时放宽间距并整体保持左右对称，避免"半边空台"的失衡感
        private static float SpacingFor(int count)
        {
            if (count >= CharacterCatalog.FigurePageCapacity) return 2.1f;
            if (count == 3) return 2.8f;
            return 3.4f;
        }

        private void TurnPage(int direction)
        {
            if (_slideT < 1f) return; // 滑动未完成时锁翻页，防连点叠台

            // 退场行靠行进方向一侧的缘点（当前站位即退场出发点），先取再清
            float oldEdge = direction > 0
                ? _pageFinalX[_pageFinalX.Count - 1]
                : _pageFinalX[0];

            // 旧组移交退场队列：与新一组的滑入同帧反向滑出（传送带式过渡），滑完销毁
            for (int i = 0; i < _pageFigures.Count; i++)
            {
                _leavingFigures.Add(_pageFigures[i]);
                _leavingStartX.Add(_pageFigures[i].Root.transform.localPosition.x);
                _leavingFades.Add(BeginFade(_pageFigures[i]));
            }
            _pageFades.Clear(); // 渐变状态已全部移交退场队列
            _pageFigures.Clear();
            _pageCharIndices.Clear();
            _pageFinalX.Clear();
            _colliderToIndex.Clear(); // 退场角色不再参与悬停/选中

            _page = (_page + direction + _pageCount) % _pageCount; // 头部与尾部环形相接
            BuildPage(_page);

            // 传送带偏移公式（2026-10-02 数值实测：旧固定偏移 3.2 会让新组成员出生在旧行站位中间，
            // 最大重叠 1.65m；按此公式两行共用同一条缓动，全程行间距恒等于行间距参数）：
            // 右箭头：新组左缘自「旧行右缘 + 间隙」外滑入；左箭头对称。
            float newEdge = direction > 0 ? _pageFinalX[0] : _pageFinalX[_pageFinalX.Count - 1];
            float offset = direction > 0
                ? oldEdge + _slideGapMargin - newEdge
                : oldEdge - _slideGapMargin - newEdge;
            StartSlide(offset);
        }

        private void BuildPage(int page)
        {
            int begin = page * CharacterCatalog.FigurePageCapacity;
            int count = Mathf.Min(CharacterCatalog.FigurePageCapacity, _prisoners.Length - begin);
            float spacing = SpacingFor(count);

            for (int i = 0; i < count; i++)
            {
                int charIndex = begin + i;
                var figure = PrisonerFigureBuilder.Build(_prisoners[charIndex]);
                figure.Root.transform.SetParent(transform, false);
                // 小人正面朝 -Z（面向摄像机），眼睛/编号牌因此正对镜头
                figure.Root.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                float x = (i - (count - 1) * 0.5f) * spacing;
                figure.Root.transform.localPosition = new Vector3(x, 0f, 0f); // 先落最终位，滑移由 StartSlide 发起
                _pageFigures.Add(figure);
                _pageCharIndices.Add(charIndex);
                _pageFinalX.Add(x);
                _colliderToIndex[figure.Root.GetComponent<Collider>()] = charIndex;
            }

            SetHover(-1);
        }

        // 发起一次滑动：新组瞬移到出发位并开跑；offset 带方向（正=自右侧进场，负=自左侧进场）。
        // 同时为整组换透明克隆材质做渐显（透明度在 UpdateSlide 里随滑动缓动推进）
        private void StartSlide(float offset)
        {
            _slideFromOffset = offset;
            _pageFades.Clear();
            for (int i = 0; i < _pageFigures.Count; i++)
            {
                _pageFades.Add(BeginFade(_pageFigures[i]));
                var t = _pageFigures[i].Root.transform;
                var pos = t.localPosition;
                pos.x = _pageFinalX[i] + offset;
                t.localPosition = pos;
            }
            ApplyFadeAlpha(_pageFades, 0f); // 立即压到全透明，消灭换装帧到下帧推进之间的整人闪现
            _slideT = 0f;
        }

        // 按部件原色生成透明克隆并换装；原始材质留档（进场结束还原、退场结束销毁）
        private static FigureFade BeginFade(PrisonerFigureBuilder.PrisonerFigure figure)
        {
            var renderers = figure.Renderers;
            var originals = new Material[renderers.Length];
            var clones = new Material[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                originals[i] = renderers[i].sharedMaterial;
                var clone = PrisonerFigureBuilder.MakeTransparentMaterial(
                    PrisonerFigureBuilder.GetMaterialColor(originals[i]));
                clones[i] = clone;
                if (clone != null) renderers[i].sharedMaterial = clone;
            }
            return new FigureFade { Renderers = renderers, Originals = originals, Clones = clones };
        }

        // 渐变收尾：restore=进场（还原不透明材质，销毁克隆）；!restore=退场（材质随角色一起销毁，防泄漏）
        private static void EndFade(ref FigureFade fade, bool restore)
        {
            for (int i = 0; i < fade.Renderers.Length; i++)
            {
                if (fade.Clones[i] != null)
                {
                    if (restore && fade.Renderers[i] != null) fade.Renderers[i].sharedMaterial = fade.Originals[i];
                    Object.Destroy(fade.Clones[i]);
                }
                if (!restore && fade.Originals[i] != null) Object.Destroy(fade.Originals[i]);
            }
        }

        // 把整批透明克隆的 alpha 推到指定值（滑入=渐显，滑出=渐隐），跳过无透明 shader 的部件
        private static void ApplyFadeAlpha(List<FigureFade> fades, float alpha)
        {
            for (int f = 0; f < fades.Count; f++)
            {
                var clones = fades[f].Clones;
                for (int i = 0; i < clones.Length; i++)
                {
                    if (clones[i] == null) continue;
                    var c = clones[i].color;
                    c.a = alpha;
                    clones[i].color = c;
                }
            }
        }

        // —— 每帧表现 ——

        private void Update()
        {
            if (_prisoners == null || _prisoners.Length == 0) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); // 钳制单帧推进量（项目记忆）

            UpdateSlide(dt);
            UpdateHover();            // 点击/空白改写 _selected
            UpdateShowcaseState();   // 展示态转迁：档案面板 + 箭头显隐（镜头与聚光灯读 _showcase）
            UpdateCamera(dt);
            UpdateFigures(dt);
            UpdateRing(dt);
        }

        private void UpdateShowcaseState()
        {
            bool showcase = _selected >= 0 && _pageCharIndices.Contains(_selected);
            if (showcase == _showcase) return;
            _showcase = showcase;
            if (showcase)
            {
                _hud.ShowDossier(_prisoners[_selected]); // 档案只在选中后出现（悬停不再展示）
                _hud.SetArrowsVisible(false);            // 特写期间箭头隐藏，镜头拉远才回归
            }
            else
            {
                _hud.HideDossier();
                _hud.SetArrowsVisible(true);
            }
        }

        private void UpdateSlide(float dt)
        {
            if (_slideT >= 1f) return;
            _slideT = Mathf.MoveTowards(_slideT, 1f, dt / _slideSeconds);
            float ease = SmoothStep(_slideT);

            // 新一组：自箭头方向滑入到最终站位
            for (int i = 0; i < _pageFigures.Count; i++)
            {
                var t = _pageFigures[i].Root.transform;
                var pos = t.localPosition;
                pos.x = _pageFinalX[i] + _slideFromOffset * (1f - ease);
                t.localPosition = pos;
            }

            // 旧一组：同帧反向滑出（右箭头=旧组向左离台），进度与新组共用一条缓动曲线
            for (int i = 0; i < _leavingFigures.Count; i++)
            {
                if (_leavingFigures[i].Root == null) continue;
                var t = _leavingFigures[i].Root.transform;
                var pos = t.localPosition;
                pos.x = _leavingStartX[i] - _slideFromOffset * ease;
                t.localPosition = pos;
            }

            // 渐变与滑移同一条缓动：新组渐显（α=ease），旧组渐隐（α=1−ease）
            ApplyFadeAlpha(_pageFades, ease);
            ApplyFadeAlpha(_leavingFades, 1f - ease);

            if (_slideT >= 1f)
            {
                // 新组还原不透明材质（阴影随材质回归）；克隆材质销毁
                for (int f = 0; f < _pageFades.Count; f++)
                {
                    var fade = _pageFades[f];
                    EndFade(ref fade, true);
                }
                // 退场组：销毁角色本体、克隆与原始材质（运行时材质不随 GO 销毁，显式清理防累积泄漏）
                for (int i = 0; i < _leavingFigures.Count; i++)
                {
                    if (_leavingFigures[i].Root != null) Destroy(_leavingFigures[i].Root);
                    var fade = _leavingFades[i];
                    EndFade(ref fade, false);
                }
                _leavingFigures.Clear();
                _leavingStartX.Clear();
                _leavingFades.Clear();
                _pageFades.Clear();
            }
        }

        private void UpdateHover()
        {
            // UI 上的指针（箭头/按钮）不参与角色悬停，防止"点按钮误选角色"
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                SetHover(-1);
                return;
            }

            int hit = -1;
            var ray = _camera.ScreenPointToRay(Input.mousePosition);
            int count = Physics.RaycastNonAlloc(ray, _hits, 100f);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (!_colliderToIndex.TryGetValue(_hits[i].collider, out int index)) continue;
                if (_hits[i].distance >= nearest) continue;
                nearest = _hits[i].distance;
                hit = index;
            }

            SetHover(hit);

            if (Input.GetMouseButtonDown(0))
            {
                PlayMenuClickSound(); // 人物点击/空白取消与菜单按钮同款点击音效（2026-10-03 需求）
                if (hit >= 0) Select(hit);
                else Deselect(); // 点空白处：取消特写与选择，相机回全景，便于重新挑选
            }
        }

        private void SetHover(int charIndex)
        {
            if (_hover == charIndex) return;
            _hover = charIndex;
            // 悬停只保留轻微放大强调（UpdateFigures）：档案面板与聚光灯已改由选中态驱动（点选展示模型）
        }

        private void Select(int charIndex)
        {
            _selected = charIndex;
            var def = _prisoners[charIndex];
            CharacterSelection.Select(charIndex, def.job, def.name);
            _hud.ShowEnterButton();
            _hud.SetEnterInteractable(true);
        }

        // 取消选择：特写镜头与选择态（金环/进入按钮/静态结果）一并收回，相机自然回到全景
        private void Deselect()
        {
            if (_selected < 0) return;
            _selected = -1;
            CharacterSelection.Clear();
            _hud.HideEnterButton();
        }

        // 特写镜头由展示态驱动：选中角色且在当前页时推进特写；空白取消/翻页把角色翻走 → 自动回全景。
        // 目标统一为四元数：全景机位取场景标记（Camera_Overview）的旋转，特写机位按偏移注视点实时求出
        private void UpdateCamera(float dt)
        {
            if (_showcase)
            {
                var focus = new Vector3(FigureWorldX(_selected), 0f, 0f);
                _camTargetPos = focus + _closeupOffset;
                _camTargetRot = Quaternion.LookRotation(focus + _closeupLook - _camTargetPos, Vector3.up);
            }
            else
            {
                _camTargetPos = _overviewPos;
                _camTargetRot = _overviewRot;
            }

            var cam = _camera.transform;
            cam.position = Vector3.Lerp(cam.position, _camTargetPos, dt / _cameraEaseSeconds);
            cam.rotation = Quaternion.Slerp(cam.rotation, _camTargetRot, dt / _cameraEaseSeconds);
        }

        private void UpdateFigures(float dt)
        {
            float time = Time.unscaledTime;
            for (int i = 0; i < _pageFigures.Count; i++)
            {
                int charIndex = _pageCharIndices[i];
                var visual = _pageFigures[i].Visual;

                // 待机呼吸：轻微摇摆+沉浮，相位按角色错开，避免四人同频机械感
                float phase = time * 1.4f + charIndex * 1.7f;
                visual.localRotation = Quaternion.Euler(
                    Mathf.Sin(phase) * 1.2f, 0f, Mathf.Sin(phase * 0.7f) * 1.5f);
                visual.localPosition = new Vector3(0f, (Mathf.Sin(phase * 2f) + 1f) * 0.012f, 0f);

                // 悬停者轻微放大强调；选中者保持略大于常态（层级感：选中>悬停>常态）
                float targetScale = charIndex == _selected ? 1.06f : (charIndex == _hover ? 1.04f : 1f);
                var scale = visual.localScale;
                scale.x = scale.y = scale.z = Mathf.MoveTowards(scale.x, targetScale, dt * 2.2f);
                visual.localScale = scale;
            }

            // 聚光灯：特写期间锁定选中者常亮（不跟鼠标）；镜头未推进时回归悬停点亮（2026-10-03 需求），
            // 离开渐熄——熄灭途中不移动灯位，避免灯光滑扫串台
            float targetIntensity = (_showcase || _hover >= 0) ? 1.15f : 0f;
            _focusLight.intensity = Mathf.MoveTowards(_focusLight.intensity, targetIntensity, dt * 3f);
            if (_showcase)
            {
                float x = FigureWorldX(_selected);
                _focusLight.transform.localPosition = new Vector3(x, 2.4f, -0.7f);
            }
            else if (_hover >= 0)
            {
                float x = FigureWorldX(_hover);
                _focusLight.transform.localPosition = new Vector3(x, 2.4f, -0.7f);
            }
        }

        private void UpdateRing(float dt)
        {
            bool selectedOnPage = _selected >= 0
                && _pageCharIndices.Contains(_selected);
            if (!selectedOnPage)
            {
                _ring.SetActive(false);
                return;
            }
            _ring.SetActive(true);
            float x = FigureWorldX(_selected);
            var pos = _ring.transform.localPosition;
            pos.x = x;
            pos.y = 0.02f;
            _ring.transform.localPosition = pos;
            _ring.transform.Rotate(0f, 45f * dt, 0f, Space.World); // 缓慢自转的金属环
        }

        private float FigureWorldX(int charIndex)
        {
            // 用角色当前实际 x（而非最终站位）：滑入/滑出过程中运镜、悬停灯、选中环都跟着人走
            int slot = _pageCharIndices.IndexOf(charIndex);
            return slot >= 0 ? _pageFigures[slot].Root.transform.localPosition.x : 0f;
        }

        private void EnterGame()
        {
            if (!CharacterSelection.HasSelection) return;
            // 主菜单音乐只沿用到人物选择（2026-10-03 需求）：进对局时销毁保留的 BGMPlayer，
            // 与旧链路"Boot→Game 直进、音乐随场景卸载停止"的行为保持一致（fake-null 自动跳过）
            var preserved = LobbyBootstrap.PreservedSfx;
            if (preserved != null) Destroy(preserved.gameObject);
            // 与 SceneDoor 同一场景流通路：doorId 留空 → SceneFlow 落到默认出生点
            // （LastDoorId 已在主菜单"开始对局"重定向时复位）
            SceneTransition.LeaveThrough(GameSceneName, string.Empty);
        }

        private static float SmoothStep(float t) => t * t * (3f - 2f * t);
    }
}
