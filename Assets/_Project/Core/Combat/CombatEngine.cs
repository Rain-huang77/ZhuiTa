using System;
using System.Collections.Generic;

namespace FallTower.Core
{
    // 回合制战斗引擎（V2.0(3) §5.1/§5.2.2）：先手混排制 + 伤害入队轮末统一分配。
    // 纯 C#：敌人行为与命中判定由宿主驱动（引擎只管回合推进、伤害入队与轮末结算）；
    // 玩家承伤不即时扣属性——先入物理/精神队列，轮末先逐笔结算护盾，再按域汇总分配（§5.2.2）。
    // 因此"同轮累计致死仍完成已排行动"由队列设计自然成立（玩家死亡只在轮末结算时产生）。
    //
    // 宿主驱动时序（单机 demo 口径）：
    //   BeginCombat → 循环 { CurrentActor：玩家=Submit*；敌人=EnqueueHit/特性效果后 EndCurrentTurn }
    //   → CurrentActor==null 且 Phase==RoundEnd → BuildRoundEndSummary（每轮只调一次，护盾在此结清）
    //   → 逐玩家 SubmitAllocation（不提交=默认均摊）→ ResolveRoundEnd（自动进入下一轮或终局）。
    public sealed class CombatEngine
    {
        public enum Phase { Turn, RoundEnd, Finished }

        public struct QueuedHit
        {
            public string SourceId;   // 伤害来源（战斗记录公示用）
            public DamageDomain Domain;
            public int Amount;       // 防御姿态与目标侧被动减免后的入队值
        }

        public struct PendingSummary
        {
            public string PlayerId;
            public DamageDomain Domain;
            public int Amount;     // 护盾结算后待分配的量
            public int Shielded;   // 本轮护盾吸收合计
        }

        public struct FleeOutcome
        {
            public bool Escaped;
            public string BlockerId; // 追击成功的敌人（失败原因展示用）
        }

        private readonly List<Combatant> _units;
        private readonly ICombatRandom _random;
        private readonly Dictionary<string, List<QueuedHit>> _pendingHits = new Dictionary<string, List<QueuedHit>>();
        private readonly Dictionary<string, int> _pendingBody = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _pendingMind = new Dictionary<string, int>();
        private readonly Dictionary<string, int[]> _allocations = new Dictionary<string, int[]>();
        private List<Combatant> _order = new List<Combatant>();
        private int _orderIndex;

        public int Round { get; private set; }
        public Phase CurrentPhase { get; private set; }
        public bool SwiftClear { get; private set; }        // §5.1 急速清场：2 轮内结束战斗
        public string EscapedPlayerId { get; private set; } // 撤离成功者
        public IReadOnlyList<Combatant> Units => _units;
        public IReadOnlyList<Combatant> CurrentOrder => _order;
        public bool IsOver => CurrentPhase == Phase.Finished;

        // 动态入场（召唤 §8.3 疾行呼叫 / 死亡分裂 §8.2 散烬）：加入单位池，自下一轮起参与先手排序
        // （不占当前轮位次——"入场"语义=下轮就位；当前轮剩余行动照常完成）
        public void AddUnit(Combatant unit)
        {
            if (unit == null || _units.Contains(unit) || CurrentPhase == Phase.Finished) return;
            _units.Add(unit);
        }

        public CombatEngine(IList<Combatant> units, ICombatRandom random)
        {
            _units = units != null ? new List<Combatant>(units) : new List<Combatant>();
            _random = random;
        }

        // —— 生命周期 ——

        public void BeginCombat()
        {
            Round = 1;
            CurrentPhase = Phase.Turn;
            SwiftClear = false;
            EscapedPlayerId = null;
            _pendingHits.Clear();
            _pendingBody.Clear();
            _pendingMind.Clear();
            _allocations.Clear();
            foreach (var u in _units) { u.Defending = false; u.Fled = false; }
            BuildOrder();
        }

        public Combatant CurrentActor
        {
            get
            {
                if (CurrentPhase != Phase.Turn) return null;
                SkipFallen();
                return _orderIndex < _order.Count ? _order[_orderIndex] : null;
            }
        }

        // 当前行动者行动完毕（敌人行为由宿主驱动后调用；玩家 Submit* 内部自动调用）
        public void EndCurrentTurn()
        {
            if (CurrentPhase != Phase.Turn) return;
            _orderIndex++;
            SkipFallen();
            if (_orderIndex >= _order.Count) CurrentPhase = Phase.RoundEnd;
        }

        private void SkipFallen()
        {
            while (_orderIndex < _order.Count && (!_order[_orderIndex].IsAlive || _order[_orderIndex].Fled))
                _orderIndex++;
            // 束缚（织网等）在被跳过的瞬间消耗：一回合语义与先后手无关（敌先手=当轮生效、敌后手=下轮生效）
            if (_orderIndex < _order.Count && _order[_orderIndex].Stunned)
            {
                _order[_orderIndex].Stunned = false;
                _orderIndex++;
            }
        }

        // —— 先手混排（§5.1）——

        // 第一轮：最快档必排最前、慢档必排最后（多人满足时之间按先手值）；
        // 迟缓者恒垫底且在慢档之后（弱化优先于攻速档）。第 2 轮起攻速档失效、纯按先手值。
        // 同值：玩家先于敌人 → "快"档先于标准 → 玩家按队伍序 / 敌人按编号序。
        private void BuildOrder()
        {
            _orderIndex = 0;
            _order = new List<Combatant>();
            var alive = _units.FindAll(u => u.IsAlive && !u.Fled);
            var fastest = alive.FindAll(u => Round == 1 && u.SpeedTier == AttackSpeedTier.Fastest);
            var slowed = alive.FindAll(u => u.Slowed);
            var slow = alive.FindAll(u => Round == 1 && u.SpeedTier == AttackSpeedTier.Slow && !u.Slowed);
            var middle = new List<Combatant>();
            foreach (var u in alive)
                if (!fastest.Contains(u) && !slowed.Contains(u) && !slow.Contains(u))
                    middle.Add(u);
            SortWithinGroup(fastest);
            SortWithinGroup(middle);
            SortWithinGroup(slow);
            SortWithinGroup(slowed);
            _order.AddRange(fastest);
            _order.AddRange(middle);
            _order.AddRange(slow);
            _order.AddRange(slowed);
        }

        private void SortWithinGroup(List<Combatant> group)
        {
            group.Sort((a, b) =>
            {
                int va = EffectiveInitiative(a), vb = EffectiveInitiative(b);
                if (va != vb) return vb.CompareTo(va);
                if (a.IsPlayer != b.IsPlayer) return a.IsPlayer ? -1 : 1;
                int ta = TierRank(a.SpeedTier), tb = TierRank(b.SpeedTier);
                if (ta != tb) return ta.CompareTo(tb);
                int ia = a.IsPlayer ? a.TeamOrder : a.EnemyIndex;
                int ib = b.IsPlayer ? b.TeamOrder : b.EnemyIndex;
                return ia.CompareTo(ib);
            });
        }

        private static int TierRank(AttackSpeedTier tier)
        {
            switch (tier)
            {
                case AttackSpeedTier.Fastest: return 0;
                case AttackSpeedTier.Fast: return 1;
                case AttackSpeedTier.Slow: return 3;
                default: return 2; // Standard 与 Legendary 同档（+20% 走先手值 +1，不入档位排序）
            }
        }

        public int EffectiveInitiative(Combatant unit)
        {
            int value = (unit.IsPlayer && unit.Attributes != null
                ? unit.Attributes.Get(AttributeKind.Agility)
                : unit.InitiativeBase) + unit.InitiativeBonus;
            if (unit.SpeedTier == AttackSpeedTier.Legendary) value += 1; // 攻速 +20%：每轮生效
            return value;
        }

        // —— 玩家行动（§5.1 行动菜单：攻击 / 道具 / 防御姿态；撤离见 SubmitPlayerFlee）——

        // 攻击：物理 = 武器威力 + 当前力量修正 + 强化 + 词条（DamageMath）。
        // 对敌人直接扣 HP（敌人无"轮末分配"环节）；对玩家的伤害同样入队（亮牌场景，轮末统一结算）。
        public int SubmitPlayerAttack(Combatant target, int traitBonus = 0)
        {
            var actor = CurrentActor;
            if (actor == null || !actor.IsPlayer || target == null || !target.IsAlive || target.Fled) return 0;
            int raw = DamageMath.Physical(actor.WeaponPower,
                actor.Attributes.Get(AttributeKind.Strength), actor.Enhancement,
                actor.TraitDamageBonus + traitBonus);
            int damage = ApplyIncoming(target, actor, ApplyOutgoing(actor, target, raw));
            if (damage < 0) damage = 0;
            if (target.IsPlayer)
                EnqueueHit(actor, target, DamageDomain.Body, damage);
            else
            {
                target.EnemyHp -= damage;
                if (target.EnemyHp <= 0)
                {
                    target.EnemyHp = 0;
                    if (target.OnDied != null) target.OnDied(target); // 死亡触发（崩解/散烬/融蜡等宿主行为）
                }
            }
            EndCurrentTurn();
            CheckCombatOver();
            return damage;
        }

        // 防御姿态：本回合受到的伤害 −1（可为 0，§5.1）；轮末结算后自动解除
        public void SubmitPlayerDefend()
        {
            var actor = CurrentActor;
            if (actor == null || !actor.IsPlayer) return;
            actor.Defending = true;
            EndCurrentTurn();
        }

        // 道具行动（§7.1 主动道具消耗 1 次行动）：效果由宿主先行施加，此处只登记行动占用
        public void SubmitPlayerItem()
        {
            var actor = CurrentActor;
            if (actor == null || !actor.IsPlayer) return;
            EndCurrentTurn();
        }

        // 撤离战斗（§5.1）：耗 1 回合；每个存活敌人做追击检定（敌失败=脱离成功）。
        // 平分算敌人检定失败（对玩家友好口径；正式版随遥测复调）。
        public FleeOutcome SubmitPlayerFlee()
        {
            var actor = CurrentActor;
            var outcome = new FleeOutcome { Escaped = true };
            if (actor == null || !actor.IsPlayer) { outcome.Escaped = false; return outcome; }
            int playerScore = EffectiveInitiative(actor) + RollDie();
            foreach (var enemy in _units)
            {
                if (enemy.IsPlayer || !enemy.IsAlive) continue;
                int enemyScore = enemy.InitiativeBase + enemy.InitiativeBonus + RollDie();
                if (enemyScore > playerScore)
                {
                    outcome.Escaped = false;
                    outcome.BlockerId = enemy.Id;
                    break;
                }
            }
            if (outcome.Escaped)
            {
                actor.Fled = true;
                if (EscapedPlayerId == null) EscapedPlayerId = actor.Id;
            }
            EndCurrentTurn();
            if (outcome.Escaped) CheckCombatOver();
            return outcome;
        }

        private int RollDie()
        {
            return _random != null ? _random.Roll(6) : 3;
        }

        // —— 敌方命中入队（§5.2.2）——

        // 宿主判定命中后调用：敌方输出钩子（链合/眼红等）→ 防御姿态 −1（可为 0）→ 目标侧被动钩子 → 入队等轮末。
        // 属性扣减与死亡判定全部推迟到 ResolveRoundEnd。
        public void EnqueueHit(Combatant source, Combatant target, DamageDomain domain, int amount)
        {
            if (target == null || !target.IsPlayer || amount <= 0 || !target.IsAlive) return;
            amount = ApplyOutgoing(source, target, amount); // 敌→玩家伤害同样过来源输出钩子（§8 特性加伤）
            if (amount <= 0) return;
            int reduced = target.Defending ? amount - 1 : amount; // −1，可为 0
            reduced = ApplyIncoming(target, source, reduced);
            if (reduced < 0) reduced = 0;
            if (!_pendingHits.TryGetValue(target.Id, out var list))
                _pendingHits[target.Id] = list = new List<QueuedHit>();
            list.Add(new QueuedHit { SourceId = source != null ? source.Id : null, Domain = domain, Amount = reduced });
        }

        // —— 轮末结算（§5.2.2：先护盾逐笔、再按域汇总分配、确认后同时扣除）——

        // 每轮只调一次：护盾按命中顺序逐笔结清（"下一次受击"充能语义），余量按域汇总成待分配量。
        public List<PendingSummary> BuildRoundEndSummary()
        {
            _pendingBody.Clear();
            _pendingMind.Clear();
            var summaries = new List<PendingSummary>();
            foreach (var pair in _pendingHits)
            {
                var player = FindUnit(pair.Key);
                if (player == null || player.Attributes == null) continue;
                int shieldedTotal = 0, body = 0, mind = 0;
                foreach (var hit in pair.Value)
                {
                    int shielded = player.Attributes.ConsumeShield(hit.Amount);
                    shieldedTotal += shielded;
                    int remainder = hit.Amount - shielded;
                    if (hit.Domain == DamageDomain.Body) body += remainder;
                    else mind += remainder;
                }
                if (body > 0)
                {
                    _pendingBody[pair.Key] = body;
                    summaries.Add(new PendingSummary { PlayerId = pair.Key, Domain = DamageDomain.Body, Amount = body, Shielded = shieldedTotal });
                }
                if (mind > 0)
                {
                    _pendingMind[pair.Key] = mind;
                    summaries.Add(new PendingSummary { PlayerId = pair.Key, Domain = DamageDomain.Mind, Amount = mind, Shielded = shieldedTotal });
                }
            }
            return summaries;
        }

        // 分配提交：把某域的待结算量在域内两项间拆分；不提交则轮末按默认均摊
        public void SubmitAllocation(string playerId, DamageDomain domain, int first, int second)
        {
            if (first < 0 || second < 0) return;
            _allocations[AllocationKey(playerId, domain)] = new[] { first, second };
        }

        public bool AllocationSubmitted(string playerId, DamageDomain domain)
        {
            return _allocations.ContainsKey(AllocationKey(playerId, domain));
        }

        // 全员确认后统一扣除：护盾已在汇总阶段结清（consumeShield:false 防二次消耗），
        // 扣完判弱化/死亡（PlayerAttributes 内部），清姿态与队列，重排下一轮先手。
        // 封蜡（G03）：被标记玩家本轮无视已提交分配、强制均摊。
        public void ResolveRoundEnd()
        {
            if (CurrentPhase != Phase.RoundEnd) return;
            foreach (var pair in _pendingBody)
            {
                var player = FindUnit(pair.Key);
                if (player == null) continue;
                int[] bodyAlloc = player.ForceEvenSplit ? null
                    : (_allocations.TryGetValue(AllocationKey(pair.Key, DamageDomain.Body), out var ba) ? ba : null);
                player.Attributes.ApplyDamage(DamageDomain.Body, pair.Value, bodyAlloc, consumeShield: false);
            }
            foreach (var pair in _pendingMind)
            {
                var player = FindUnit(pair.Key);
                if (player == null) continue;
                int[] mindAlloc = player.ForceEvenSplit ? null
                    : (_allocations.TryGetValue(AllocationKey(pair.Key, DamageDomain.Mind), out var ma) ? ma : null);
                player.Attributes.ApplyDamage(DamageDomain.Mind, pair.Value, mindAlloc, consumeShield: false);
            }
            _pendingHits.Clear();
            _pendingBody.Clear();
            _pendingMind.Clear();
            _allocations.Clear();
            foreach (var u in _units) u.Defending = false; // 束缚改在被跳过时消耗（见 SkipFallen），此处不清
            CheckCombatOver();
            if (CurrentPhase != Phase.Finished)
            {
                Round++;
                CurrentPhase = Phase.Turn;
                BuildOrder();
            }
        }

        // —— 内部 ——

        private static string AllocationKey(string playerId, DamageDomain domain)
        {
            return playerId + ":" + (domain == DamageDomain.Body ? "B" : "M");
        }

        private Combatant FindUnit(string id)
        {
            foreach (var u in _units) if (u.Id == id) return u;
            return null;
        }

        private static int ApplyOutgoing(Combatant source, Combatant target, int amount)
        {
            return source.OutgoingDamage != null ? source.OutgoingDamage(target, amount) : amount;
        }

        private static int ApplyIncoming(Combatant target, Combatant source, int amount)
        {
            return target.IncomingDamage != null ? target.IncomingDamage(source, amount) : amount;
        }

        private void CheckCombatOver()
        {
            if (CurrentPhase == Phase.Finished) return;
            bool anyEnemy = false, anyPlayer = false;
            foreach (var u in _units)
            {
                if (!u.IsAlive || u.Fled) continue;
                if (u.IsPlayer) anyPlayer = true;
                else anyEnemy = true;
            }
            if (!anyEnemy)
            {
                if (Round <= 2) SwiftClear = true; // 急速清场：2 轮内打完（§5.1）
                CurrentPhase = Phase.Finished;
            }
            else if (!anyPlayer)
            {
                CurrentPhase = Phase.Finished;
            }
        }
    }
}
