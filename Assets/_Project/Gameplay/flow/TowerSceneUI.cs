using TMPro;
using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

namespace FallTower.Gameplay
{
    /// <summary>
    /// 场景内 UI 汇总入口。把过渡、倒计时和已有背包/暂停 Canvas 拖到这里，
    /// 方便在 Hierarchy 中逐场景调试；不负责创建业务 UI。
    /// </summary>
    [ExecuteAlways]
    public sealed class TowerSceneUI : MonoBehaviour
    {
        [Header("Scene UI references")]
        public TowerTransitionUI transitionUI;
        public ExplorationCountdown countdown;
        public GameObject pauseUI;
        public GameObject inventoryUI;

        [Header("Room label")]
        public TMP_Text roomLabel;
        [TextArea] public string roomLabelText;

        [Header("Editor widgets")]
        public bool createEditorWidgets = true;
        public float countdownFontSize = 28f;
        public float roomLabelFontSize = 34f;

        private void OnEnable()
        {
            EnsureSceneWidgets();
        }

        private void OnValidate()
        {
            EnsureSceneWidgets();
        }

        private void Awake()
        {
            EnsureSceneWidgets();
            if (transitionUI == null) transitionUI = FindObjectOfType<TowerTransitionUI>();
            if (countdown == null) countdown = FindObjectOfType<ExplorationCountdown>();
            if (inventoryUI == null)
            {
                var inventory = GameObject.Find("UI_Inventory");
                if (inventory != null) inventoryUI = inventory;
            }
            if (pauseUI == null)
            {
                var pause = GameObject.Find("PauseUI");
                if (pause != null) pauseUI = pause;
            }
            if (roomLabel != null && !string.IsNullOrEmpty(roomLabelText)) roomLabel.text = roomLabelText;
        }

        private void EnsureSceneWidgets()
        {
            EnsureRoomDoors();
            if (!createEditorWidgets || Application.isPlaying) return;
            if (countdown == null) countdown = GetComponent<ExplorationCountdown>();
            var canvasTransform = transform.Find("CountdownCanvas");
            if (canvasTransform == null)
            {
                var canvasObject = new GameObject("CountdownCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
                canvasObject.transform.SetParent(transform, false);
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 100;
                var scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                canvasTransform = canvasObject.transform;
            }

            roomLabel = EnsureLabel(canvasTransform, "RoomLabel", roomLabel, roomLabelFontSize, new Vector2(0.5f, 0.72f));
            if (string.IsNullOrEmpty(roomLabelText)) roomLabelText = "房间";
            roomLabel.text = roomLabelText;
            // 倒计时不在场景里建 TMP 标签：小字号且与大厅样式不一致；
            // 统一由常驻 ExplorationCountdown 用 OnGUI 按大厅同款样式（恐怖字体+繁体「塌陷倒計時」）绘制。

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorUtility.SetDirty(this);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }
#endif
        }

        private void EnsureRoomDoors()
        {
            var sceneName = SceneManager.GetActiveScene().name;
            if (!sceneName.EndsWith("_Room", StringComparison.OrdinalIgnoreCase) && sceneName != "Room") return;

            // The original exit door remains the return door. It must not also be
            // an entrance to the next floor.
            foreach (var entry in FindObjectsOfType<SceneZoneEntry>(true))
            {
                if (entry.transform.name == "Trigger" && entry.transform.parent != null &&
                    entry.transform.parent.name == "Door_Exit")
                    entry.enabled = false;
            }

            var nextDoor = transform.Find("Door_NextLevel");
            if (nextDoor == null)
            {
                var root = new GameObject("Door_NextLevel");
                root.transform.SetParent(transform, false);
                root.transform.localPosition = new Vector3(0f, 0f, 6f);
                var trigger = root.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(5f, 3f, 2.4f);
                var entry = root.AddComponent<SceneZoneEntry>();
                entry.TargetScene = NextFloorScene(sceneName);

                var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                visual.name = "DoorVisual";
                visual.transform.SetParent(root.transform, false);
                // 与 Door_Exit 的 Slab 同规格（4×2.8×0.4）：北墙是实心整墙（墙心 z=6、厚 0.5），
                // 门板必须贴墙内立面（板心 z=5.55）——嵌在墙里会既看不见、触发区也够不到玩家。
                visual.transform.localPosition = new Vector3(0f, 1.4f, -0.45f);
                visual.transform.localScale = new Vector3(4f, 2.8f, 0.4f);
                var visualCollider = visual.GetComponent<Collider>();
                if (visualCollider != null) DestroyImmediateSafe(visualCollider);
                nextDoor = root.transform;
            }
            else
            {
                var entry = nextDoor.GetComponent<SceneZoneEntry>();
                if (entry != null) entry.TargetScene = NextFloorScene(sceneName);
            }

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorUtility.SetDirty(this);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }
#endif
        }

        private static string NextFloorScene(string sceneName)
        {
            if (sceneName == "Floor7_Room") return "ESCAPE";
            if (sceneName == "Room") return "Floor2_Game";
            int underscore = sceneName.IndexOf('_');
            if (sceneName.StartsWith("Floor", StringComparison.OrdinalIgnoreCase) && underscore > 5 &&
                int.TryParse(sceneName.Substring(5, underscore - 5), out int floor))
                return "Floor" + (floor + 1) + "_Game";
            return "Floor2_Game";
        }

        private static void DestroyImmediateSafe(UnityEngine.Object value)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) DestroyImmediate(value);
            else Destroy(value);
#else
            Destroy(value);
#endif
        }

        private static TMP_Text EnsureLabel(Transform parent, string objectName, TMP_Text existing, float size, Vector2 anchor)
        {
            if (existing == null)
            {
                var child = parent.Find(objectName);
                if (child == null)
                {
                    var childObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
                    childObject.transform.SetParent(parent, false);
                    child = childObject.transform;
                }
                existing = child.GetComponent<TMP_Text>();
            }

            var rect = existing.rectTransform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(900f, 70f);
            existing.alignment = TextAlignmentOptions.Center;
            existing.fontSize = size;
            existing.raycastTarget = false;
            return existing;
        }
    }
}
