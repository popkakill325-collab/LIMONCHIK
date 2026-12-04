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
    }
}
