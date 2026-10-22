using UnityEngine;
using UnityEngine.UI;
using FallTower.Core;

namespace FallTower.Gameplay
{
    // 敌人浮空血条（Job5）：世界空间 Canvas 挂敌人头顶、LateUpdate 逐帧朝向相机（billboard）并按
    // Combatant.EnemyHp 实时刷新——回合制无逐帧驱动主循环，血条自刷新最可靠（同 CombatHud 运行时构建口径）。
    // 条形底+血条+迟滞不透明度：满血半透明、受伤后加亮数秒（受击反馈）。死亡随敌体放倒（放倒后隐藏）。
    public class EnemyHealthBar : MonoBehaviour
    {
        private Combatant _unit;
        private Transform _billboard;   // Canvas（朝向相机）
        private Image _fill;
        private float _highlightUntil;

        public static EnemyHealthBar Attach(Transform enemyBody, Combatant unit, float bodyTopY)
        {
            var go = new GameObject("EnemyHealthBar");
            go.transform.SetParent(enemyBody, false);
            go.transform.localPosition = new Vector3(0f, bodyTopY + 0.35f, 0f);
            var bar = go.AddComponent<EnemyHealthBar>();
            bar._unit = unit;
            bar.Build();
            return bar;
        }

        private void Build()
        {
            var canvasGo = new GameObject("BarCanvas");
            _billboard = canvasGo.transform;
            _billboard.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = canvasGo.GetComponent<RectTransform>(); // Canvas 自带 RectTransform，不可重复 Add
            rect.sizeDelta = new Vector2(1.4f, 0.16f);
            rect.localScale = new Vector3(0.01f, 0.01f, 0.01f); // 世界空间 1.4×0.16m

            var bg = NewRect("BG", _billboard);
            Stretch(bg);
            var bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.color = new Color(0.05f, 0.04f, 0.06f, 0.85f);

            var fillRect = NewRect("Fill", bg);
            fillRect.anchorMin = new Vector2(0f, 0f);
            fillRect.anchorMax = new Vector2(1f, 1f);
            fillRect.pivot = new Vector2(0f, 0.5f);
            fillRect.offsetMin = new Vector2(0.02f, 0.02f);
            fillRect.offsetMax = new Vector2(-0.02f, -0.02f);
            _fill = fillRect.gameObject.AddComponent<Image>();
            _fill.color = new Color(0.74f, 0.24f, 0.18f, 0.92f); // 血锈红（风格锚 §2）
            _fill.type = Image.Type.Filled;
            _fill.fillMethod = Image.FillMethod.Horizontal;
        }

        private void LateUpdate()
        {
            // 防御：宿主敌体/Canvas 被销毁即自禁用（场景重载/清理期不再刷异常——_billboard 走 Unity fake-null 比对）
            if (_unit == null || _billboard == null || Camera.main == null) { enabled = false; return; }
            // billboard：面朝主相机（世界空间 Canvas 反向对齐）
            var dir = transform.position - Camera.main.transform.position;
            if (dir.sqrMagnitude > 0.0001f) _billboard.rotation = Quaternion.LookRotation(dir);            // 实时按 HP 刷新（含死亡清零；放倒的敌体隐藏）
            float ratio = _unit.EnemyMaxHp > 0 ? Mathf.Clamp01((float)_unit.EnemyHp / _unit.EnemyMaxHp) : 0f;
            if (_fill.fillAmount != ratio) { _highlightUntil = Time.unscaledTime + 1.5f; }
            _fill.fillAmount = ratio;
            bool show = _unit.IsAlive || ratio > 0f;
            _billboard.gameObject.SetActive(show);
            // 受击反馈：受击后 1.5 秒加亮
            var c = _fill.color;
            float target = Time.unscaledTime < _highlightUntil ? 1f : 0.72f;
            _fill.color = new Color(c.r, c.g, c.b, target);
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
