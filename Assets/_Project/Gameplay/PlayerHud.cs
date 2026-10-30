using UnityEngine;
using UnityEngine.UI;
using TMPro;
using FallTower.Core;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 玩家 HUD 正式版（Job9，§17.1 常驻项）：随 SessionHost 跨场景存活，数据源静态 Latest+Spawned 重绑。
    // - 四维环（左上双环）：外环身体（力/敏）、内环精神（智/神）——半弧 fillAmount=现值/上限；
    //   单项归零即弱化：该弧转灰+横幅播报+低音警示（§17.1「图标转灰并播弱化提示」）；死亡全环转灰；
    // - 武器栏（底部热键栏左侧）：单武器格（品质色框）+武器名/物伤/攻速档/强化档；战斗锁显示「战中锁」（§17.1）；
    // - 队伍栏预埋（§17.1 多人队伍栏）：4 槽竖排——本机玩家槽（职业·人名+存活状态点）+3 虚位灰盒；
    //   联机阶段 2 由网络层按路径分组填充（倒地/被困/失联/投票图标，见 §11.8 重构清单）。
    // 圆盘 sprite 运行时生成（HUD 无序列化载体，同 ProceduralPlayerBody 运行时贴图先例）。
    public sealed class PlayerHud : MonoBehaviour
    {
        private static readonly Color BodyWarm = new Color(0.66f, 0.40f, 0.22f);   // 外环·身体域（暖锈）
        private static readonly Color MindCool = new Color(0.30f, 0.44f, 0.56f);  // 内环·精神域（冷灰蓝）
        private static readonly Color WeakenGray = new Color(0.36f, 0.36f, 0.38f, 0.9f);
        private static readonly Color Parchment = new Color(0.91f, 0.86f, 0.75f);
        private static readonly Color DimText = new Color(0.52f, 0.48f, 0.42f);
        private static readonly Color CandleGold = new Color(0.79f, 0.64f, 0.15f);

        private const float OuterRadius = 80f, InnerRadius = 52f, CoreRadius = 42f;

        // —— 数据源 ——

        private PlayerAttributesBody _attrBody;
        private PlayerAttributes _attrs;
        private PlayerWeaponSlot _weaponSlot;
        private PlayerRoleBody _roleBody;
        private bool _dead;

        // —— 四维环控件 ——

        private readonly Image[] _ringFills = new Image[4]; // 力/敏/智/神 半弧（fillAmount=cur/max*0.5）
        private readonly TMP_Text[] _ringLabels = new TMP_Text[4];
        private readonly TMP_Text[] _ringKinds = new TMP_Text[4];
        private TMP_Text _coreText;

        // —— 武器栏控件 ——

        private Image _weaponFrame;
        private TMP_Text _weaponName;
        private TMP_Text _weaponStats;
        private GameObject _weaponLock;

        // —— 队伍栏控件 ——

        private TMP_Text _partyName;
        private Image _partyStateDot;

        // —— 弱化播报 ——

        private CanvasGroup _weakenBanner;
        private float _bannerTimer;
        private AudioSource _audio;

        // 缓存上次写入值，避免每帧 TMP 字符串分配
        private readonly int[] _lastCurrents = { -1, -1, -1, -1 };
        private int _lastBodyPool = -1, _lastMindPool = -1;
        private string _lastWeaponKey;

        private static readonly string[] KindNames = { "力", "敏", "智", "神" };
        private static readonly string[] WeakenWords = { "力竭", "迟滞", "昏聩", "崩溃" };

        public static PlayerHud Create(Transform parent)
        {
            var go = new GameObject("PlayerHud");
            go.transform.SetParent(parent, false);
            return go.AddComponent<PlayerHud>();
        }

        private void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 团结引擎默认 WorldSpace，必须显式改
            canvas.sortingOrder = 89; // 会话沙漏 90 / 休整 95 / 战斗 100 之下
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            BuildAttributeRing();
            BuildWeaponSlot();
            BuildPartyBar();

            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;

            PlayerAttributesBody.Spawned += OnAttrBodySpawned;
            PlayerWeaponSlot.Spawned += OnWeaponSlotSpawned;
            PlayerRoleBody.Spawned += OnRoleBodySpawned;
            BindAttributes(PlayerAttributesBody.Latest);
            BindWeapon(PlayerWeaponSlot.Latest);
            _roleBody = PlayerRoleBody.Latest;
            RefreshWeapon();
            RefreshParty();
        }

        private void OnDestroy()
        {
            PlayerAttributesBody.Spawned -= OnAttrBodySpawned;
            PlayerWeaponSlot.Spawned -= OnWeaponSlotSpawned;
            PlayerRoleBody.Spawned -= OnRoleBodySpawned;
            UnbindAttributes();
            UnbindWeapon();
        }

        // —— 数据源绑定（跨场景换实例自动重绑，事件弱化播报只在归零瞬间触发）——

        private void OnAttrBodySpawned(PlayerAttributesBody body)
        {
            BindAttributes(body);
        }

        private void BindAttributes(PlayerAttributesBody body)
        {
            if (body == null) return;
            UnbindAttributes();
            _attrBody = body;
            _attrs = body.Attributes;
            _dead = body.IsDead;
            body.Damaged += OnDamaged;
            body.Died += OnDied;
        }

        private void UnbindAttributes()
        {
            if (_attrBody != null)
            {
                _attrBody.Damaged -= OnDamaged;
                _attrBody.Died -= OnDied;
            }
            _attrBody = null;
            _attrs = null;
        }

        private void OnDamaged(DamageResult result)
        {
            if (_attrs == null || result.Deltas == null) return;
            // 单项归零即弱化（§4.1）：本笔伤害把某项打到 0 → 播报+转灰（恢复不经此路径）
            for (int i = 0; i < 4 && i < result.Deltas.Length; i++)
                if (result.Deltas[i] < 0 && _attrs.Get((AttributeKind)i) == 0)
                    AnnounceWeaken(i);
        }

        private void OnDied()
        {
            _dead = true;
        }

        private void OnWeaponSlotSpawned(PlayerWeaponSlot slot)
        {
            BindWeapon(slot);
        }

        private void BindWeapon(PlayerWeaponSlot slot)
        {
            UnbindWeapon();
            _weaponSlot = slot;
            if (_weaponSlot != null) _weaponSlot.OnChanged += OnWeaponChanged;
        }

        private void UnbindWeapon()
        {
            if (_weaponSlot != null) _weaponSlot.OnChanged -= OnWeaponChanged;
            _weaponSlot = null;
        }

        private void OnWeaponChanged()
        {
            RefreshWeapon();
        }

        private void OnRoleBodySpawned(PlayerRoleBody body)
        {
            _roleBody = body;
            RefreshParty();
        }

        // —— 构建 ——

        private void BuildAttributeRing()
        {
            var root = (RectTransform)transform;
            var ring = NewRect("AttributeRing", root);
            ring.anchorMin = ring.anchorMax = ring.pivot = new Vector2(0f, 1f);
            ring.anchoredPosition = new Vector2(24f, -24f);
            ring.sizeDelta = new Vector2(400f, 300f);

            var center = new Vector2(100f, 150f); // 环心（环内局部坐标）

            NewDisc(ring, "OuterBg", center, OuterRadius, new Color(0.1f, 0.09f, 0.1f, 0.55f), 1f, 0, false);
            NewDisc(ring, "InnerBg", center, InnerRadius, new Color(0.09f, 0.08f, 0.09f, 0.8f), 1f, 0, false);

            // 外环：力=左半弧（底部逆时针），敏=右半弧（底部顺时针）
            _ringFills[0] = NewDisc(ring, "Str", center, OuterRadius, BodyWarm, 0f, 0, false);
            _ringFills[1] = NewDisc(ring, "Agi", center, OuterRadius, BodyWarm, 0f, 0, true);
            // 内环：智=左半弧、神=右半弧
            _ringFills[2] = NewDisc(ring, "Wit", center, InnerRadius, MindCool, 0f, 0, false);
            _ringFills[3] = NewDisc(ring, "San", center, InnerRadius, MindCool, 0f, 0, true);

            // 中心盖（挖出环洞）+ 体/神池读数
            NewDisc(ring, "Core", center, CoreRadius, new Color(0.07f, 0.06f, 0.07f, 0.95f), 1f, 0, false);
            _coreText = NewText(ring, "Pools", 20f, Parchment, TextAlignmentOptions.Center);
            _coreText.rectTransform.anchorMin = _coreText.rectTransform.anchorMax = _coreText.rectTransform.pivot = new Vector2(0f, 0.5f);
            _coreText.rectTransform.anchoredPosition = center;
            _coreText.rectTransform.sizeDelta = new Vector2(76f, 48f);

            // 四维标签：环右侧竖排四行（行内 Kind 字 + 现值/上限，弱化时两者一并转灰）
            NewRingLabel(ring, "StrRow", "力", new Vector2(210f, -14f), 0);
            NewRingLabel(ring, "AgiRow", "敏", new Vector2(210f, -70f), 1);
            NewRingLabel(ring, "WitRow", "智", new Vector2(210f, -126f), 2);
            NewRingLabel(ring, "SanRow", "神", new Vector2(210f, -182f), 3);

            // 弱化横幅（环下方）
            var banner = NewRect("WeakenBanner", ring);
            banner.anchorMin = banner.anchorMax = banner.pivot = new Vector2(0f, 1f);
            banner.anchoredPosition = new Vector2(4f, -248f);
            banner.sizeDelta = new Vector2(330f, 34f);
            var bg = banner.gameObject.AddComponent<Image>();
            bg.color = new Color(0.25f, 0.1f, 0.08f, 0.85f);
            bg.raycastTarget = false;
            var label = NewText(banner, "Text", 24f, new Color(0.95f, 0.72f, 0.62f), TextAlignmentOptions.Center);
            label.text = "";
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchoredPosition = Vector2.zero;
            label.rectTransform.sizeDelta = new Vector2(330f, 34f);
            _weakenLabel = label;
            _weakenBanner = banner.gameObject.AddComponent<CanvasGroup>();
            _weakenBanner.alpha = 0f;
            _weakenBanner.blocksRaycasts = false;
            _weakenBanner.interactable = false;
        }

        private TMP_Text _weakenLabel;

        // 行容器（顶锚）内横排：Kind 头字 + 数值；index 对 AttributeKind，控件写入 _ringKinds/_ringLabels
        private void NewRingLabel(RectTransform parent, string name, string kind, Vector2 pos, int index)
        {
            var row = NewRect(name, parent);
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(0f, 1f);
            row.anchoredPosition = pos;
            row.sizeDelta = new Vector2(180f, 44f);

            var head = NewText(row, "Kind", 26f, Parchment, TextAlignmentOptions.Left);
            head.text = kind;
            head.rectTransform.anchorMin = head.rectTransform.anchorMax = head.rectTransform.pivot = new Vector2(0f, 0.5f);
            head.rectTransform.anchoredPosition = Vector2.zero;
            head.rectTransform.sizeDelta = new Vector2(40f, 44f);
            _ringKinds[index] = head;

            var num = NewText(row, "Num", 22f, DimText, TextAlignmentOptions.Left);
            num.text = "";
            num.rectTransform.anchorMin = num.rectTransform.anchorMax = num.rectTransform.pivot = new Vector2(0f, 0.5f);
            num.rectTransform.anchoredPosition = new Vector2(42f, -1f);
            num.rectTransform.sizeDelta = new Vector2(138f, 40f);
            _ringLabels[index] = num;
        }

        // 武器格：热键栏（9×56+8×6=552 宽 @底部中央）左侧
        private void BuildWeaponSlot()
        {
            var root = (RectTransform)transform;
            var slot = NewRect("WeaponSlot", root);
            slot.anchorMin = slot.anchorMax = slot.pivot = new Vector2(0.5f, 0f);
            slot.anchoredPosition = new Vector2(-(276f + 12f + 36f), 16f + 36f);
            slot.sizeDelta = new Vector2(72f, 72f);
            _weaponFrame = slot.gameObject.AddComponent<Image>();
            _weaponFrame.color = new Color(0.15f, 0.15f, 0.17f, 0.92f);
            _weaponFrame.raycastTarget = false;

            var name = NewText(slot, "Name", 26f, Parchment, TextAlignmentOptions.Right);
            name.rectTransform.anchorMin = name.rectTransform.anchorMax = name.rectTransform.pivot = new Vector2(1f, 0.5f);
            name.rectTransform.anchoredPosition = new Vector2(-86f, 14f);
            name.rectTransform.sizeDelta = new Vector2(260f, 34f);
            _weaponName = name;

            var stats = NewText(slot, "Stats", 20f, DimText, TextAlignmentOptions.Right);
            stats.rectTransform.anchorMin = stats.rectTransform.anchorMax = stats.rectTransform.pivot = new Vector2(1f, 0.5f);
            stats.rectTransform.anchoredPosition = new Vector2(-86f, -18f);
            stats.rectTransform.sizeDelta = new Vector2(260f, 30f);
            _weaponStats = stats;

            var lockGo = NewRect("CombatLock", slot);
            lockGo.anchorMin = lockGo.anchorMax = lockGo.pivot = new Vector2(0.5f, 0.5f);
            lockGo.anchoredPosition = new Vector2(0f, 0f);
            lockGo.sizeDelta = new Vector2(72f, 20f);
            var lockBg = lockGo.gameObject.AddComponent<Image>();
            lockBg.color = new Color(0.5f, 0.14f, 0.12f, 0.9f);
            lockBg.raycastTarget = false;
            var lockText = NewText(lockGo, "Text", 16f, Parchment, TextAlignmentOptions.Center);
            lockText.text = "战中锁";
            lockText.rectTransform.anchorMin = lockText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            lockText.rectTransform.anchoredPosition = Vector2.zero;
            lockText.rectTransform.sizeDelta = new Vector2(72f, 20f);
            _weaponLock = lockGo.gameObject;
            _weaponLock.SetActive(false);
        }

        // 队伍栏预埋（4 槽竖排；本机槽 1，联机后按 §17.1 分组扩展）
        private void BuildPartyBar()
        {
            var root = (RectTransform)transform;
            var bar = NewRect("PartyBar", root);
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0f, 1f);
            bar.anchoredPosition = new Vector2(24f, -328f); // 贴属性环底（环 y24~324；旧 -300 与环叠 24px）
            bar.sizeDelta = new Vector2(240f, 4 * 44f + 3 * 8f);

            for (int i = 0; i < 4; i++)
            {
                var row = NewRect("Member" + i, bar);
                row.anchorMin = row.anchorMax = row.pivot = new Vector2(0f, 1f);
                row.anchoredPosition = new Vector2(0f, -i * 52f);
                row.sizeDelta = new Vector2(240f, 44f);
                var bg = row.gameObject.AddComponent<Image>();
                bg.color = i == 0
                    ? new Color(0.12f, 0.11f, 0.1f, 0.75f)
                    : new Color(0.09f, 0.09f, 0.1f, 0.45f);
                bg.raycastTarget = false;

                var dot = NewRect("Dot", row);
                dot.anchorMin = dot.anchorMax = dot.pivot = new Vector2(0f, 0.5f);
                dot.anchoredPosition = new Vector2(10f, 0f);
                dot.sizeDelta = new Vector2(10f, 10f);
                var dotImg = dot.gameObject.AddComponent<Image>();
                dotImg.raycastTarget = false;

                var label = NewText(row, "Name", 22f, i == 0 ? Parchment : new Color(0.45f, 0.44f, 0.42f),
                    TextAlignmentOptions.Left);
                label.text = i == 0 ? "" : "虚位以待";
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(0f, 0.5f);
                label.rectTransform.anchoredPosition = new Vector2(28f, 0f);
                label.rectTransform.sizeDelta = new Vector2(200f, 32f);
                if (i == 0)
                {
                    _partyName = label;
                    _partyStateDot = dotImg;
                    dotImg.color = new Color(0.4f, 0.72f, 0.35f);
                }
                else
                {
                    dotImg.color = new Color(0.3f, 0.3f, 0.3f, 0.4f);
                }
            }
        }

        // —— 每帧 ——

        private void Update()
        {
            RefreshAttributes();
            RefreshCombatLock();
            TickWeakenBanner();
        }

        private void RefreshAttributes()
        {
            if (_attrs == null) return;
            bool dead = _dead || _attrs.IsDead;

            for (int i = 0; i < 4; i++)
            {
                var kind = (AttributeKind)i;
                int cur = _attrs.Get(kind);
                int max = _attrs.GetMax(kind);
                if (cur != _lastCurrents[i])
                {
                    _lastCurrents[i] = cur;
                    float ratio = max > 0 ? Mathf.Clamp01((float)cur / max) : 0f;
                    _ringFills[i].fillAmount = ratio * 0.5f; // 半弧=0.5 满量程
                    bool weakened = cur == 0;
                    _ringFills[i].color = weakened ? WeakenGray
                        : (i <= 1 ? BodyWarm : MindCool);
                    _ringLabels[i].text = cur + "/" + max;
                    _ringLabels[i].color = weakened ? WeakenGray : DimText;
                    _ringKinds[i].color = weakened ? WeakenGray : Parchment; // 图标转灰（§17.1）
                }
                else if (dead && _ringFills[i].color != WeakenGray && _ringFills[i].fillAmount > 0f)
                {
                    _ringFills[i].color = WeakenGray;
                }
            }

            int bodyPool = _attrs.BodyPool;
            int mindPool = _attrs.MindPool;
            if (bodyPool != _lastBodyPool || mindPool != _lastMindPool)
            {
                _lastBodyPool = bodyPool;
                _lastMindPool = mindPool;
                _coreText.text = "体 " + bodyPool + "\n神 " + mindPool; // 域池合计（力+敏 / 智+神）
                _coreText.color = dead ? WeakenGray : Parchment;
            }
            if (_partyStateDot != null)
            {
                var aliveColor = new Color(0.4f, 0.72f, 0.35f);
                var deadColor = new Color(0.72f, 0.2f, 0.16f);
                var want = dead ? deadColor : aliveColor;
                if (_partyStateDot.color != want) _partyStateDot.color = want;
            }
        }

        private void RefreshWeapon()
        {
            if (_weaponSlot == null) return;
            var weapon = _weaponSlot.Current; // null=徒手
            string key = weapon != null
                ? weapon.WeaponId + "+" + _weaponSlot.Enhancement
                : "unarmed";
            if (key == _lastWeaponKey) return;
            _lastWeaponKey = key;

            _weaponFrame.color = weapon != null
                ? Color.Lerp(new Color(0.15f, 0.15f, 0.17f, 0.92f), weapon.GradeColor(), 0.35f)
                : new Color(0.15f, 0.15f, 0.17f, 0.92f);
            _weaponName.text = _weaponSlot.DisplayName;
            string tier = weapon != null ? WeaponDefinition.TierName(weapon.SpeedTier) : "快";
            _weaponStats.text = "物伤 " + _weaponSlot.WeaponPower + " · 攻速 " + tier
                + (_weaponSlot.Enhancement > 0 && weapon != null ? " · 强化 +" + _weaponSlot.Enhancement : "");
        }

        private void RefreshCombatLock()
        {
            bool locked = PlayerWeaponSlot.CombatLock;
            if (_weaponLock.activeSelf != locked) _weaponLock.SetActive(locked);
        }

        private void RefreshParty()
        {
            var role = _roleBody != null ? _roleBody.Role : null;
            if (_partyName == null) return;
            _partyName.text = role != null ? role.Job + " · " + role.DisplayName : "无名者";
        }

        // —— 弱化播报（§17.1）——

        private void AnnounceWeaken(int index)
        {
            if (_weakenLabel != null)
                _weakenLabel.text = WeakenWords[index] + "——「" + KindNames[index] + "」已归零";
            _bannerTimer = 2.5f;
            var clip = Resources.Load<AudioClip>("HUD/UI_Error_Double_Note_Down_Deep_stereo");
            if (clip != null && _audio != null) _audio.PlayOneShot(clip, 0.6f);
            Debug.Log("[Hud] 弱化播报：" + _weakenLabel.text);
        }

        private void TickWeakenBanner()
        {
            if (_bannerTimer > 0f)
            {
                _bannerTimer -= Mathf.Min(Time.unscaledDeltaTime, 0.05f); // 钳单帧推进（低帧率补间红线）
                const float total = 2.5f, fade = 0.35f;
                float alpha;
                if (_bannerTimer > total - fade) alpha = (total - _bannerTimer) / fade;
                else if (_bannerTimer < fade) alpha = _bannerTimer / fade;
                else alpha = 1f;
                _weakenBanner.alpha = Mathf.Clamp01(alpha);
            }
            else if (_weakenBanner.alpha > 0f)
            {
                _weakenBanner.alpha = 0f;
            }
        }

        // —— 构建辅助 ——

        private static Sprite _discSprite;

        // 运行时生成抗锯齿白圆盘（Radial fill 载体；HUD 无序列化载体，运行时贴图先例）
        private static Sprite DiscSprite()
        {
            if (_discSprite != null) return _discSprite;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
            };
            float r = size * 0.5f - 2f;
            float c = size * 0.5f - 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(r - d + 1f); // 1px 边缘抗锯齿
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            _discSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _discSprite;
        }

        private static Image NewDisc(RectTransform parent, string name, Vector2 center, float radius, Color color,
            float fillAmount, int fillOrigin, bool clockwise)
        {
            var rect = NewRect(name, parent);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = center;
            rect.sizeDelta = new Vector2(radius * 2f, radius * 2f);
            var img = rect.gameObject.AddComponent<Image>();
            img.sprite = DiscSprite();
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = fillOrigin; // 0=Bottom：力/智从底逆时针、敏/神从底顺时针各占半弧
            img.fillClockwise = clockwise;
            img.fillAmount = fillAmount;
            img.color = color;
            img.raycastTarget = false;
            img.maskable = false;
            return img;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static TMP_Text NewText(Transform parent, string name, float fontSize, Color color, TextAlignmentOptions align)
        {
            var rect = NewRect(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
            return text;
        }
    }
}
