using UnityEngine;

namespace NeonCity
{
    /// <summary>
    /// Lightweight procedural vehicle audio for the runtime-driven city.
    /// Clips are generated once and shared; only the player's car owns these sources.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NeonCityAudio : MonoBehaviour
    {
        const int SampleRate = 22050;

        static AudioClip engineLoopClip;
        static AudioClip roadLoopClip;
        static AudioClip cityTrafficClip;
        static AudioClip impactClip;

        Rigidbody body;
        AudioSource engineSource;
        AudioSource roadSource;
        AudioSource citySource;
        AudioSource impactSource;
        float impactCooldown;

        public bool IsInitialized { get; private set; }

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (body == null)
                body = GetComponentInParent<Rigidbody>();

            EnsureClips();

            engineSource = CreateSource("Engine Audio", 18, true);
            engineSource.clip = engineLoopClip;
            engineSource.volume = 0.22f;

            roadSource = CreateSource("Road Audio", 72, true);
            roadSource.clip = roadLoopClip;
            roadSource.volume = 0f;

            citySource = CreateSource("City Traffic Ambience", 150, true);
            citySource.clip = cityTrafficClip;
            citySource.volume = 0.12f;

            impactSource = CreateSource("Vehicle Impact Audio", 36, false);

            engineSource.Play();
            roadSource.Play();
            citySource.Play();

            IsInitialized = body != null &&
                            engineSource.clip != null &&
                            roadSource.clip != null &&
                            citySource.clip != null &&
                            impactClip != null;
        }

        AudioSource CreateSource(string objectName, int priority, bool loop)
        {
            var sourceObject = new GameObject(objectName);
            sourceObject.transform.SetParent(transform, false);

            var source = sourceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.priority = priority;
            source.volume = 0f;
            return source;
        }

        void Update()
        {
            if (body == null)
                return;

#if UNITY_6000_0_OR_NEWER
            Vector3 velocity = body.linearVelocity;
#else
            Vector3 velocity = body.velocity;
#endif
            float speed = velocity.magnitude;
            float speed01 = Mathf.Clamp01(speed / 34f);
            float lateralSpeed = Mathf.Abs(Vector3.Dot(velocity, transform.right));

            // The loop is a low-RPM four-cylinder engine bed. Playback rate follows
            // vehicle speed so the engine rises naturally without stacking sources.
            engineSource.pitch = Mathf.Lerp(0.86f, 1.58f, speed01);
            engineSource.volume = Mathf.Lerp(0.19f, 0.27f, speed01);

            float roadAmount = Mathf.InverseLerp(2f, 26f, speed);
            float slideAmount = Mathf.InverseLerp(3.5f, 10f, lateralSpeed);
            roadSource.pitch = Mathf.Lerp(0.82f, 1.2f, speed01) + slideAmount * 0.08f;
            roadSource.volume = Mathf.Clamp01(roadAmount) * (0.18f + slideAmount * 0.07f);

            impactCooldown = Mathf.Max(0f, impactCooldown - Time.deltaTime);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (impactSource == null || impactCooldown > 0f)
                return;

            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed < 3.2f)
                return;

            float intensity = Mathf.Clamp01((impactSpeed - 2.5f) / 17f);
            impactSource.PlayOneShot(impactClip, intensity * 0.85f);
            impactCooldown = 0.28f;
        }

        static void EnsureClips()
        {
            if (engineLoopClip == null)
                engineLoopClip = CreateEngineLoop();
            if (roadLoopClip == null)
                roadLoopClip = CreateRoadLoop();
            if (cityTrafficClip == null)
                cityTrafficClip = CreateCityTrafficLoop();
            if (impactClip == null)
                impactClip = CreateImpactClip();
        }

        static AudioClip CreateEngineLoop()
        {
            const float duration = 3.2f;
            int count = Mathf.RoundToInt(SampleRate * duration);
            var samples = new float[count];
            uint random = 0xA341316Cu;
            float phase = 0f;
            float filteredNoise = 0f;

            for (int i = 0; i < count; i++)
            {
                float time = i / (float)SampleRate;
                float rpm = 860f +
                            Mathf.Sin(time * 1.7f) * 34f +
                            Mathf.Sin(time * 4.9f) * 11f;
                float firingHz = rpm / 30f;
                phase += 2f * Mathf.PI * firingHz / SampleRate;

                float engine =
                    Mathf.Sin(phase) * 0.38f +
                    Mathf.Sin(phase * 2f + 0.18f) * 0.23f +
                    Mathf.Sin(phase * 3f + 0.42f) * 0.13f +
                    Mathf.Sin(phase * 4f + 0.12f) * 0.085f +
                    Mathf.Sin(phase * 6f + 0.31f) * 0.045f;

                float noise = NextNoise(ref random);
                filteredNoise += (noise - filteredNoise) * 0.12f;
                float mechanicalRattle = noise - filteredNoise;

                samples[i] = engine * 0.72f +
                             Mathf.Sin(phase * 0.5f) * 0.07f +
                             mechanicalRattle * 0.055f;
            }

            CrossfadeLoop(samples, SampleRate / 5);
            return CreateClip("NeonCity Engine Loop", samples, true);
        }

        static AudioClip CreateRoadLoop()
        {
            const float duration = 3.6f;
            int count = Mathf.RoundToInt(SampleRate * duration);
            var samples = new float[count];
            uint random = 0xC8013EA4u;
            float low = 0f;
            float mid = 0f;
            float wheelPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float noise = NextNoise(ref random);
                low += (noise - low) * 0.045f;
                mid += (noise - mid) * 0.19f;
                wheelPhase += 2f * Mathf.PI * 72f / SampleRate;

                float lowRumble = low * 0.78f;
                float tireHiss = (mid - low) * 0.22f;
                samples[i] = lowRumble + tireHiss +
                             Mathf.Sin(wheelPhase) * 0.018f +
                             Mathf.Sin(wheelPhase * 2f) * 0.008f;
            }

            CrossfadeLoop(samples, SampleRate / 5);
            return CreateClip("NeonCity Road And Tire Loop", samples, true);
        }

        static AudioClip CreateCityTrafficLoop()
        {
            const float duration = 9f;
            int count = Mathf.RoundToInt(SampleRate * duration);
            var samples = new float[count];
            uint random = 0xAD90777Du;
            float low = 0f;
            float mid = 0f;

            for (int i = 0; i < count; i++)
            {
                float time = i / (float)SampleRate;
                float noise = NextNoise(ref random);
                low += (noise - low) * 0.025f;
                mid += (noise - mid) * 0.11f;

                float passA = PassingEnvelope(time, 1.25f, 1.05f);
                float passB = PassingEnvelope(time, 4.45f, 1.35f);
                float passC = PassingEnvelope(time, 7.35f, 1.15f);
                float passing = passA * 0.9f + passB + passC * 0.82f;

                float distantRumble = low * 0.19f;
                float tireWash = (mid - low) * (0.08f + passing * 0.18f);
                samples[i] = distantRumble + tireWash;
            }

            CrossfadeLoop(samples, SampleRate / 3);
            return CreateClip("NeonCity Distant Traffic Loop", samples, true);
        }

        static AudioClip CreateImpactClip()
        {
            const float duration = 0.82f;
            int count = Mathf.RoundToInt(SampleRate * duration);
            var samples = new float[count];
            uint random = 0x7E95761Eu;
            float low = 0f;
            float metal = 0f;

            for (int i = 0; i < count; i++)
            {
                float time = i / (float)SampleRate;
                float envelope = Mathf.Exp(-time * 6.8f);
                float noise = NextNoise(ref random);
                low += (noise - low) * 0.035f;
                metal += (noise - metal) * 0.31f;

                float bodyHit = Mathf.Sin(2f * Mathf.PI * (76f - 28f * time) * time);
                float panelRing = Mathf.Sin(2f * Mathf.PI * 184f * time) *
                                  Mathf.Exp(-time * 10f);
                samples[i] = bodyHit * envelope * 0.58f +
                             panelRing * 0.2f +
                             (metal - low) * envelope * 0.12f;
            }

            return CreateClip("NeonCity Vehicle Impact", samples, false);
        }

        static float PassingEnvelope(float time, float center, float width)
        {
            float normalized = (time - center) / width;
            return Mathf.Exp(-0.5f * normalized * normalized);
        }

        static float NextNoise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state / (float)uint.MaxValue) * 2f - 1f;
        }

        static void CrossfadeLoop(float[] samples, int fadeSamples)
        {
            int fade = Mathf.Clamp(fadeSamples, 1, samples.Length / 2);
            int start = samples.Length - fade;

            for (int i = 0; i < fade; i++)
            {
                float blend = i / (float)(fade - 1);
                float value = Mathf.Lerp(samples[start + i], samples[i], blend);
                samples[i] = value;
                samples[start + i] = value;
            }
        }

        static AudioClip CreateClip(string clipName, float[] samples, bool loop)
        {
            float peak = 0f;
            for (int i = 0; i < samples.Length; i++)
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));

            if (peak > 0.0001f)
            {
                float gain = 0.78f / peak;
                for (int i = 0; i < samples.Length; i++)
                    samples[i] *= gain;
            }

            var clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}