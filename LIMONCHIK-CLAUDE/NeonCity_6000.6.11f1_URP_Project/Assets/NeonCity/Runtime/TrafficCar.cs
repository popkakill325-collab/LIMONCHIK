using UnityEngine;

namespace NeonCity
{
    public enum TrafficTurn { Straight, Right, Left }

    /// <summary>Состояние одной машины трафика. Вся логика движения — в TrafficSystem.</summary>
    public sealed class TrafficCar : MonoBehaviour
    {
        [HideInInspector] public TrafficSystem sys;
        [HideInInspector] public Rigidbody rb;
        [HideInInspector] public MeshRenderer bodyRenderer;

        public int uid;

        // положение и скорость (x, z в метрах)
        public Vector2 pos;
        public float yaw;
        public float speed;
        public float cruise = 10f;
        public float length = 4.4f;

        // на какой дороге едем
        public bool axisZ;      // true: едем вдоль Z
        public int dir = 1;     // +1 / -1 по оси движения
        public int roadIdx;     // индекс дороги в своей оси

        // ближайший перекрёсток впереди и манёвр на нём
        public int nextI, nextJ;
        public TrafficTurn turn;
        public Vector2 entry;   // стоп-линия перед ним
        public bool hasEntry;

        // путь: [перекрёсток..., точка выезда, стоп-линия следующего перекрёстка]
        public Vector2[] path = new Vector2[0];
        public int pi;
        public int crossEnd = -1;
        public bool crossing;
        public int crossI, crossJ;

        public float stunT;     // после удара стоим
        public float stuckT;    // защита от заторов

        void OnCollisionEnter(Collision collision)
        {
            if (sys != null) sys.OnCarCollision(this, collision);
        }
    }
}
