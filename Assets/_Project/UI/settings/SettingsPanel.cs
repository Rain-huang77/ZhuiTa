using UnityEngine;
using UnityEngine.UI;

namespace FallTower.UI
{
    // 设置面板：Demo 期仅音量一项；持久化待存档系统就绪后接入。
    public class SettingsPanel : MonoBehaviour
    {
        [SerializeField] private Button _closeButton;
        [SerializeField] private Slider _volumeSlider;

        private void Awake()
        {
            _closeButton.onClick.AddListener(Close);
            _volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
        }

        private void OnEnable()
        {
            // 打开面板时以滑条位置为准，保证滑条与实际音量一致
            AudioListener.volume = _volumeSlider.value;
        }

        public void Open()
        {
            gameObject.SetActive(true);
        }

        private void Close()
        {
            gameObject.SetActive(false);
        }

        private void OnVolumeChanged(float value)
        {
            AudioListener.volume = value;
        }
    }
}
