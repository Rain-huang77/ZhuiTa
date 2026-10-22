using UnityEngine;

namespace FallTower.UI
{
    // 烛光摇曳：点光强度与世界位置做小幅 Perlin 噪声波动，模拟真实烛火的不稳定感。
    // 世界基准在 Awake 捕获，位置微移走世界空间写入（父级 Candle 缩放约 18 倍，直接改 localPosition 会被放大）。
    public class CandleFlicker : MonoBehaviour
    {
        [SerializeField, Range(0f, 0.5f)] private float _intensityAmount = 0.15f;
        [SerializeField, Range(1f, 15f)] private float _flickerSpeed = 5f;
        [SerializeField] private float _swayRadius = 0.004f;

        private Light _light;
        private float _baseIntensity;
        private Vector3 _baseWorldPos;
        private float _seed;

        private void Awake()
        {
            _light = GetComponent<Light>();
            if (_light == null) return;
            _baseIntensity = _light.intensity;
            _baseWorldPos = transform.position;
            _seed = Random.value * 97f;
        }

        private void Update()
        {
            if (_light == null) return;
            float t = Time.time * _flickerSpeed + _seed;
            float n = Mathf.PerlinNoise(t, _seed) - 0.5f;
            _light.intensity = _baseIntensity * (1f + n * 2f * _intensityAmount);
            transform.position = _baseWorldPos + new Vector3(
                (Mathf.PerlinNoise(t * 1.21f, _seed + 31f) - 0.5f) * 2f * _swayRadius,
                (Mathf.PerlinNoise(t * 0.83f, _seed + 57f) - 0.5f) * 2f * _swayRadius,
                (Mathf.PerlinNoise(t * 1.07f, _seed + 83f) - 0.5f) * 2f * _swayRadius);
        }
    }
}
