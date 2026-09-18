using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 全局 UI 点击音效：启动与场景加载时扫描全部 Button 自动挂接 onClick 监听，
    // 后续新增面板无需逐个配置；音效经 BGMPlayer 的 AudioSource 以 PlayOneShot 叠加播放，
    // 不会打断循环 BGM。整体音量跟随 SettingsPanel 的 AudioListener.volume 滑条。
    [DisallowMultipleComponent]
    public class UISfx : MonoBehaviour
    {
        [SerializeField] private AudioClip _clickClip;
        [SerializeField, Range(0f, 1f)] private float _volume = 0.8f;

        private AudioSource _source;
        private readonly HashSet<Button> _hooked = new HashSet<Button>();

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            SceneManager.sceneLoaded += OnSceneLoaded;
            HookAllButtons();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            HookAllButtons();
        }

        private void HookAllButtons()
        {
            // 场景卸载后遗留的已销毁引用先清掉，避免 HashSet 无限增长
            _hooked.RemoveWhere(b => b == null);
            // includeInactive：隐藏面板（设置/退出弹窗）里的按钮也要一次性挂上
            foreach (var button in FindObjectsOfType<Button>(true))
            {
                if (_hooked.Add(button))
                    button.onClick.AddListener(PlayClick);
            }
        }

        private void PlayClick()
        {
            if (_clickClip == null || _source == null)
                return;
            _source.PlayOneShot(_clickClip, _volume);
        }
    }
}
