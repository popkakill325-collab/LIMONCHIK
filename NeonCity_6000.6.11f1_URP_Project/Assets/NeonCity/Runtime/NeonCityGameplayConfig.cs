using UnityEngine;

namespace NeonCity
{
    /// <summary>Настройки игрового режима. Лежит в Resources, чтобы попасть в плеер без правки сцены.</summary>
    [CreateAssetMenu(menuName = "NeonCity/Gameplay Config", fileName = "NeonCityGameplayConfig")]
    public sealed class NeonCityGameplayConfig : ScriptableObject
    {
        [Tooltip("Префаб машины игрока (Ezereal, «Ready To Drive» — с камерой и управлением).")]
        public GameObject carPrefab;

        [Header("Трафик")]
        public bool enableTraffic = true;
        [Range(0, 40)] public int maxTraffic = 14;
        [Tooltip("Модели машин трафика (метры, лицом к +Z, колёса с «wheel» в имени). Пусто — простые заглушки.")]
        public GameObject[] trafficPrefabs;

        [Header("Магазины")]
        [Min(1f)] public float shopInteractionDistance = 7f;
        [Min(0f)] public float shopExitHysteresis = 1.5f;
        [Min(0.1f)] public float shopMaxInteractionSpeed = 1.25f;
        [Range(0.05f, 1f)] public float shopScanInterval = 0.15f;

        void OnValidate()
        {
            if (float.IsNaN(shopInteractionDistance) || float.IsInfinity(shopInteractionDistance))
                shopInteractionDistance = 7f;

            if (float.IsNaN(shopScanInterval) || float.IsInfinity(shopScanInterval))
                shopScanInterval = 0.15f;

            if (float.IsNaN(shopExitHysteresis) || float.IsInfinity(shopExitHysteresis))
                shopExitHysteresis = 1.5f;

            if (float.IsNaN(shopMaxInteractionSpeed) || float.IsInfinity(shopMaxInteractionSpeed))
                shopMaxInteractionSpeed = 1.25f;

            shopInteractionDistance = Mathf.Clamp(shopInteractionDistance, 1f, 20f);
            shopExitHysteresis = Mathf.Clamp(shopExitHysteresis, 0f, 5f);
            shopMaxInteractionSpeed = Mathf.Clamp(shopMaxInteractionSpeed, 0.1f, 8f);
            shopScanInterval = Mathf.Clamp(shopScanInterval, 0.05f, 1f);
        }
    }
}
