using UnityEngine;

namespace NeonCity
{
    /// <summary>
    /// Keeps the Ezereal vehicle suspended until the first city chunk and its ground collider are ready.
    /// Then aligns the wheels with the procedural road and enables physics.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonCityVehicleGrounding : MonoBehaviour
    {
        public ChunkStreamer streamer;
        public Rigidbody vehicleBody;
        [Min(0f)] public float groundClearance = 0.05f;

        bool activated;

        void Awake()
        {
            if (streamer == null)
                streamer = FindFirstObjectByType<ChunkStreamer>();

            if (vehicleBody == null)
                vehicleBody = GetComponentInChildren<Rigidbody>(true);

            if (vehicleBody == null)
            {
                Debug.LogError("Neon City vehicle: Rigidbody was not found in the vehicle prefab.", this);
                enabled = false;
                return;
            }

            // The city is streamed asynchronously. Do not let the vehicle fall before its road exists.
            vehicleBody.isKinematic = true;
        }

        void OnEnable()
        {
            if (streamer != null)
                streamer.ChunkLoaded += HandleChunkLoaded;
        }

        void Start()
        {
            if (streamer == null)
                streamer = FindFirstObjectByType<ChunkStreamer>();

            if (streamer != null)
            {
                streamer.ChunkLoaded -= HandleChunkLoaded;
                streamer.ChunkLoaded += HandleChunkLoaded;

                if (streamer.LoadedChunkCount > 0)
                    ActivateVehicle();
            }
        }

        void OnDisable()
        {
            if (streamer != null)
                streamer.ChunkLoaded -= HandleChunkLoaded;
        }

        void HandleChunkLoaded(ChunkView _)
        {
            ActivateVehicle();
        }

        void ActivateVehicle()
        {
            if (activated || streamer == null || vehicleBody == null)
                return;

            float lowestWheelPoint = float.PositiveInfinity;
            WheelCollider[] wheels = GetComponentsInChildren<WheelCollider>(true);

            foreach (WheelCollider wheel in wheels)
            {
                Vector3 wheelCenter = wheel.transform.TransformPoint(wheel.center);
                float bottomOffset = wheelCenter.y - wheel.radius - transform.position.y;
                lowestWheelPoint = Mathf.Min(lowestWheelPoint, bottomOffset);
            }

            if (float.IsInfinity(lowestWheelPoint))
            {
                Debug.LogError("Neon City vehicle: no WheelColliders were found.", this);
                return;
            }

            Vector3 spawnPosition = transform.position;
            spawnPosition.y = ChunkStreamer.GroundHeight(spawnPosition.x, spawnPosition.z)
                              - lowestWheelPoint + groundClearance;

            transform.position = spawnPosition;
            vehicleBody.isKinematic = false;
            vehicleBody.WakeUp();

            activated = true;
            streamer.ChunkLoaded -= HandleChunkLoaded;
            enabled = false;

            Debug.Log("Neon City: vehicle placed on the generated road.", this);
        }
    }
}
