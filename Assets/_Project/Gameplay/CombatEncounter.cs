using System.Collections.Generic;
using UnityEngine;
using FallTower.Core;
using FallTower.Data;
using FallTower.Inventory; // ItemDefinition 已迁 Data 程序集（Job6），命名空间不变

namespace FallTower.Gameplay
{
    // 战斗遭遇（垂直切片，V2.0(3) §5/§8.1.1）：玩家步入触发区 → 冻结实时探索 → 回合制接管。
    // 敌人实体在场景里预摆（_enemies 与 _enemyDefinitions 一一对应），遭遇时其 MonsterBody 实时 AI 停用；
    // 数值全部走 MonsterDefinition；敌人回合行为由本类驱动（Demo 简化口径：自动命中当前唯一玩家）。
    // 成群（Swarm）特性静态接入：开战时每只塔鼠先手 +（存活同伴数-1）。
    // 玩家武器暂为徒手（W01 快档）——正式武器发放归武器系统（Job3）。
    public class CombatEncounter : MonoBehaviour
    {
        [SerializeField] private MonsterDefinition[] _enemyDefinitions;
        [SerializeField] private Transform[] _enemies;
        [SerializeField] private CombatHud _hud;
        [SerializeField] private DropTableAsset _dropTable; // 主题掉落（§8.7 表 8-8；菜单接线）
        [SerializeField] private bool _victoryEndsMatch;    // 王座厅 BOSS 战（Job8）：战胜即终局结算，跳过房间短休走 ShowVictory

        private CombatEngine _engine;
        private PlayerAttributesBody _playerBody;
        private Combatant _playerUnit;
        private EnemyCombatTraits _traits;
        private ExplorationCountdown _hiddenCountdown;
        private readonly List<Combatant> _units = new List<Combatant>();
        private readonly List<Transform> _enemyBodies = new List<Transform>();
        private readonly List<Combatant> _enemyUnits = new List<Combatant>();
        private readonly List<bool> _flattened = new List<bool>();
        private readonly Dictionary<Combatant, MonsterDefinition> _defs = new Dictionary<Combatant, MonsterDefinition>();
        private readonly List<Behaviour> _frozenComponents = new List<Behaviour>();
        private readonly List<bool> _frozenStates = new List<bool>();
        private readonly List<EnemyHealthBar> _healthBars = new List<EnemyHealthBar>();
        private bool _active;
        private bool _finished;
        private bool _escaped;                                   // 本战以撤离收场（无奖励）
        private int _totalTaken;
        private int _nextSummonIndex = 100;                      // 召唤体编号段（与预摆敌区分）
        private string _weaponLabel = "挥出重拳";

        public CombatEngine Engine => _engine;
        public bool InCombat => _active;
        public bool Finished => _finished;
        public IReadOnlyList<Combatant> Units => _units;
        public Combatant PlayerUnit => _playerUnit;
        public List<CombatEngine.PendingSummary> PendingRoundEnd { get; private set; }

        // 探索触发：只认当前登记的本地玩家（联机后由网络层替换判定）
        private void OnTriggerEnter(Collider other)
        {
            if (_active || _finished || _engine != null) return;
            var body = other.GetComponentInParent<PlayerAttributesBody>();
            if (body == null || body != PlayerAttributesBody.Latest) return;
            StartCombat();
        }

        // 运行时验证与按钮共用同一入口，避免测试旁路真实代码
        public void StartCombat()
        {
            if (_active || _finished) return;
            _playerBody = PlayerAttributesBody.Latest;
            if (_playerBody == null || !_playerBody.HasAttributes)
            {
                Debug.LogError("[Combat] 找不到玩家属性宿主（PlayerAttributesBody.Latest），遭遇战取消");
                return;
            }

            FreezePlayer(true);
            HideSceneHud(true);
            PlayerWeaponSlot.CombatLock = true; // 战斗中锁定换装（§6.1）
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _units.Clear();
            _enemyBodies.Clear();
            _enemyUnits.Clear();
            _flattened.Clear();
            _defs.Clear();
            var slot = _playerBody.GetComponent<PlayerWeaponSlot>();
            _weaponLabel = slot != null && !slot.IsUnarmed ? "挥出" + slot.DisplayName : "挥出重拳";
            _playerUnit = new Combatant
            {
                Id = "P_Local", DisplayName = "你", IsPlayer = true, TeamOrder = 0,
                Attributes = _playerBody.Attributes,
                WeaponPower = slot != null ? slot.WeaponPower : 0,             // 武器栏（无武器=徒手档）
                SpeedTier = slot != null ? slot.SpeedTier : AttackSpeedTier.Fast,
                Enhancement = slot != null ? slot.Enhancement : 0,
            };
            _units.Add(_playerUnit);

            int enemyCount = 0;
            for (int i = 0; i < _enemyDefinitions.Length && i < _enemies.Length; i++)
                if (_enemyDefinitions[i] != null && _enemies[i] != null) enemyCount++;

            int index = 0;
            for (int i = 0; i < _enemyDefinitions.Length && i < _enemies.Length; i++)
            {
                var def = _enemyDefinitions[i];
                var body = _enemies[i];
                if (def == null || body == null) continue;
                var unit = new Combatant
                {
                    Id = "E" + index,
                    DisplayName = enemyCount > 1 ? def.DisplayName + "·" + (index + 1) : def.DisplayName,
                    IsPlayer = false, EnemyIndex = index,
                    EnemyHp = def.MaxHp, EnemyMaxHp = def.MaxHp,
                    InitiativeBase = def.Initiative, SpeedTier = AttackSpeedTier.Standard,
                };
                if ((def.Traits & MonsterDefinition.TraitFlags.Swarm) != 0)
                    unit.InitiativeBonus += enemyCount - 1; // 成群：同伴每多一只全体先手 +1（静态近似）
                _units.Add(unit);
                _enemyBodies.Add(body);
                _enemyUnits.Add(unit);
                _flattened.Add(false);
                _defs[unit] = def;
                DisableRealtimeAi(body);
                index++;
            }

            _engine = new CombatEngine(_units, new UnityRandom());
            _engine.BeginCombat();
            // 特性运行时（Job5）：钩子/死亡触发/敌人回合行为/BOSS 阶段，全部经 traits 驱动
            _traits = new EnemyCombatTraits(_engine, _playerUnit, _defs,
                msg => _hud.Log(msg), CreateSummonedUnit);
            foreach (var pair in _defs) _traits.Bind(pair.Key, pair.Value);
            _active = true;

            if (_hud == null)
            {
                var go = new GameObject("CombatHud");
                _hud = go.AddComponent<CombatHud>();
            }
            _hud.Bind(this);
            _hud.Log("塔鼠从阴影里窜出，挡住了去路");
            BindHealthBars();
            PumpUntilPlayerInput();
        }

        // —— 玩家行动（HUD 按钮 / 运行时验证共用）——

        public void PlayerAttackEnemy(int unitIndex)
        {
            if (!_active || _engine == null) return;
            var actor = _engine.CurrentActor;
            if (actor == null || !actor.IsPlayer) return;
            if (unitIndex < 0 || unitIndex >= _units.Count) return;
            var target = _units[unitIndex];
            if (target.IsPlayer || !target.IsAlive) return;

            int damage = _engine.SubmitPlayerAttack(target);
            _hud.Log("你 " + _weaponLabel + " → " + target.DisplayName + " 承受 " + damage + " 点物理伤害"
                + (target.IsAlive ? "" : "，倒下了"));
            _hud.HideActions();
            UpdateEnemyVisuals();
            PumpUntilPlayerInput();
        }

        public void PlayerDefend()
        {
            if (!_active || _engine == null) return;
            var actor = _engine.CurrentActor;
            if (actor == null || !actor.IsPlayer) return;
            _engine.SubmitPlayerDefend();
            _hud.Log("你 摆出防御姿态（本回合承伤 -1）");
            _hud.HideActions();
            PumpUntilPlayerInput();
        }

        // 撤离（§5.1：耗 1 回合脱离；敌人敏捷检定追击）——HUD 撤离按钮与运行时验证共用
        public void PlayerFlee()
        {
            if (!_active || _engine == null) return;
            var actor = _engine.CurrentActor;
            if (actor == null || !actor.IsPlayer) return;
            var outcome = _engine.SubmitPlayerFlee();
            _hud.Log(outcome.Escaped
                ? "你抓住空隙脱离了战斗"
                : (outcome.BlockerId != null ? FindDisplayName(outcome.BlockerId) + " 拦住了你的去路（撤离失败，耗 1 回合）" : "撤离失败"));
            _hud.HideActions();
            PumpUntilPlayerInput();
        }

        // —— 召唤（H03 疾行呼叫 / E06 散烬分裂）：动态占位体 + 引擎入场（下一轮参与先手）——

        private Combatant CreateSummonedUnit(string displayName, int hp, int dmg, int initiative)
        {
            if (_engine == null || _engine.IsOver) return null;
            var go = new GameObject("Summoned_" + displayName);
            go.transform.SetParent(transform, false);
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "PlaceholderVisual";
            Destroy(visual.GetComponent<Collider>());
            visual.transform.SetParent(go.transform, false);
            visual.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            visual.transform.localScale = new Vector3(0.6f, 1.0f, 0.6f);
            var mat = _summonMat ?? (_summonMat = new Material(Shader.Find("Standard")) { color = new Color(0.35f, 0.30f, 0.26f) });
            visual.GetComponent<Renderer>().sharedMaterial = mat;
            // 召唤体出生点：触发区中心附近随机偏移
            go.transform.position = transform.position + new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), 0f, UnityEngine.Random.Range(-0.5f, 0.5f));

            var unit = new Combatant
            {
                Id = "S" + _nextSummonIndex,
                DisplayName = displayName,
                IsPlayer = false, EnemyIndex = _nextSummonIndex,
                EnemyHp = hp, EnemyMaxHp = hp,
                InitiativeBase = initiative, SpeedTier = AttackSpeedTier.Standard,
                OutgoingDamage = null, IncomingDamage = null,
            };
            _nextSummonIndex++;
            _units.Add(unit);
            _enemyBodies.Add(go.transform);
            _enemyUnits.Add(unit);
            _flattened.Add(false);
            _engine.AddUnit(unit);
            AttachHealthBar(go.transform, unit);
            return unit;
        }

        private static Material _summonMat;

        // —— 轮末分配（HUD 确认按钮 / 运行时验证共用）——

        public void SubmitRoundEndAllocation(DamageDomain domain, int first, int second)
        {
            if (!_active || _engine == null) return;
            _engine.SubmitAllocation(_playerUnit.Id, domain, first, second);
        }

        public void FinishRoundEnd()
        {
            if (!_active || _engine == null || _engine.CurrentPhase != CombatEngine.Phase.RoundEnd) return;
            if (PendingRoundEnd != null)
                for (int i = 0; i < PendingRoundEnd.Count; i++)
                    _totalTaken += PendingRoundEnd[i].Amount;
            _engine.ResolveRoundEnd();
            PendingRoundEnd = null;
            _hud.HideRoundEnd();
            PumpUntilPlayerInput();
        }

        // 战后收尾（结算面板按钮）：撤离走无奖励路径（不发候选/不进短休，直接回探索）
        public void ContinueAfterCombat()
        {
            if (_engine == null || !_engine.IsOver) return;
            if (_playerUnit != null && !_playerUnit.IsAlive)
            {
                // 倒下（Job10 补）：判负结算已由 HandleDied→SessionFlow.OnLocalPlayerDied 触发，
                // 但战斗 HUD（更高 Canvas）盖在其上——此处关闭战斗 UI 让判负画面可见，并有出路
                _hud.Close();
                return; // 保持停用（HandleDied 已锁移动）
            }
            FreezePlayer(false);
            HideSceneHud(false);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (_hud != null) _hud.Close();
            _finished = true;
            if (_escaped) return; // 撤离：放弃房间奖励与短休（§5.1 撤离=放弃该房）
            if (_victoryEndsMatch)
            {
                // 王座厅终局（Job10 复刻原型 runThrone/表14-3）：B01 击破→撤离仪式 30s 读条（走表，读条期
                // 沙漏归零仍坠塔）——读条完成的胜利结算由 SessionFlow.Tick 收尾（ShowVictory+鼠标解锁在那边）。
                // 玩家此刻已解冻（上方 FreezePlayer(false)+光标锁定），可在读条期内走位。
                SessionFlow.BeginEvacuation();
                return;
            }
            SessionFlow.RegisterRoomReward(3);   // §12.1 房间波次完成→登记三选一候选
            SessionFlow.BeginRoomRest();         // 房间波次完成→公共短休整（§12.1；战斗房口径）
        }

        // —— 内部 ——

        // 回合推进：敌人回合由本类代打，直到轮到玩家 / 进轮末 / 战斗结束
        private void PumpUntilPlayerInput()
        {
            while (true)
            {
                _hud.RefreshAll();
                if (_engine.IsOver) { OnCombatOver(); return; }
                var actor = _engine.CurrentActor;
                if (actor == null)
                {
                    PendingRoundEnd = _engine.BuildRoundEndSummary();
                    _hud.ShowRoundEnd(PendingRoundEnd);
                    return;
                }
                if (actor.IsPlayer) { _hud.ShowActions(); return; }
                DriveEnemyTurn(actor);
            }
        }

        private void DriveEnemyTurn(Combatant enemy)
        {
            MonsterDefinition def;
            if (!_defs.TryGetValue(enemy, out def)) def = null;
            if (def != null && _traits != null)
            {
                _traits.DriveEnemyTurn(enemy, def); // 特性/周期技能/BOSS 行为/攻击本体全在 traits 内完成
            }
            else
            {
                // 无定义（召唤体兜底）：占位攻击 1 点物理
                _engine.EnqueueHit(enemy, _playerUnit, DamageDomain.Body, 1);
                _hud.Log(enemy.DisplayName + " 扑向你（物理 1）");
            }
            _engine.EndCurrentTurn();
        }

        private void OnCombatOver()
        {
            _active = false;
            _finished = true;
            _escaped = _engine.EscapedPlayerId != null;
            PlayerWeaponSlot.CombatLock = false; // 解锁换装（含败线：倒下后无须再锁）
            if (!_escaped && _engine.SwiftClear) SessionFlow.AddTime(GameConfigAsset.Active.swiftClearBonusSeconds, "急速清场"); // §5.1：2 轮内结束→沙漏奖励（撤离不吃）
            bool victory = !_escaped && _playerUnit.IsAlive;
            var enemyNames = new HashSet<string>();
            foreach (var pair in _defs)
                if (pair.Value != null) enemyNames.Add(pair.Value.DisplayName);
            if (_escaped)
                _hud.ShowResult(false, _engine.Round, _totalTaken, false, true); // 撤离：专属文案与"继续"按钮（无奖励路径）
            else
            {
                SessionFlow.LogChronicle((_victoryEndsMatch ? "王座厅" : "房" + (SessionFlow.RoomsCompletedThisFloor + 1)) + "：战斗（"
                    + string.Join("、", enemyNames) + "）" + (victory ? "胜" : "负")); // §17.1 纪要碑
                _hud.ShowResult(victory, _engine.Round, _totalTaken, _engine.SwiftClear);
                _hud.Log(victory ? "战斗胜利" : "你倒下了");
                if (victory) CollectLoot();
            }
            UpdateEnemyVisuals();
        }

        // —— 战利品（§8.7：普通怪掉币带 / 主题掉落 / 精英首杀 +5 / B1 斩杀 7 只 +2）——

        private void CollectLoot()
        {
            int coins = 0;
            int ratKills = 0;
            var droppedItems = new List<ItemDefinition>();
            foreach (var pair in _defs)
            {
                var def = pair.Value;
                if (def == null) continue;
                // 普通怪掉币带（一段 1-2 / 三段 2-3，§8.7；含召唤体无 def 不计）
                coins += GameRandom.Range(def.CoinDropMin, def.CoinDropMax);
                if (def.MonsterId == "E01") ratKills++;
                // 主题掉落（drop_table：E03 蜡人 20% 清心蜡烛 / H02 叛逃修士 50% 低语面具）
                if (_dropTable != null && _dropTable.itemDrops != null)
                    foreach (var row in _dropTable.itemDrops)
                        if (row.monster == def && row.item != null && GameRandom.Roll(100) <= row.chancePercent)
                            droppedItems.Add(row.item);
                // 精英首杀 +5 币（§8.4 首杀奖励；跨局"首杀"以会话为界——demo 单局口径）
                if (def.Kind == MonsterDefinition.Category.Elite && SessionFlow.RegisterEliteFirstKill(def.MonsterId))
                {
                    coins += 5;
                    _hud.Log("精英首杀（" + def.DisplayName + "）：+5 回响币");
                }
            }
            // B1 塔鼠群：斩杀 7 只以上额外掉 2 币（§10.2 表内技能）
            if (ratKills >= 7)
            {
                coins += 2;
                _hud.Log("斩杀七只以上塔鼠：额外抖落 2 枚回响币");
            }
            if (coins > 0)
            {
                SessionFlow.CoinTransfer?.Invoke(coins);
                _hud.Log("拾取回响币 ×" + coins);
            }
            foreach (var item in droppedItems)
            {
                SessionFlow.RewardDeliverer?.Invoke(item);
                _hud.Log("主题掉落：" + item.DisplayName);
            }
        }

        private string FindDisplayName(string unitId)
        {
            foreach (var u in _units) if (u.Id == unitId) return u.DisplayName;
            return "敌人";
        }

        // —— 浮空血条（Job5）：开战绑定到每个敌体；死亡随放倒隐藏 ——
        private void BindHealthBars()
        {
            _healthBars.Clear();
            for (int i = 0; i < _enemyUnits.Count && i < _enemyBodies.Count; i++)
                AttachHealthBar(_enemyBodies[i], _enemyUnits[i]);
        }

        private void AttachHealthBar(Transform body, Combatant unit)
        {
            if (body == null || unit == null) return;
            float topY = 1.6f;
            var renderer = body.GetComponentInChildren<Renderer>();
            if (renderer != null)
            {
                var bounds = renderer.bounds;
                topY = Mathf.Max(0.8f, bounds.size.y); // 占位体 pivot 在中心/底部两种口径都取世界高
            }
            _healthBars.Add(EnemyHealthBar.Attach(body, unit, topY));
        }

        private void UpdateEnemyVisuals()
        {
            for (int i = 0; i < _enemyUnits.Count; i++)
            {
                var unit = _enemyUnits[i];
                var body = _enemyBodies[i];
                if (body == null || unit.IsAlive || _flattened[i]) continue;
                var visual = body.Find("PlaceholderVisual");
                if (visual != null)
                {
                    visual.localRotation = Quaternion.Euler(90f, 0f, 0f); // 放倒
                    visual.localPosition = new Vector3(0f, 0.15f, 0f);
                }
                // 真实模型敌人（Job8 换装）死亡即关闭碰撞体——尸体不得变成堵门的实体墙
                // （2026-10-28 用户实测：第二层怪房击败守门石像卫后，2.17m 宽尸体碰撞箱挡住去东门的走线）
                foreach (var col in body.GetComponentsInChildren<Collider>(true)) col.enabled = false;
                // 死亡消散（2026-10-28 用户要求：打死的怪不留在场上）——尸体淡出下沉后销毁
                StartCoroutine(Dissipate(body));
                _flattened[i] = true;
            }
        }

        // 死亡消散：材质实例化转 Fade → 淡出+缓缓下沉 → 销毁尸体。世界空间血条一并隐藏。
        private System.Collections.IEnumerator Dissipate(Transform body)
        {
            yield return new WaitForSeconds(0.35f); // 击杀反馈：尸体短暂停留
            if (body == null) yield break;
            foreach (var cv in body.GetComponentsInChildren<Canvas>(true)) cv.gameObject.SetActive(false); // 血条先隐
            var renderers = body.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.materials; // 实例化（不污染共享材质）
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat == null || !mat.HasProperty("_Color")) continue;
                    mat.SetFloat("_Mode", 2f); // Fade
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_ZWrite", 0);
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.EnableKeyword("_ALPHABLEND_ON");
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                }
            }
            float t = 0f;
            const float dur = 1.1f;
            while (t < dur && body != null)
            {
                t += Time.unscaledDeltaTime;
                var k = Mathf.Clamp01(t / dur);
                foreach (var r in renderers)
                {
                    if (r == null) continue;
                    foreach (var mat in r.materials)
                    {
                        if (mat == null || !mat.HasProperty("_Color")) continue;
                        var c = mat.color;
                        c.a = 1f - k;
                        mat.color = c;
                    }
                }
                body.position += Vector3.down * (Time.unscaledDeltaTime * 0.5f); // 缓缓下沉
                yield return null;
            }
            if (body != null) Destroy(body.gameObject); // 消散完毕，尸体出場
        }

        private void DisableRealtimeAi(Transform body)
        {
            var ai = body.GetComponent<MonsterBody>();
            if (ai != null && ai.enabled) ai.enabled = false; // 回合制接管，实时追击退位
        }

        // 战斗期间隐藏场景 HUD（旧场景倒计时）：回合制是停表时刻，旧倒计时本就不该继续走。
        // roomLabel 不再由本类翻转——楼层提示已统一为进房横幅（SessionHud，2026-10-28 用户要求），
        // 常驻标签在场景加载时由 SessionHud 隐藏，战斗结束后也不恢复。
        private void HideSceneHud(bool hide)
        {
            if (hide)
            {
                if (_hiddenCountdown == null) _hiddenCountdown = FindObjectOfType<ExplorationCountdown>();
                if (_hiddenCountdown != null) _hiddenCountdown.enabled = false;
            }
            else
            {
                if (_hiddenCountdown != null) _hiddenCountdown.enabled = true;
            }
        }

        private void FreezePlayer(bool freeze)
        {
            if (_playerBody == null) return;
            if (freeze)
            {
                _frozenComponents.Clear();
                _frozenStates.Clear();
                TryFreeze(_playerBody.GetComponent<FirstPersonController>());
                TryFreeze(_playerBody.GetComponent<FirstPersonSprint>());
                TryFreeze(_playerBody.GetComponent<FirstPersonJump>());
                TryFreeze(_playerBody.GetComponent<FirstPersonCrouch>());
            }
            else
            {
                for (int i = 0; i < _frozenComponents.Count && i < _frozenStates.Count; i++)
                {
                    var c = _frozenComponents[i];
                    if (c != null) c.enabled = _frozenStates[i];
                }
                _frozenComponents.Clear();
                _frozenStates.Clear();
            }
        }

        private void TryFreeze(Behaviour component)
        {
            if (component == null || !component.enabled) return;
            _frozenComponents.Add(component);
            _frozenStates.Add(true);
            component.enabled = false;
        }

        // 战斗骰经 GameRandom 单一入口（联机期主机替换 Current 即全链收敛，§2.5/§19）
        private sealed class UnityRandom : ICombatRandom
        {
            public int Roll(int sides)
            {
                return GameRandom.Roll(sides);
            }
        }
    }
}
