using System.Collections.Generic;
using UnityEngine;
using FallTower.Core;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 怪物实体（实时灰盒）：感知→追击→攻击的骨架 + 特性技能的可实时化子集。
    // 挂在怪物预制体上（数值表驱动，DEVELOPMENT §4 关卡内容 prefab 化 + 数据表注册）；
    // 正式回合制战斗（§5.1 先手混排）接入后，本类退位为战场表现层，行动结算迁往 Core。
    // 既有代码冻结（DEVELOPMENT §3）：攻击只调 PlayerAttributesBody 的公共入口，不改玩家任何既有脚本。
    [RequireComponent(typeof(CharacterController))]
    public class MonsterBody : MonoBehaviour
    {
        [SerializeField] private MonsterDefinition _definition;
        [SerializeField] private Renderer _visual; // 预制体占位胶囊；为空时取子渲染器（运行时染色）

        // —— 全场登记（禁 Find 红线的显式注册通路，DEVELOPMENT §3）：崩解/祷言/链合/盾墙的邻域查询走这里
        private static readonly List<MonsterBody> _live = new List<MonsterBody>();
        public static IReadOnlyList<MonsterBody> Live => _live;

        // 战利品出口：MonsterLootBinder（Inventory 层）订阅后转交 PlayerInventory，避免程序集循环依赖
        public static event System.Action<int> LootDropped;

        private CharacterController _controller;
        private PlayerAttributesBody _player;
        private float _cooldownTimer;
        private int _attackCount;
        private int _physHitsTaken;
        private int _armorLayers;
        private bool _firstPhysicalTaken;
        private bool _firstSpiritualNegated;
        private bool _lastStandUsed;
        private bool _dead;
        private bool _isOffspring;
        private int _offspringHp;
        private int _hp;

        public MonsterDefinition Definition => _definition;
        public int CurrentHp => _hp;
        public bool IsDead => _dead;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
        }

        private void OnEnable() { _live.Add(this); }

        private void OnDisable() { _live.Remove(this); }

        private void Start()
        {
            if (_definition == null)
            {
                Debug.LogError("[Monster] 缺少 MonsterDefinition——预制体未配置数值表，本实体停用（运行菜单 FallTower/生成属性与怪物数值表 重新生成）");
                enabled = false;
                return;
            }
            _hp = _isOffspring ? _offspringHp : _definition.MaxHp; // 余烬（散烬分裂体）生 1，见 Die()
            TintVisual();
        }

        // 灰盒移动逻辑：CharacterController 手动重力（-20 与玩家控制器一致，属物理常量而非设计数值）；
        // Update 内零堆分配——无 LINQ/闭包/字符串，事件级方法里的日志分配不受此限。
        private void Update()
        {
            if (_definition == null || _dead) return;

            if (_player == null) _player = PlayerAttributesBody.Latest; // Unity 假空：玩家销毁后自动重取
            Vector3 velocity = Vector3.down * 20f;

            bool playerPresent = _player != null && _player.HasAttributes && !_player.IsDead;
            if (playerPresent)
            {
                Vector3 toPlayer = _player.transform.position - transform.position;
                toPlayer.y = 0f;
                float dist = toPlayer.magnitude;

                if (dist <= _definition.SenseRadius)
                {
                    if (dist > _definition.AttackRange)
                    {
                        velocity += toPlayer / dist * _definition.MoveSpeed; // 单位化 × 速度，结构体无分配
                        transform.rotation = Quaternion.LookRotation(toPlayer);
                    }
                    if (_cooldownTimer <= 0f && dist <= _definition.AttackRange)
                    {
                        AttackPlayer();
                        _cooldownTimer = EffectiveCooldown();
                    }
                }
            }
            _cooldownTimer -= Time.deltaTime;
            if (_controller != null) _controller.Move(velocity * Time.deltaTime);
        }

        // —— 对外结算口（未来的玩家攻击/回合制伤害都走这里）——

        // 精神伤害对怪物无效（§5.2）；敌对人类与精英可被精神伤击溃（§5.4）
        public void TakeDamage(int amount, bool isPhysical)
        {
            if (_dead || _definition == null || amount <= 0) return;

            if (!isPhysical)
            {
                if (_definition.Kind == MonsterDefinition.Category.Monster)
                {
                    Debug.Log("[Monster] " + _definition.DisplayName + " 免疫精神伤害（§5.2 怪物类）");
                    return;
                }
                // 蜡面（H07）：第一次受到的精神伤害完全无效，吸收后蜡面碎裂
                if (_definition.NegateFirstSpiritualHit && !_firstSpiritualNegated)
                {
                    _firstSpiritualNegated = true;
                    Debug.Log("[Monster] " + _definition.DisplayName + " 的蜡面吸收了首次精神伤害（已碎裂）");
                    return;
                }
            }
            else
            {
                // 蜡壳（E03）：首次物理 −N，一次性、可减到 0
                if (!_firstPhysicalTaken && (_definition.Traits & MonsterDefinition.TraitFlags.WaxShell) != 0)
                {
                    _firstPhysicalTaken = true;
                    amount -= _definition.FirstHitPhysicalReduction;
                }
                // 石壳（E02）：恒定物理减伤（B4 破盾前减伤 2）
                if ((_definition.Traits & MonsterDefinition.TraitFlags.StoneShell) != 0)
                    amount -= _definition.FlatPhysicalReduction;
                // 蜡甲（E12）：按现有层数减伤，再按受击次数累层（"下次物理伤害 −1"= 层在受击后生效）
                if ((_definition.Traits & MonsterDefinition.TraitFlags.ArmorLayers) != 0)
                {
                    amount -= _armorLayers;
                    if (_definition.ArmorHitsPerLayer > 0 && _armorLayers < _definition.ArmorMaxLayers)
                    {
                        _physHitsTaken++;
                        if (_physHitsTaken % _definition.ArmorHitsPerLayer == 0) _armorLayers++;
                    }
                }
                // 盾墙（H08）：邻域有其他敌人时物理减伤
                if ((_definition.Traits & MonsterDefinition.TraitFlags.AllyGuard) != 0 &&
                    CountAnyNeighbor(_definition.TraitRadius) > 0)
                    amount -= _definition.AllyGuardReduction;

                // 持续型护甲（石壳/蜡甲/盾墙）单次至少 1，防"零伤无敌墙"；一次性蜡壳可减到 0
                bool persistentArmor = (_definition.Traits & (MonsterDefinition.TraitFlags.StoneShell
                    | MonsterDefinition.TraitFlags.ArmorLayers | MonsterDefinition.TraitFlags.AllyGuard)) != 0;
                if (persistentArmor && amount < 1) amount = 1;
                if (amount < 0) amount = 0;
            }

            _hp -= amount;
            Debug.Log("[Monster] " + _definition.DisplayName + " 受 " + amount + " 点伤害，剩 " + _hp + "/" + _definition.MaxHp);
            if (_hp > 0) return;

            // 躲债（H04）：每场一次，受到致命伤时保留 N 点生命
            if (!_lastStandUsed && _definition.LastStandHp > 0)
            {
                _lastStandUsed = true;
                _hp = _definition.LastStandHp;
                Debug.Log("[Monster] " + _definition.DisplayName + " 躲债生效：保留 " + _hp + " 点生命（每场一次）");
                return;
            }
            Die();
        }

        public void Heal(int amount)
        {
            if (_dead || _definition == null || amount <= 0) return;
            int healed = _hp + amount;
            _hp = healed < _definition.MaxHp ? healed : _definition.MaxHp;
        }

        // 散烬（E06）分裂出的余烬入口：Instantiate 后立刻调用（先于 Start 生效）
        public void InitOffspring(int hp)
        {
            _isOffspring = true;
            _offspringHp = hp;
            _attackCount = 0;
            _physHitsTaken = 0;
            _armorLayers = 0;
            _lastStandUsed = false;
        }

        // —— 内部行为 ——

        private void AttackPlayer()
        {
            _attackCount++;

            // 副伤害周期（H01 每 3 击一发精 1；H05 物2/精1 交替 = 每 2 击）
            bool useSecondary = _definition.SecondaryEveryNAttacks > 0 &&
                _attackCount % _definition.SecondaryEveryNAttacks == 0;
            var type = useSecondary ? _definition.SecondaryDamageKind : _definition.DamageKind;
            int amount = useSecondary ? _definition.SecondaryDamageAmount : _definition.DamageAmount;

            // 链合（E07）：邻域有同类时加伤
            if ((_definition.Traits & MonsterDefinition.TraitFlags.PackBond) != 0 &&
                CountSameDefinitionNeighbor(_definition.TraitRadius) > 0)
                amount += _definition.PackBondBonusDamage;

            // 眼红（H01）：生命低于阈值时加伤
            if ((_definition.Traits & MonsterDefinition.TraitFlags.Enrage) != 0 &&
                _hp * 100 < _definition.MaxHp * _definition.EnrageHealthPercent)
                amount += _definition.EnrageBonusDamage;

            var domain = type == MonsterDefinition.DamageType.Physical ? DamageDomain.Body : DamageDomain.Mind;
            var result = _player.ApplyDamage(domain, amount);
            Debug.Log("[Monster] " + _definition.DisplayName + " 攻击 → " + domain + "域 "
                + result.Absorbed + " 点（请求 " + result.Requested + "）");

            // 咏叹（H05）：每 N 击对范围内玩家补一发精神伤（回合制原义"对全队"，灰盒按范围内目标）
            if ((_definition.Traits & MonsterDefinition.TraitFlags.AoePulse) != 0 &&
                _definition.AoeEveryNAttacks > 0 &&
                _attackCount % _definition.AoeEveryNAttacks == 0)
            {
                _player.ApplyDamage(DamageDomain.Mind, _definition.AoeDamage);
            }

            // 祷言（H02）：每 N 击为邻域其他敌人回血
            if ((_definition.Traits & MonsterDefinition.TraitFlags.AllyHeal) != 0 &&
                _definition.AllyHealEveryNAttacks > 0 &&
                _attackCount % _definition.AllyHealEveryNAttacks == 0)
            {
                HealNeighbors(_definition.TraitRadius, _definition.AllyHealAmount);
            }
        }

        // 成群（E01）：每只邻伴缩短攻击间隔；总降幅钳 60% 是防鼠海零帧的护栏，非设计数值
        private float EffectiveCooldown()
        {
            float cd = _definition.AttackCooldown;
            if ((_definition.Traits & MonsterDefinition.TraitFlags.Swarm) != 0)
            {
                int allies = CountSameDefinitionNeighbor(_definition.TraitRadius);
                float reduction = cd * 0.01f * _definition.SwarmCooldownReductionPercent * allies;
                float maxReduction = cd * 0.6f;
                if (reduction > maxReduction) reduction = maxReduction;
                cd -= reduction;
            }
            return cd;
        }

        private void Die()
        {
            if (_dead) return;
            _dead = true;

            // 崩解（E13）：死亡爆炸，范围内物理 N——"含敌方单位"= 其他怪也吃（连锁可引爆下一只傀儡）
            if ((_definition.Traits & MonsterDefinition.TraitFlags.DeathBurst) != 0 && _definition.DeathBurstDamage > 0)
            {
                var snapshot = new List<MonsterBody>(_live); // 事件级快照：嵌套 Die 会同步增删 _live，直接遍历会踩空
                for (int i = 0; i < snapshot.Count; i++)
                {
                    var other = snapshot[i];
                    if (other == null || other == this || other._dead) continue;
                    if (FlatDistanceTo(other.transform.position) <= _definition.DeathBurstRadius)
                        other.TakeDamage(_definition.DeathBurstDamage, true);
                }
                if (_player != null && _player.HasAttributes && !_player.IsDead &&
                    FlatDistanceTo(_player.transform.position) <= _definition.DeathBurstRadius)
                    _player.ApplyDamage(DamageDomain.Body, _definition.DeathBurstDamage);
            }

            // 散烬（E06）：死亡分裂 N 只余烬（生 1；余烬自身不再分裂——"最多分裂一次"）
            if ((_definition.Traits & MonsterDefinition.TraitFlags.DeathSplit) != 0 &&
                !_isOffspring && _definition.DeathSplitCount > 0)
            {
                for (int i = 0; i < _definition.DeathSplitCount; i++)
                {
                    var clone = Instantiate(gameObject, transform.position + Vector3.right * i, transform.rotation);
                    var body = clone.GetComponent<MonsterBody>();
                    if (body != null) body.InitOffspring(1);
                }
            }

            // 掉落（§8.7 回响币掉落带）——对局经济随机已收口 GameRandom 单一入口（DEVELOPMENT §2.5）；
            // 联机期由主机权威实现替换 Current，客户端不经此掷骰。
            if (!_isOffspring)
            {
                int coins = GameRandom.Range(_definition.CoinDropMin, _definition.CoinDropMax);
                if (coins > 0) LootDropped?.Invoke(coins);
            }

            Debug.Log("[Monster] " + _definition.DisplayName + "（" + _definition.MonsterId + "）倒下");
            Destroy(gameObject);
        }

        private void HealNeighbors(float radius, int amount)
        {
            var snapshot = new List<MonsterBody>(_live);
            for (int i = 0; i < snapshot.Count; i++)
            {
                var other = snapshot[i];
                if (other == null || other == this || other._dead) continue;
                if (FlatDistanceTo(other.transform.position) <= radius) other.Heal(amount);
            }
        }

        private int CountSameDefinitionNeighbor(float radius)
        {
            int count = 0;
            for (int i = 0; i < _live.Count; i++)
            {
                var other = _live[i];
                if (other == null || other == this || other._dead) continue;
                if (other._definition != _definition) continue;
                if (FlatDistanceTo(other.transform.position) <= radius) count++;
            }
            return count;
        }

        private int CountAnyNeighbor(float radius)
        {
            int count = 0;
            for (int i = 0; i < _live.Count; i++)
            {
                var other = _live[i];
                if (other == null || other == this || other._dead) continue;
                if (FlatDistanceTo(other.transform.position) <= radius) count++;
            }
            return count;
        }

        private float FlatDistanceTo(Vector3 position)
        {
            var d = position - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        // 灰盒染色（同 ProceduralPlayerBody 的运行时材质口径：无资产文件，删组件即清理）：
        // 类别即配色——怪物石灰、敌对人类血锈红、精英紫黑（项目色板 §18.1）。
        private void TintVisual()
        {
            if (_visual == null) _visual = GetComponentInChildren<Renderer>();
            if (_visual == null) return;

            Color color;
            if (_definition.Kind == MonsterDefinition.Category.HostileHuman)
                color = new Color(0.54f, 0.18f, 0.17f); // 血锈红 #8a2f2b
            else if (_definition.Kind == MonsterDefinition.Category.Elite)
                color = new Color(0.36f, 0.20f, 0.48f);
            else
                color = new Color(0.45f, 0.45f, 0.48f);

            string[] shaderNames = { "Legacy Shaders/Diffuse", "Universal Render Pipeline/Lit", "Standard" };
            foreach (var shaderName in shaderNames)
            {
                var shader = Shader.Find(shaderName);
                if (shader == null) continue;
                var material = new Material(shader);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                else material.SetColor("_Color", color);
                _visual.material = material;
                return;
            }
        }
    }
}
