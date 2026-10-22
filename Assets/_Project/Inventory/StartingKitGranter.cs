using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using FallTower.Data;
using FallTower.Gameplay;

namespace FallTower.Inventory
{
    // 初始装备发放（V2.0(3) §4.2 初始装备列）：进入对局后首次生成玩家时按所选出身发放武器与道具各一次。
    // 「新对局」边界=回到 Boot/Lobby 场景（层间重生不重复发，项目记忆 2026-10-09）；
    // 边界同时复位背包/武器栏的跨局接力缓存，防止上一局残值泄进新局。
    // 发放清单（_kits）由菜单「FallTower/生成武器与道具表」接线到玩家 prefab——
    // 武器清单为什么不放 RoleDefinition：RoleDefinition 在 Data 程序集，不能引用 Inventory 的 ItemDefinition。
    public class StartingKitGranter : MonoBehaviour
    {
        [Serializable]
        public class Kit
        {
            public int roleIndex;               // 0-13，与 CharacterSelection.SelectedIndex 同基
            public WeaponDefinition weapon;     // null=徒手出身（作家/护士等）
            public ItemDefinition[] items;      // 初始道具（药膏/解谜提示…）
        }

        [SerializeField] private Kit[] _kits;

        private static bool _grantedThisMatch;
        private static bool _hooked;

        // 双路径安装（同 LobbyBootstrap 口径）：BeforeSceneLoad 静态钩管全局边界；Awake 兜底（幂等）
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallMatchBoundaryHook()
        {
            HookBoundary();
        }

        private static void HookBoundary()
        {
            if (_hooked) return;
            _hooked = true;
            _grantedThisMatch = false; // 新 Play 会话 = 新对局
            SceneManager.sceneLoaded += OnSceneLoadedForMatchBoundary;
        }

        private static void OnSceneLoadedForMatchBoundary(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "Boot" && scene.name != "Lobby") return;
            _grantedThisMatch = false;
            PlayerInventory.ResetCarryOver();
            PlayerWeaponSlot.ResetCarry();
        }

        private void Awake()
        {
            HookBoundary();
        }

        private void Start()
        {
            TryGrant(false);
        }

        // 发放入口：Start 自动发放一次；force=true 供运行时验证/正式版 MatchState 重放（同一对局内不重复占用资格）
        public bool TryGrant(bool force)
        {
            if (!force && _grantedThisMatch) return false;
            var kit = FindKit(CharacterSelection.SelectedIndex);
            if (kit == null) return false;
            _grantedThisMatch = true;

            var slot = GetComponent<PlayerWeaponSlot>();
            var inventory = GetComponent<PlayerInventory>();
            string granted = "";

            if (kit.weapon != null && slot != null)
            {
                slot.Equip(kit.weapon);
                granted += kit.weapon.DisplayName + "(" + kit.weapon.Power + "伤·" + FallTower.Data.WeaponDefinition.TierName(kit.weapon.SpeedTier) + ")";
            }

            if (kit.items != null && inventory != null)
            {
                foreach (var item in kit.items)
                {
                    if (item == null) continue;
                    inventory.AddItem(item, 1);
                    granted += (granted.Length > 0 ? "、" : "") + item.DisplayName + "x1";
                }
            }

            if (granted.Length > 0)
                Debug.Log("[Kit] " + (CharacterSelection.HasSelection ? CharacterSelection.SelectedJob : "默认") + " 初始装备发放：" + granted);
            return true;
        }

        private Kit FindKit(int index)
        {
            if (_kits == null || index < 0) return null;
            foreach (var k in _kits)
                if (k != null && k.roleIndex == index) return k;
            return null;
        }
    }
}
