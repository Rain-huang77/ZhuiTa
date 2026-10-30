using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FallTower.Gameplay
{
    /// <summary>
    /// 跨场景过渡 UI。对象会保持在 Hierarchy 中，所有常用参数均可在 Inspector 调试。
    /// </summary>
    public sealed class TowerTransitionUI : MonoBehaviour
    {
        [Header("Transition")]
        public float fadeOutDuration = 0.25f;
        public float fadeInDuration = 0.8f;
        public float titleHoldDuration = 0.35f;
        public Color blackoutColor = Color.black;

        [Header("Text")]
        public string escapeMessage = "逃离深塔";
        public bool useSceneLabel = true;
        public string titleOverride = "";
        public TMP_FontAsset countdownFont;
        public float titleFontSize = 64f;
        public Color titleColor = Color.white;

        [Header("References (optional, auto-created when empty)")]
        public Canvas canvas;
        public Image blackout;
        public TMP_Text titleText;

        private static TowerTransitionUI _instance;
        private Coroutine _transition;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateAfterSceneLoad()
        {
            EnsureInstance();
        }

        public static bool IsEscapeTarget(string targetScene)
        {
            return targetScene == "ESCAPE";
        }

        public static void LoadScene(string targetScene)
        {
            EnsureInstance();
            _instance.StartTransition(targetScene);
        }

        public static void ShowEscape()
        {
            EnsureInstance();
            _instance.ShowMessage(_instance.escapeMessage);
            _instance.SetAlpha(1f);
        }

        // 会话收尾（SessionFlow.EndMatch 调用）：本 UI 是 DontDestroyOnLoad 单例，对局结束回
        // Boot/Lobby 后若不销毁，最后一条楼层横幅（sortingOrder=5000）会一直浮在主菜单上
        // （2026-10-29 实测泄漏：主菜单上残留"第2层房间"金字横幅）
        public static void Shutdown()
        {
            if (_instance == null) return;
            Destroy(_instance.gameObject);
            _instance = null;
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;
            var go = new GameObject("TowerTransitionUI");
            _instance = go.AddComponent<TowerTransitionUI>();
            DontDestroyOnLoad(go);
            _instance.BuildUI();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            BuildUI();
        }

        private void BuildUI()
        {
            if (canvas == null)
            {
                var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvasObject.transform.SetParent(transform, false);
                canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 5000;
                canvasObject.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                canvasObject.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920f, 1080f);
            }

            if (blackout == null)
            {
                var imageObject = new GameObject("Blackout", typeof(RectTransform), typeof(Image));
                imageObject.transform.SetParent(canvas.transform, false);
                var rect = imageObject.GetComponent<RectTransform>();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                blackout = imageObject.GetComponent<Image>();
                blackout.raycastTarget = false;
            }

            if (titleText == null)
            {
                var textObject = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
                textObject.transform.SetParent(canvas.transform, false);
                var rect = textObject.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.1f, 0.4f);
                rect.anchorMax = new Vector2(0.9f, 0.6f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                titleText = textObject.GetComponent<TextMeshProUGUI>();
                titleText.alignment = TextAlignmentOptions.Center;
                titleText.fontSize = titleFontSize;
            }
            titleText.raycastTarget = false;

            ApplyTextStyle();
            ShowMessage(GetDisplayLabel(SceneManager.GetActiveScene().name));
            SetAlpha(0f);
        }

        private void ApplyTextStyle()
        {
            if (titleText == null) return;
            titleText.fontSize = titleFontSize;
            titleText.color = titleColor;
            if (countdownFont != null) titleText.font = countdownFont;
        }

        private void StartTransition(string targetScene)
        {
            if (_transition != null) StopCoroutine(_transition);
            _transition = StartCoroutine(TransitionRoutine(targetScene));
        }

        private IEnumerator TransitionRoutine(string targetScene)
        {
            ShowMessage(GetDisplayLabel(targetScene));
            yield return FadeTo(1f, fadeOutDuration);
            yield return new WaitForSecondsRealtime(titleHoldDuration);
            var operation = SceneManager.LoadSceneAsync(targetScene);
            while (!operation.isDone) yield return null;
            ShowMessage(GetDisplayLabel(targetScene));
            yield return FadeTo(0f, fadeInDuration);
            _transition = null;
        }

        private IEnumerator FadeTo(float target, float duration)
        {
            float start = blackout != null ? blackout.color.a : 0f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                SetAlpha(Mathf.Lerp(start, target, duration <= 0f ? 1f : elapsed / duration));
                yield return null;
            }
            SetAlpha(target);
        }

        private void ShowMessage(string message)
        {
            ApplyTextStyle();
            if (titleText != null) titleText.text = message;
        }

        private string GetDisplayLabel(string sceneName)
        {
            return !useSceneLabel && !string.IsNullOrEmpty(titleOverride)
                ? titleOverride
                : GetSceneLabel(sceneName);
        }

        private void SetAlpha(float alpha)
        {
            if (blackout != null)
            {
                var color = blackoutColor;
                color.a = alpha;
                blackout.color = color;
                blackout.raycastTarget = alpha > 0.001f;
            }
            if (titleText != null)
            {
                var color = titleText.color;
                color.a = alpha;
                titleText.color = color;
            }
        }

        private static string GetSceneLabel(string sceneName)
        {
            if (sceneName == "Floor7_SampleScene") return "逃离深塔";
            string floor = "1";
            if (sceneName.StartsWith("Floor"))
            {
                int underscore = sceneName.IndexOf('_');
                if (underscore > 5) floor = sceneName.Substring(5, underscore - 5);
            }
            bool room = sceneName.EndsWith("_Room") || sceneName == "Room";
            return "第" + floor + "层" + (room ? "房间" : "大厅");
        }
    }
}
