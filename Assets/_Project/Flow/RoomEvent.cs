using System;
using UnityEngine;
using FallTower.Data;

namespace FallTower.Gameplay
{
    // 房间事件点（V2.0(3) §10）：玩家入触发区按 E 打开事件面板；结算完成→事件完成（Job7 在此挂房间结算）。
    // 战斗事件：方案=迎战（拉起同房间预摆的 CombatEncounter）；非战斗事件走 EventPanel 直接结算。
    // 一次事件默认只做一次（_done）；多人版由网络层扩展归属与表决。
    public class RoomEvent : MonoBehaviour
    {
        [SerializeField] private EventDefinition _event;
        [SerializeField] private CombatEncounter _combatEncounter; // 战斗事件引用（可空）
        [SerializeField] private bool _repeatable = false;          // 交易类可重复（demo 预留）

        private bool _done;
        private bool _restGranted; // 休整+房间奖励每房只发一次（可重复交易点二刷不重发，§12.1）
        private bool _playerInside;

        public EventDefinition Event => _event;
        public bool Done => _done;

        private void OnTriggerEnter(Collider other)
        {
            if ((other as CharacterController) != null) _playerInside = true;
        }

        private void OnTriggerExit(Collider other)
        {
            if ((other as CharacterController) != null) _playerInside = false;
        }

        private void Update()
        {
            if (_playerInside && !_done && !EventPanel.IsOpen && Input.GetKeyDown(KeyCode.E)) Open();
        }

        public void Open()
        {
            if (_done || _event == null) return;
            // 每局限次（§10.6 E7 每局 1 次 / §10.7 R2 每局 2 次，文案口径）：用尽后再交互只出提示面板
            if (SessionFlow.EventExhausted(_event))
            {
                EventPanel.ShowInfo(_event.DisplayName, "偃旗息鼓",
                    string.IsNullOrEmpty(_event.ExhaustedText) ? "这一局，它不会再为你所用。" : _event.ExhaustedText,
                    null);
                return;
            }
            if (_event.Kind == EventDefinition.EventKind.Combat)
            {
                EventPanel.ShowCombat(_event, _combatEncounter, MarkDone);
                return;
            }
            EventPanel.Show(_event, MarkDone, null);
        }

        private void MarkDone()
        {
            _done = !_repeatable;
            SessionFlow.RegisterEventUse(_event); // 成功结算计 1 次（MaxUsesPerMatch=0 的事件计数无副作用）
            // 战斗房的短休整由 CombatEncounter.ContinueAfterCombat 在战胜后驱动（战斗期必须走表，开打即停表是时序 bug）；
            // 非战斗事件完成即进短休 + 登记三选一奖励 + 入纪要（§12.1/§17.1，Job7 房间结算统一接管）
            if (_event != null && _event.Kind != EventDefinition.EventKind.Combat && !_restGranted)
            {
                _restGranted = true;
                SessionFlow.RegisterRoomReward(3);
                SessionFlow.LogChronicle("房" + (SessionFlow.RoomsCompletedThisFloor + 1) + "："
                    + EventDefinition.KindName(_event.Kind) + "（" + _event.DisplayName + "）");
                SessionFlow.BeginRoomRest();
            }
        }
    }
}
