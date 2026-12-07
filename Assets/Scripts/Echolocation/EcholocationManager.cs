using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace EcholocationGame
{
    public enum EchoShapeMode
    {
        BoxOrPlane = 0,
        TriangleOrRamp = 1,
        Sphere = 2,
        Cylinder = 3
    }

    [ExecuteAlways]
    [DefaultExecutionOrder(-50)]
    public class EcholocationManager : MonoBehaviour
    {
        public static EcholocationManager Instance { get; private set; }

        public const int MaxPulses = 32;

        [Serializable]
        public class EchoPulse
        {
            public Vector3 position;
            public float currentRadius;
            public float maxRadius;
            public float expandSpeed;
            public float ringWidth;
            public float age;
            public float duration;
            public float interiorReveal;
            public Color color;
            public bool isPlayerEcho;
        }

        [Header("Material & Shader")]
        [SerializeField] private Shader echolocationShader;
        [SerializeField] private Material sharedEchoMaterial;

        [Header("Footstep Pulse (Lebih Kecil dari Lempar Barang)")]
        public float crouchStepRadius = 5.2f;
        public float crouchExpandSpeed = 9.0f;
        public float crouchDuration = 1.45f;
        public float crouchRingWidth = 0.14f;

        public float walkStepRadius = 9.2f;
        public float sprintStepRadius = 14.5f;
        public float stepExpandSpeed = 13.0f;
        public float sprintExpandSpeed = 16.5f;
        public float stepDuration = 2.05f;
        public float sprintDuration = 2.45f;
        public float stepRingWidth = 0.20f;
        public float sprintRingWidth = 0.25f;

        [Header("Jump Landing Pulse (Muncul Saat Menyentuh Tanah)")]
        public float jumpLandBaseRadius = 23.0f;
        public float jumpLandMaxRadius = 29.0f;
        public float jumpExpandSpeed = 19.0f;
        public float jumpDuration = 3.2f;

        [Header("Thrown Object Impact Pulse (Besar Saat Tabrakan Pertama, Makin Kecil Tiap Pantulan)")]
        public float throwFirstImpactRadius = 24.5f;
        public float throwMaxImpactRadius = 31.0f;
        public float throwExpandSpeed = 19.5f;
        public float throwDuration = 3.4f;
        public float throwRingWidth = 0.26f;

        [Header("Echolocation Noise Indicator Bar (0 - 100)")]
        [Range(0f, 100f)]
        public float indicatorValue = 0f;
        public float maxIndicatorValue = 100f;
        [Tooltip("Kecepatan turunnya Indicator Bar per detik saat tidak ada echolocation")]
        public float indicatorDecayPerSecond = 18f;
        [Tooltip("Rasio bar dimana indikator kembali putih dan Monster berhenti mengejar")]
        [Range(0.01f, 0.5f)]
        public float whiteCalmRatio = 0.15f;
        [Tooltip("Rasio bar dimana indikator menjadi merah dan Monster mulai mendengar echolocation")]
        [Range(0.2f, 1f)]
        public float redAlertRatio = 0.55f;
        [Tooltip("Ambang batas Indicator Bar dimana Monster mulai mendekati sumber echolocation")]
        public float monsterAttractThreshold = 55f;

        public Vector3 LastSoundOrigin { get; private set; }
        public float LastSoundRadius { get; private set; }
        public float LastSoundTime { get; private set; } = -100f;

        // Event dipanggil setiap ada echolocation dari player atau objek lemparan: (posisi, radius, nilaiIndicator01)
        public event Action<Vector3, float, float> OnPlayerEcholocationEmitted;

        private readonly List<EchoPulse> _activePulses = new List<EchoPulse>(MaxPulses);
        private readonly Vector4[] _pulsePositions = new Vector4[MaxPulses];
        private readonly Vector4[] _pulseParams = new Vector4[MaxPulses];
        private readonly Vector4[] _pulseColors = new Vector4[MaxPulses];

        private static readonly int PulseCountId = Shader.PropertyToID("_PulseCount");
        private static readonly int PulsePositionsId = Shader.PropertyToID("_PulsePositions");
        private static readonly int PulseParamsId = Shader.PropertyToID("_PulseParams");
        private static readonly int PulseColorsId = Shader.PropertyToID("_PulseColors");

        private AudioClip _footstepClip;
        private AudioClip _impactClip;
        private AudioClip _throwClip;
        private AudioClip _monsterStepClip;
        private AudioClip _spiderStepClip;
        private AudioClip _clapClip;
        private AudioClip _doorOpenClip;
        private AudioClip _doorLockedClip;

        public float IndicatorNormalized => Mathf.Clamp01(indicatorValue / Mathf.Max(1f, maxIndicatorValue));

        private void Awake()
        {
            if (Application.isPlaying && Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Safety defaults jika scene lama belum memiliki nilai field terbaru
            if (crouchStepRadius <= 0.1f) crouchStepRadius = 5.2f;
            if (crouchExpandSpeed <= 0.1f) crouchExpandSpeed = 9.0f;
            if (crouchDuration <= 0.1f) crouchDuration = 1.45f;
            if (crouchRingWidth <= 0.01f) crouchRingWidth = 0.14f;
            if (sprintExpandSpeed <= 0.1f) sprintExpandSpeed = 16.5f;
            if (sprintDuration <= 0.1f) sprintDuration = 2.45f;
            if (sprintRingWidth <= 0.01f) sprintRingWidth = 0.25f;
            if (whiteCalmRatio <= 0.01f) whiteCalmRatio = 0.15f;
            if (redAlertRatio <= 0.01f) redAlertRatio = 0.55f;
            if (monsterAttractThreshold < maxIndicatorValue * redAlertRatio)
            {
                monsterAttractThreshold = maxIndicatorValue * redAlertRatio;
            }

            EnsureShaderAndMaterial();
            ConfigureBlackVisionEnvironment();
            if (Application.isPlaying)
            {
                _activePulses.Clear();
                indicatorValue = 0f;
                GenerateProceduralAudioClips();
            }
        }

        private void OnEnable()
        {
            Instance = this;
            EnsureShaderAndMaterial();
            ConfigureBlackVisionEnvironment();
        }

        private void OnDisable()
        {
            Shader.SetGlobalInt(PulseCountId, 0);
        }

        public void EnsureShaderAndMaterial()
        {
            if (echolocationShader == null)
            {
                echolocationShader = Shader.Find("Custom/Echolocation");
            }

            if (sharedEchoMaterial == null && echolocationShader != null)
            {
                sharedEchoMaterial = new Material(echolocationShader)
                {
                    name = "Echolocation_DefaultMat",
                    enableInstancing = true
                };
                sharedEchoMaterial.SetColor("_BaseColor", Color.black);
                sharedEchoMaterial.SetColor("_EdgeColor", Color.white);
                sharedEchoMaterial.SetFloat("_EdgeWidth", 1.65f);
            }
        }

        public Material GetOrCreateMaterial()
        {
            EnsureShaderAndMaterial();
            return sharedEchoMaterial;
        }

        public void ConfigureBlackVisionEnvironment()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.ambientIntensity = 0f;
            RenderSettings.reflectionIntensity = 0f;
            RenderSettings.fog = false;

            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.SolidColor;
                mainCam.backgroundColor = Color.black;
            }

            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (Light l in lights)
            {
                l.enabled = false;
            }
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                // Preview di Scene View (Edit Mode) agar map terlihat saat diedit
                _pulsePositions[0] = new Vector4(0f, 0f, 6f, 42f);
                _pulseParams[0] = new Vector4(55f, 0.25f, 0.85f, 0.9f);
                _pulseColors[0] = new Vector4(1f, 1f, 1f, 1f);

                Shader.SetGlobalInt(PulseCountId, 1);
                Shader.SetGlobalVectorArray(PulsePositionsId, _pulsePositions);
                Shader.SetGlobalVectorArray(PulseParamsId, _pulseParams);
                Shader.SetGlobalVectorArray(PulseColorsId, _pulseColors);
                return;
            }

            float dt = Time.deltaTime;

            // Turunkan Indicator Bar secara perlahan jika tidak ada suara baru
            if (indicatorValue > 0f)
            {
                indicatorValue = Mathf.Max(0f, indicatorValue - indicatorDecayPerSecond * dt);
            }

            for (int i = _activePulses.Count - 1; i >= 0; i--)
            {
                EchoPulse p = _activePulses[i];
                p.age += dt;
                p.currentRadius += p.expandSpeed * dt;

                // Efek echolocation mengecil & hilang saat mencapai jarak maksimum atau durasi habis
                if (p.age >= p.duration || p.currentRadius >= p.maxRadius)
                {
                    _activePulses.RemoveAt(i);
                }
            }

            UpdateShaderGlobals();
        }

        private void UpdateShaderGlobals()
        {
            int count = Mathf.Min(_activePulses.Count, MaxPulses);
            Shader.SetGlobalInt(PulseCountId, count);

            for (int i = 0; i < count; i++)
            {
                EchoPulse p = _activePulses[i];
                float lifeRatio = Mathf.Clamp01(p.age / Mathf.Max(0.01f, p.duration));
                float distRatio = Mathf.Clamp01(p.currentRadius / Mathf.Max(0.01f, p.maxRadius));

                // Semakin jauh merambat, kekuatan & ketebalan gelombang semakin kecil dan akhirnya 0 (hilang)
                float fadeByTime = 1f - Mathf.Pow(lifeRatio, 1.35f);
                float fadeByDistance = 1f - Mathf.Pow(distRatio, 1.25f);
                float alpha = Mathf.Clamp01(fadeByTime * fadeByDistance);

                _pulsePositions[i] = new Vector4(p.position.x, p.position.y, p.position.z, p.currentRadius);
                _pulseParams[i] = new Vector4(p.maxRadius, p.ringWidth, alpha, p.interiorReveal);
                _pulseColors[i] = new Vector4(p.color.r, p.color.g, p.color.b, p.isPlayerEcho ? 1f : 0f);
            }

            if (count > 0)
            {
                Shader.SetGlobalVectorArray(PulsePositionsId, _pulsePositions);
                Shader.SetGlobalVectorArray(PulseParamsId, _pulseParams);
                Shader.SetGlobalVectorArray(PulseColorsId, _pulseColors);
            }
        }

        public void EmitPulse(
            Vector3 worldPos,
            float maxRadius,
            float expandSpeed,
            float duration,
            float ringWidth = 0.24f,
            float interiorReveal = 0.95f,
            Color? pulseColor = null,
            bool affectsIndicatorAndMonster = true,
            bool isPlayerEcho = true)
        {
            if (_activePulses.Count >= MaxPulses)
            {
                _activePulses.RemoveAt(0);
            }

            // Pastikan durasi sinkron dengan waktu tempuh gelombang mencapai maxRadius sehingga hilang tepat saat mencapai batas jauh
            float travelTime = maxRadius / Mathf.Max(0.1f, expandSpeed);
            float effectiveDuration = Mathf.Min(duration, travelTime);

            EchoPulse pulse = new EchoPulse
            {
                position = worldPos,
                currentRadius = 0.08f,
                maxRadius = maxRadius,
                expandSpeed = expandSpeed,
                ringWidth = ringWidth,
                age = 0f,
                duration = effectiveDuration,
                interiorReveal = interiorReveal,
                color = pulseColor ?? Color.white,
                isPlayerEcho = isPlayerEcho
            };

            _activePulses.Add(pulse);

            if (affectsIndicatorAndMonster && Application.isPlaying)
            {
                RegisterSoundForIndicatorAndMonster(worldPos, maxRadius);
            }
        }

        private void RegisterSoundForIndicatorAndMonster(Vector3 soundOrigin, float soundRadius)
        {
            // Semakin besar echolocation yang diberikan, semakin tinggi kenaikan Indicator Bar
            // Langkah berjalan (~9.2) -> ~11.4 poin (butuh jalan lama / lari untuk tembus Merah)
            // Berlari (~14.5) -> ~24.2 poin (cepat masuk Bar Merah)
            // Lompat mendarat / Lempar objek (~23.0 - 31.0) -> ~56 - 69 poin (langsung Bar Merah)
            float normalizedSize = Mathf.Clamp01(soundRadius / 26.0f);
            float indicatorGain = 4f + 65f * Mathf.Pow(normalizedSize, 1.85f);

            indicatorValue = Mathf.Clamp(indicatorValue + indicatorGain, 0f, maxIndicatorValue);
            LastSoundOrigin = soundOrigin;
            LastSoundRadius = soundRadius;
            LastSoundTime = Time.time;

            // Monster HANYA mendengar ketika bar sudah masuk zona MERAH (>= redAlertRatio)
            if (IndicatorNormalized >= redAlertRatio || indicatorValue >= monsterAttractThreshold)
            {
                OnPlayerEcholocationEmitted?.Invoke(soundOrigin, soundRadius, IndicatorNormalized);
            }
        }

        /// <summary>
        /// Langkah kaki pemain:
        /// - Crouch: echo lebih kecil dari berjalan & TIDAK terdengar oleh monster (tidak menaikkan indicator).
        /// - Walk: echo sedang & terdengar monster.
        /// - Sprint (Lari): echo lebih besar dari berjalan (tetap lebih kecil dari lempar barang) & menarik perhatian monster lebih kuat.
        /// </summary>
        public void EmitFootstepPulse(Vector3 footPosition, bool isSprinting = false, bool isCrouching = false)
        {
            if (isCrouching)
            {
                EmitPulse(footPosition, crouchStepRadius, crouchExpandSpeed, crouchDuration, crouchRingWidth, 0.65f, Color.white, false);
                PlaySpatialSound(_footstepClip, footPosition, 0.08f, Random.Range(0.85f, 0.98f));
                return;
            }

            float radius = isSprinting ? sprintStepRadius : walkStepRadius;
            float speed = isSprinting ? sprintExpandSpeed : stepExpandSpeed;
            float duration = isSprinting ? sprintDuration : stepDuration;
            float ringW = isSprinting ? sprintRingWidth : stepRingWidth;
            float reveal = isSprinting ? 0.95f : 0.88f;

            EmitPulse(footPosition, radius, speed, duration, ringW, reveal, Color.white, true);
            PlaySpatialSound(_footstepClip, footPosition, isSprinting ? 0.50f : 0.25f, Random.Range(0.92f, 1.08f));
        }

        /// <summary>
        /// Echolocation saat mendarat dari lompatan (menyentuh tanah): ukuran besar seperti lempar barang.
        /// </summary>
        public void EmitJumpLandingPulse(Vector3 footPosition, float fallSpeed)
        {
            float intensity = Mathf.Clamp01((fallSpeed - 3f) / 10f);
            float radius = Mathf.Lerp(jumpLandBaseRadius, jumpLandMaxRadius, intensity);

            EmitPulse(footPosition, radius, jumpExpandSpeed, jumpDuration, 0.28f, 1.0f, Color.white, true);
            PlaySpatialSound(_impactClip, footPosition, 0.75f, Random.Range(0.75f, 0.9f));
        }

        /// <summary>
        /// Echolocation dari objek yang dilempar HANYA saat bertabrakan, dan makin kecil setiap pantulan berikutnya.
        /// </summary>
        public void EmitThrowBouncePulse(Vector3 impactPoint, float impactSpeed, int bounceIndex)
        {
            // Pantulan ke-1 = 100%, pantulan ke-2 = 55%, ke-3 = 30%, ke-4 = 16%, ke-5 = 9%
            float bounceMultiplier = Mathf.Pow(0.55f, Mathf.Max(0, bounceIndex - 1));
            float speedFactor = Mathf.Clamp01(impactSpeed / 12f);

            float baseRadius = Mathf.Lerp(throwFirstImpactRadius * 0.75f, throwMaxImpactRadius, speedFactor);
            float radius = baseRadius * bounceMultiplier;

            if (radius < 1.2f) return;

            float speed = Mathf.Lerp(8.5f, throwExpandSpeed, bounceMultiplier);
            float duration = Mathf.Lerp(1.0f, throwDuration, bounceMultiplier);
            float ringW = Mathf.Lerp(0.12f, throwRingWidth, bounceMultiplier);

            EmitPulse(impactPoint, radius, speed, duration, ringW, 0.98f, Color.white, true);
            PlaySpatialSound(_impactClip, impactPoint, Mathf.Clamp01(0.75f * bounceMultiplier), Random.Range(0.9f, 1.2f));
        }

        /// <summary>
        /// Gelombang echolocation merah dari langkah kaki Monster (tidak menaikkan indicator player).
        /// Tetap terlihat meskipun tubuh Monster tidak terlihat.
        /// </summary>
        public void EmitMonsterFootstepPulse(Vector3 monsterFootPos, bool isChasing)
        {
            float radius = isChasing ? 12.0f : 8.5f;
            float speed = isChasing ? 14.0f : 10.5f;
            float duration = isChasing ? 1.95f : 1.65f;
            float ringW = isChasing ? 0.26f : 0.21f;
            Color monsterRed = new Color(1f, 0.14f, 0.14f, 1f);

            EmitPulse(monsterFootPos, radius, speed, duration, ringW, 0.92f, monsterRed, false, false);
            PlaySpatialSound(_monsterStepClip, monsterFootPos, isChasing ? 0.55f : 0.35f, Random.Range(0.7f, 0.85f));
        }

        /// <summary>
        /// Gelombang echolocation merah dari langkah kaki Laba-Laba yang merangkak di dinding.
        /// </summary>
        public void EmitSpiderStepPulse(Vector3 spiderPos, bool isChasing)
        {
            float radius = isChasing ? 9.5f : 6.8f;
            float speed = isChasing ? 12.5f : 9.5f;
            float duration = isChasing ? 1.65f : 1.35f;
            float ringW = isChasing ? 0.22f : 0.18f;
            Color spiderRed = new Color(1f, 0.24f, 0.12f, 1f);

            EmitPulse(spiderPos, radius, speed, duration, ringW, 0.88f, spiderRed, false, false);
            PlaySpatialSound(_spiderStepClip, spiderPos, isChasing ? 0.42f : 0.26f, Random.Range(1.05f, 1.25f));
        }

        /// <summary>
        /// Echolocation manual tanpa benda (klik kanan / Q / R3): menghasilkan efek suara tepuk tangan.
        /// </summary>
        public void EmitClapPingPulse(Vector3 handPosition)
        {
            EmitPulse(handPosition, 18.5f, 17.5f, 2.7f, 0.26f, 0.96f, Color.white, true);
            PlaySpatialSound(_clapClip, handPosition, 0.72f, Random.Range(0.96f, 1.05f));
        }

        public void PlayThrowWhoosh(Vector3 pos)
        {
            PlaySpatialSound(_throwClip, pos, 0.35f, Random.Range(0.95f, 1.08f));
        }

        public void PlayDoorOpenSound(Vector3 pos)
        {
            PlaySpatialSound(_doorOpenClip, pos, 0.85f, 1.0f);
        }

        public void PlayDoorLockedSound(Vector3 pos)
        {
            PlaySpatialSound(_doorLockedClip, pos, 0.75f, 1.0f);
        }

        private void PlaySpatialSound(AudioClip clip, Vector3 pos, float volume, float pitch)
        {
            if (clip == null) return;

            GameObject audioObj = new GameObject("EchoAudioOneShot");
            audioObj.transform.position = pos;
            AudioSource src = audioObj.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch;
            src.spatialBlend = 0.85f;
            src.minDistance = 1.5f;
            src.maxDistance = 32f;
            src.Play();
            Destroy(audioObj, clip.length / Mathf.Max(0.1f, pitch) + 0.05f);
        }

        private void GenerateProceduralAudioClips()
        {
            int sampleRate = 44100;

            // 1. Footstep click + low thud
            int stepSamples = sampleRate / 6;
            float[] stepData = new float[stepSamples];
            for (int i = 0; i < stepSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 32f);
                float thud = Mathf.Sin(2f * Mathf.PI * 110f * t * Mathf.Exp(-t * 12f));
                float click = Mathf.Sin(2f * Mathf.PI * 620f * t) * Mathf.Exp(-t * 80f);
                stepData[i] = (thud * 0.7f + click * 0.3f) * env;
            }
            _footstepClip = AudioClip.Create("ProcFootstep", stepSamples, 1, sampleRate, false);
            _footstepClip.SetData(stepData, 0);

            // 2. Impact bounce + sonar resonance
            int impactSamples = sampleRate / 3;
            float[] impactData = new float[impactSamples];
            for (int i = 0; i < impactSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 16f);
                float ping = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.5f +
                             Mathf.Sin(2f * Mathf.PI * 1040f * t) * 0.25f +
                             Mathf.Sin(2f * Mathf.PI * 190f * t * Mathf.Exp(-t * 8f)) * 0.4f;
                impactData[i] = ping * env;
            }
            _impactClip = AudioClip.Create("ProcImpact", impactSamples, 1, sampleRate, false);
            _impactClip.SetData(impactData, 0);

            // 3. Throw whoosh
            int throwSamples = sampleRate / 7;
            float[] throwData = new float[throwSamples];
            for (int i = 0; i < throwSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Sin(Mathf.PI * (i / (float)throwSamples));
                float sweep = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 160f, i / (float)throwSamples) * t);
                throwData[i] = sweep * env * 0.4f;
            }
            _throwClip = AudioClip.Create("ProcThrow", throwSamples, 1, sampleRate, false);
            _throwClip.SetData(throwData, 0);

            // 4. Heavy monster footstep
            int monsterSamples = sampleRate / 4;
            float[] monsterData = new float[monsterSamples];
            for (int i = 0; i < monsterSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 18f);
                float growlThud = Mathf.Sin(2f * Mathf.PI * 65f * t) * 0.8f +
                                  Mathf.Sin(2f * Mathf.PI * 130f * t) * 0.3f;
                monsterData[i] = growlThud * env;
            }
            _monsterStepClip = AudioClip.Create("ProcMonsterStep", monsterSamples, 1, sampleRate, false);
            _monsterStepClip.SetData(monsterData, 0);

            // 5. Hand clap (efek suara tepuk tangan untuk echo klik kanan tanpa benda)
            int clapSamples = sampleRate / 4;
            float[] clapData = new float[clapSamples];
            System.Random rng = new System.Random(1337);
            float prevNoise = 0f;
            for (int i = 0; i < clapSamples; i++)
            {
                float t = (float)i / sampleRate;
                float rawNoise = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Bandpass ringan untuk karakter suara telapak tangan
                float crispNoise = rawNoise - prevNoise * 0.55f;
                prevNoise = rawNoise;

                float hit1 = Mathf.Exp(-t * 165f);
                float hit2 = t >= 0.011f ? Mathf.Exp(-(t - 0.011f) * 140f) * 0.85f : 0f;
                float hit3 = t >= 0.023f ? Mathf.Exp(-(t - 0.023f) * 62f) * 0.75f : 0f;
                float tail = Mathf.Exp(-t * 24f) * 0.30f;

                float cavityTone = (Mathf.Sin(2f * Mathf.PI * 420f * t) * 0.28f
                                  + Mathf.Sin(2f * Mathf.PI * 1080f * t) * 0.22f) * Mathf.Exp(-t * 75f);

                float env = hit1 + hit2 + hit3 + tail;
                clapData[i] = Mathf.Clamp(crispNoise * env * 0.85f + cavityTone, -1f, 1f);
            }
            _clapClip = AudioClip.Create("ProcClap", clapSamples, 1, sampleRate, false);
            _clapClip.SetData(clapData, 0);

            // 6. Door unlock & heavy slide open sound
            int doorOpenSamples = Mathf.RoundToInt(sampleRate * 0.68f);
            float[] doorOpenData = new float[doorOpenSamples];
            for (int i = 0; i < doorOpenSamples; i++)
            {
                float t = (float)i / sampleRate;
                float latchEnv = Mathf.Exp(-t * 48f);
                float latchClick = (Mathf.Sin(2f * Mathf.PI * 760f * t) * 0.55f
                                  + Mathf.Sin(2f * Mathf.PI * 1380f * t) * 0.35f) * latchEnv;

                float slideT = Mathf.Max(0f, t - 0.06f);
                float slideEnv = t > 0.06f ? Mathf.Sin(Mathf.Clamp01(slideT / 0.60f) * Mathf.PI) : 0f;
                float slideFreq = Mathf.Lerp(58f, 118f, Mathf.Clamp01(slideT / 0.60f));
                float slideHum = (Mathf.Sin(2f * Mathf.PI * slideFreq * slideT) * 0.55f
                                + Mathf.Sin(2f * Mathf.PI * (slideFreq * 2.1f) * slideT) * 0.22f) * slideEnv;

                float scrapeNoise = (float)(rng.NextDouble() * 2.0 - 1.0) * slideEnv * 0.14f;
                doorOpenData[i] = Mathf.Clamp(latchClick + slideHum + scrapeNoise, -1f, 1f);
            }
            _doorOpenClip = AudioClip.Create("ProcDoorOpen", doorOpenSamples, 1, sampleRate, false);
            _doorOpenClip.SetData(doorOpenData, 0);

            // 7. Door locked rattle sound (untuk Level 3 jika belum membawa kunci)
            int doorLockedSamples = Mathf.RoundToInt(sampleRate * 0.26f);
            float[] doorLockedData = new float[doorLockedSamples];
            for (int i = 0; i < doorLockedSamples; i++)
            {
                float t = (float)i / sampleRate;
                float clunk1 = Mathf.Exp(-t * 45f);
                float clunk2 = t >= 0.11f ? Mathf.Exp(-(t - 0.11f) * 48f) * 0.85f : 0f;
                float metallic = Mathf.Sin(2f * Mathf.PI * 185f * t) * 0.6f
                               + Mathf.Sin(2f * Mathf.PI * 440f * t) * 0.35f;
                float rattleNoise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.22f;
                doorLockedData[i] = Mathf.Clamp((metallic + rattleNoise) * (clunk1 + clunk2), -1f, 1f);
            }
            _doorLockedClip = AudioClip.Create("ProcDoorLocked", doorLockedSamples, 1, sampleRate, false);
            _doorLockedClip.SetData(doorLockedData, 0);

            // 8. Spider skitter step sound (ketukan kaki cepat saat merangkak di dinding)
            int spiderSamples = sampleRate / 8;
            float[] spiderData = new float[spiderSamples];
            for (int i = 0; i < spiderSamples; i++)
            {
                float t = (float)i / sampleRate;
                float tap1 = Mathf.Exp(-t * 180f);
                float tap2 = t >= 0.032f ? Mathf.Exp(-(t - 0.032f) * 190f) * 0.75f : 0f;
                float tap3 = t >= 0.068f ? Mathf.Exp(-(t - 0.068f) * 170f) * 0.65f : 0f;
                float chitter = Mathf.Sin(2f * Mathf.PI * 820f * t) * 0.45f
                              + Mathf.Sin(2f * Mathf.PI * 1650f * t) * 0.25f
                              + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
                spiderData[i] = Mathf.Clamp(chitter * (tap1 + tap2 + tap3), -1f, 1f);
            }
            _spiderStepClip = AudioClip.Create("ProcSpiderStep", spiderSamples, 1, sampleRate, false);
            _spiderStepClip.SetData(spiderData, 0);
        }
    }
}
