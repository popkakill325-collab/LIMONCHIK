using UnityEngine;

namespace NeonCity
{
    /// <summary>Состояние одной машины трафика. Логика движения — в TrafficSystem (один центральный цикл, без Update на каждой машине).</summary>
    public class TrafficCar : MonoBehaviour
    {
        [HideInInspector] public TrafficSystem sys;
        [HideInInspector] public Rigidbody rb;
        [HideInInspector] public Transform[] wheels;

        // дорога, по которой едем (координаты — в единицах генератора)
        public bool alongZ;          // true: едем вдоль Z по вертикальной дороге (X = lateral)
        public int dir = 1;          // +1 / -1 по оси движения
        public int roadIdx;
        public bool outerLane;       // внешняя полоса магистрали; на обычных улицах не используется
        public DistrictType district = DistrictType.Residential;
        public float roadPos;        // ось дороги
        public float along, lateral; // позиция вдоль и поперёк дороги
        public float speed, cruise, baseCruise;
        public float length = 18f;   // длина машины в единицах генератора
        public float wheelRadius = .35f;   // метры
        public float yaw;
        public int uid;

        // после поворота временно игнорируем ось дороги, с которой съехали
        public bool ignore;
        public float ignoreC;

        public bool crashed;
        public float crashT;

        void OnCollisionEnter(Collision c) { if (sys != null) sys.OnCarCollision(this, c); }
    }
}
