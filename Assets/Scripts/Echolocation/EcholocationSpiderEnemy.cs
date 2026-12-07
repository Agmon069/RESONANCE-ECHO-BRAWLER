using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace EcholocationGame
{
    public class EcholocationSpiderEnemy : MonoBehaviour
    {
        public enum SpiderState
        {
            WallPatrol = 0,
            InvestigatingEcho = 1,
            Searching = 2
        }

        [Header("Status Laba-Laba")]
        public SpiderState currentState = SpiderState.WallPatrol;
        public Vector3 targetEchoPosition;

        [Header("Kecepatan & Merangkak Dinding")]
        public float patrolSpeed = 2.6f;
        public float investigateSpeed = 4.2f;
        public float maxChaseSpeed = 6.2f;
        public float turnSpeed = 9.0f;
        public float surfaceOffset = 0.24f;
        public float wallProbeDistance = 1.6f;
        public float wallStickDistance = 1.9f;
        public float fallGravity = 16.0f;

        [Header("Visibility & Outliner")]
        public bool visibleOnlyWhenScannedByPlayer = true;
        public Color spiderOutlineColor = new Color(1.0f, 0.22f, 0.12f, 1.0f);
        [Range(0f, 1f)]
        public float baseOutlineVisibility = 0f;

        [Header("Model & Animasi Laba-Laba (Assets/Models/labalaba.fbx)")]
        public GameObject spiderModelPrefab;
        public AnimationClip idleClip;
        public AnimationClip walkClip;
        public AnimationClip runClip;
        public AnimationClip attackClip;
        public float desiredSpiderSpan = 1.55f;

        [Header("Wall Patrol Points (Dinding & Lantai)")]
        public Vector3[] wallPatrolPoints = new Vector3[]
        {
            new Vector3(-16.6f, 2.5f, 2.0f),
            new Vector3(-16.6f, 2.8f, 14.0f),
            new Vector3(-9.2f,  2.4f, 14.0f),
            new Vector3( 9.2f,  2.6f, 10.0f),
            new Vector3(16.6f,  2.5f, 4.0f)
        };

        private Vector3 _spawnPosition;
        private Vector3 _spawnNormal = Vector3.right;
        private Vector3 _surfaceNormal = Vector3.right;
        private int _currentPatrolIndex = 0;
        private float _searchTimer = 0f;
        private float _stepAccum = 0f;
        private float _fallSpeed = 0f;
        private bool _isGroundedOnSurface = true;
        private float _proceduralLegTimer = 0f;

        private Transform _visualRoot;
        private SphereCollider _bodyCollider;
        private Animator _spiderAnimator;
        private PlayableGraph _playableGraph;
        private AnimationMixerPlayable _mixerPlayable;
        private readonly AnimationClipPlayable[] _clipPlayables = new AnimationClipPlayable[4];
        private readonly AnimationClip[] _boundClips = new AnimationClip[4];
        private readonly float[] _clipWeights = new float[4];
        private readonly float[] _clipTimers = new float[4];
        private bool _graphValid;

        private readonly List<EcholocationSurface> _surfaces = new List<EcholocationSurface>();
        private readonly List<Renderer> _renderers = new List<Renderer>();

        private void OnValidate()
        {
            LoadSpiderAssetsInEditor();
        }

        private void Awake()
        {
            _spawnPosition = transform.position;
            EnsureCollider();
            LoadSpiderAssetsInEditor();
            BuildSpiderVisuals();
        }

        private void OnEnable()
        {
            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.OnPlayerEcholocationEmitted -= HandleEcholocationDetected;
                EcholocationManager.Instance.OnPlayerEcholocationEmitted += HandleEcholocationDetected;
            }
        }

        private void Start()
        {
            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.OnPlayerEcholocationEmitted -= HandleEcholocationDetected;
                EcholocationManager.Instance.OnPlayerEcholocationEmitted += HandleEcholocationDetected;
                EcholocationManager.Instance.EmitSpiderStepPulse(transform.position, false);
            }
        }

        private void OnDisable()
        {
            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.OnPlayerEcholocationEmitted -= HandleEcholocationDetected;
            }
        }

        private void OnDestroy()
        {
            DestroyPlayableGraph();
        }

        private void EnsureCollider()
        {
            _bodyCollider = GetComponent<SphereCollider>();
            if (_bodyCollider == null)
            {
                _bodyCollider = gameObject.AddComponent<SphereCollider>();
            }
            _bodyCollider.radius = 0.42f;
            _bodyCollider.isTrigger = true;
        }

        public void LoadSpiderAssetsInEditor()
        {
#if UNITY_EDITOR
            const string spiderPath = "Assets/Models/labalaba.fbx";
            Object[] subAssets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(spiderPath);
            if (subAssets == null || subAssets.Length == 0) return;

            if (spiderModelPrefab == null)
            {
                spiderModelPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(spiderPath);
            }

            foreach (Object obj in subAssets)
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    string lower = clip.name.ToLowerInvariant();
                    if (idleClip == null && lower.Contains("idle")) idleClip = clip;
                    else if (walkClip == null && lower.Contains("walk")) walkClip = clip;
                    else if (runClip == null && lower.Contains("run")) runClip = clip;
                    else if (attackClip == null && lower.Contains("attack")) attackClip = clip;
                }
            }
#endif
        }

        public void ConfigureForLevel(Vector3 spawnPos, Vector3 initialNormal, Vector3[] patrolPts)
        {
            _spawnPosition = spawnPos;
            _spawnNormal = initialNormal.sqrMagnitude > 0.01f ? initialNormal.normalized : Vector3.right;
            _surfaceNormal = _spawnNormal;
            wallPatrolPoints = patrolPts;
            _currentPatrolIndex = 0;
            currentState = SpiderState.WallPatrol;
            _searchTimer = 0f;
            _stepAccum = 0f;
            _fallSpeed = 0f;
            _isGroundedOnSurface = true;

            transform.position = spawnPos;
            Vector3 initForward = Vector3.ProjectOnPlane(Vector3.forward, _surfaceNormal);
            if (initForward.sqrMagnitude < 0.01f) initForward = Vector3.ProjectOnPlane(Vector3.up, _surfaceNormal);
            transform.rotation = Quaternion.LookRotation(initForward.normalized, _surfaceNormal);
        }

        private void HandleEcholocationDetected(Vector3 echoOrigin, float echoRadius, float indicatorNormalized)
        {
            targetEchoPosition = echoOrigin;
            currentState = SpiderState.InvestigatingEcho;
            _searchTimer = Mathf.Lerp(2.8f, 5.5f, indicatorNormalized);
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            if (EcholocationExitDoor.Instance != null && EcholocationExitDoor.Instance.isGoalReached) return;

            float dt = Time.deltaTime;
            float indicator01 = EcholocationManager.Instance != null ? EcholocationManager.Instance.IndicatorNormalized : 0f;
            float whiteCalmRatio = EcholocationManager.Instance != null ? EcholocationManager.Instance.whiteCalmRatio : 0.15f;

            if (indicator01 < whiteCalmRatio && currentState != SpiderState.WallPatrol)
            {
                currentState = SpiderState.WallPatrol;
                _searchTimer = 0f;
            }

            Vector3 desiredTarget = transform.position;
            float moveSpeed = patrolSpeed;

            if (currentState == SpiderState.InvestigatingEcho)
            {
                desiredTarget = targetEchoPosition;
                moveSpeed = Mathf.Lerp(investigateSpeed, maxChaseSpeed, indicator01);

                if (Vector3.Distance(transform.position, targetEchoPosition) < 1.35f)
                {
                    currentState = SpiderState.Searching;
                }
            }
            else if (currentState == SpiderState.Searching)
            {
                _searchTimer -= dt;
                moveSpeed = 0f;
                transform.Rotate(_surfaceNormal, Mathf.Sin(Time.time * 4.2f) * 85f * dt, Space.World);
                if (_searchTimer <= 0f)
                {
                    currentState = SpiderState.WallPatrol;
                }
            }
            else if (wallPatrolPoints != null && wallPatrolPoints.Length > 0)
            {
                desiredTarget = wallPatrolPoints[_currentPatrolIndex];
                if (Vector3.Distance(transform.position, desiredTarget) < 1.85f)
                {
                    _currentPatrolIndex = (_currentPatrolIndex + 1) % wallPatrolPoints.Length;
                    desiredTarget = wallPatrolPoints[_currentPatrolIndex];
                }
            }

            bool nearPlayer = CheckPlayerCatchAndProximity(out float distToPlayer);
            MoveOnWallsAndSurfaces(desiredTarget, moveSpeed, dt);
            UpdateAnimationsAndOutline(moveSpeed, distToPlayer, dt);

            if (nearPlayer)
            {
                HandlePlayerCaught();
            }
        }

        private void MoveOnWallsAndSurfaces(Vector3 targetPos, float speed, float dt)
        {
            if (speed <= 0.05f) return;

            Vector3 toTarget = targetPos - transform.position;
            Vector3 desiredTangent = Vector3.ProjectOnPlane(toTarget, _surfaceNormal);

            // Jika target berada di lantai/dinding lain dan spider masih menempel di dinding tegak, arahkan turun/melintasi dinding
            if (desiredTangent.sqrMagnitude < 0.02f)
            {
                desiredTangent = Vector3.ProjectOnPlane(Vector3.down, _surfaceNormal);
                if (desiredTangent.sqrMagnitude < 0.02f)
                {
                    desiredTangent = transform.forward;
                }
            }
            desiredTangent.Normalize();

            Vector3 beforePos = transform.position;
            float moveDist = speed * dt;

            // 1. Cek apakah ada dinding di depan (transisi Lantai -> Dinding atau Dinding -> Dinding sudut dalam)
            if (SphereCastWorld(transform.position, 0.34f, desiredTangent, out RaycastHit frontHit, moveDist + wallProbeDistance * 0.65f))
            {
                if (Vector3.Angle(_surfaceNormal, frontHit.normal) > 20f)
                {
                    _surfaceNormal = Vector3.Slerp(_surfaceNormal, frontHit.normal, Mathf.Clamp01(dt * 14f)).normalized;
                    transform.position = frontHit.point + frontHit.normal * surfaceOffset;
                    _isGroundedOnSurface = true;
                    _fallSpeed = 0f;
                }
                else
                {
                    transform.position += desiredTangent * (Mathf.Max(0f, frontHit.distance - surfaceOffset));
                }
            }
            else
            {
                transform.position += desiredTangent * moveDist;
            }

            // 2. Tempelkan kaki laba-laba ke permukaan di bawahnya (-_surfaceNormal) agar terus merangkak di dinding
            Vector3 probeOrigin = transform.position + _surfaceNormal * 0.35f;
            if (SphereCastWorld(probeOrigin, 0.30f, -_surfaceNormal, out RaycastHit downHit, wallStickDistance))
            {
                _surfaceNormal = Vector3.Slerp(_surfaceNormal, downHit.normal, Mathf.Clamp01(dt * 12f)).normalized;
                transform.position = downHit.point + _surfaceNormal * surfaceOffset;
                _isGroundedOnSurface = true;
                _fallSpeed = 0f;
            }
            else
            {
                // Coba membungkus tepi dinding cembung (convex edge) sebelum jatuh ke lantai
                Vector3 wrapDir = (-_surfaceNormal - desiredTangent * 0.85f).normalized;
                if (SphereCastWorld(probeOrigin + desiredTangent * 0.25f, 0.30f, wrapDir, out RaycastHit edgeHit, wallStickDistance * 1.1f))
                {
                    _surfaceNormal = Vector3.Slerp(_surfaceNormal, edgeHit.normal, Mathf.Clamp01(dt * 10f)).normalized;
                    transform.position = edgeHit.point + _surfaceNormal * surfaceOffset;
                    _isGroundedOnSurface = true;
                    _fallSpeed = 0f;
                }
                else
                {
                    // Lepas dari tepi tinggi -> turun halus ke lantai
                    _isGroundedOnSurface = false;
                    _surfaceNormal = Vector3.Slerp(_surfaceNormal, Vector3.up, Mathf.Clamp01(dt * 6f)).normalized;
                    _fallSpeed += fallGravity * dt;
                    transform.position += Vector3.down * (_fallSpeed * dt);
                    if (transform.position.y < surfaceOffset)
                    {
                        Vector3 p = transform.position;
                        p.y = surfaceOffset;
                        transform.position = p;
                        _surfaceNormal = Vector3.up;
                        _fallSpeed = 0f;
                        _isGroundedOnSurface = true;
                    }
                }
            }

            // Hindari keluar jauh dari atas dinding arena
            if (transform.position.y > 4.0f)
            {
                Vector3 clamped = transform.position;
                clamped.y = 4.0f;
                transform.position = clamped;
            }

            // Orientasikan badan laba-laba rata pada dinding/lantai menghadap arah gerak
            Vector3 alignedForward = Vector3.ProjectOnPlane(desiredTangent, _surfaceNormal);
            if (alignedForward.sqrMagnitude < 0.001f)
            {
                alignedForward = Vector3.ProjectOnPlane(transform.forward, _surfaceNormal);
            }
            if (alignedForward.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(alignedForward.normalized, _surfaceNormal);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * dt);
            }

            // Langkah echo laba-laba saat merangkak
            float stepMoved = Vector3.Distance(beforePos, transform.position);
            if (_isGroundedOnSurface && stepMoved > 0.001f)
            {
                _stepAccum += stepMoved;
                float interval = currentState == SpiderState.InvestigatingEcho ? 1.15f : 1.55f;
                if (_stepAccum >= interval)
                {
                    _stepAccum -= interval;
                    if (EcholocationManager.Instance != null)
                    {
                        EcholocationManager.Instance.EmitSpiderStepPulse(transform.position, currentState == SpiderState.InvestigatingEcho);
                    }
                }
            }
        }

        private bool SphereCastWorld(Vector3 origin, float radius, Vector3 dir, out RaycastHit bestHit, float maxDist)
        {
            bestHit = default;
            RaycastHit[] hits = Physics.SphereCastAll(origin, radius, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return false;

            float minD = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c == _bodyCollider) continue;
                if (c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<EcholocationPlayerController>() != null) continue;
                if (c.GetComponentInParent<ThrowableEchoObject>() != null) continue;
                if (c.GetComponentInParent<EcholocationEnemy>() != null) continue;
                if (hits[i].distance < minD)
                {
                    minD = hits[i].distance;
                    bestHit = hits[i];
                    found = true;
                }
            }
            return found;
        }

        private bool CheckPlayerCatchAndProximity(out float distToPlayer)
        {
            distToPlayer = 999f;
            EcholocationPlayerController player = FindFirstObjectByType<EcholocationPlayerController>();
            if (player == null) return false;

            distToPlayer = Vector3.Distance(transform.position, player.transform.position);
            return distToPlayer < 1.30f;
        }

        private void HandlePlayerCaught()
        {
            EcholocationEnemy.TriggerCatchFlash();

            EcholocationPlayerController player = FindFirstObjectByType<EcholocationPlayerController>();
            if (player != null)
            {
                Vector3 levelSpawn = EcholocationMapGenerator.GetPlayerSpawnPosition(ResonanceEchoSettings.CurrentLevel);
                CharacterController playerCC = player.GetComponent<CharacterController>();
                if (playerCC != null) playerCC.enabled = false;
                player.transform.position = levelSpawn;
                player.transform.rotation = Quaternion.identity;
                if (playerCC != null) playerCC.enabled = true;
                player.ResetGroundingState();

                if (EcholocationManager.Instance != null)
                {
                    EcholocationManager.Instance.indicatorValue = 0f;
                    EcholocationManager.Instance.EmitSpiderStepPulse(player.transform.position, true);
                }
            }

            _surfaceNormal = _spawnNormal;
            transform.position = _spawnPosition;
            currentState = SpiderState.WallPatrol;
        }

        private void UpdateAnimationsAndOutline(float currentSpeed, float distToPlayer, float dt)
        {
            if (_graphValid && _playableGraph.IsValid())
            {
                // 0 = Idle, 1 = Walk, 2 = Run, 3 = Attack
                int activeIdx;
                if (distToPlayer < 2.2f && currentState == SpiderState.InvestigatingEcho && _boundClips[3] != null)
                {
                    activeIdx = 3;
                }
                else if (currentSpeed < 0.12f || currentState == SpiderState.Searching)
                {
                    activeIdx = 0;
                }
                else if (currentState == SpiderState.InvestigatingEcho && currentSpeed >= 3.8f)
                {
                    activeIdx = 2;
                }
                else
                {
                    activeIdx = 1;
                }

                if (_boundClips[activeIdx] == null)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        if (_boundClips[i] != null) { activeIdx = i; break; }
                    }
                }

                float[] rates =
                {
                    1.0f,
                    Mathf.Max(0.85f, currentSpeed / 2.2f),
                    Mathf.Max(1.0f, currentSpeed / 3.8f),
                    1.25f
                };

                float totalW = 0f;
                for (int i = 0; i < 4; i++)
                {
                    float targetW = (i == activeIdx && _boundClips[i] != null) ? 1f : 0f;
                    _clipWeights[i] = Mathf.MoveTowards(_clipWeights[i], targetW, dt * 9f);
                    totalW += _clipWeights[i];

                    if (_boundClips[i] != null && _clipPlayables[i].IsValid())
                    {
                        _clipTimers[i] += dt * rates[i];
                        float len = Mathf.Max(0.05f, _boundClips[i].length);
                        _clipPlayables[i].SetTime(Mathf.Repeat(_clipTimers[i], len));
                    }
                }

                if (totalW > 0.001f)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        if (_clipPlayables[i].IsValid())
                        {
                            _mixerPlayable.SetInputWeight(i, _clipWeights[i] / totalW);
                        }
                    }
                }
            }
            else if (_visualRoot != null)
            {
                _proceduralLegTimer += dt * Mathf.Max(1.5f, currentSpeed * 3.0f);
                _visualRoot.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(_proceduralLegTimer)) * 0.04f, 0f);
            }

            for (int i = 0; i < _renderers.Count; i++)
            {
                if (_renderers[i] != null && !_renderers[i].enabled) _renderers[i].enabled = true;
            }

            foreach (EcholocationSurface surf in _surfaces)
            {
                if (surf == null) continue;
                surf.edgeColor = spiderOutlineColor;
                surf.alwaysVisibleEdge = visibleOnlyWhenScannedByPlayer ? 0f : baseOutlineVisibility;
                surf.receiveMonsterEcho = !visibleOnlyWhenScannedByPlayer;
                surf.edgeWidth = currentState == SpiderState.InvestigatingEcho ? 2.35f : 1.95f;
                surf.ApplySetup();
            }
        }

        public void BuildSpiderVisuals()
        {
            DestroyPlayableGraph();

            Transform existing = transform.Find("SpiderVisual_Root");
            if (existing != null)
            {
                if (Application.isPlaying) Destroy(existing.gameObject);
                else DestroyImmediate(existing.gameObject);
            }
            _surfaces.Clear();
            _renderers.Clear();
            _spiderAnimator = null;

            GameObject root = new GameObject("SpiderVisual_Root");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.zero;
            _visualRoot = root.transform;

            LoadSpiderAssetsInEditor();

            if (spiderModelPrefab != null)
            {
                BuildFbxSpiderModel();
            }
            else
            {
                BuildFallbackSpiderPrimitives();
            }
        }

        private void BuildFbxSpiderModel()
        {
            GameObject pivotObj = new GameObject("Spider_CenterPivot");
            pivotObj.transform.SetParent(_visualRoot, false);
            pivotObj.transform.localPosition = Vector3.zero;
            pivotObj.transform.localRotation = Quaternion.identity;
            pivotObj.transform.localScale = Vector3.one;

            GameObject spiderObj = Instantiate(spiderModelPrefab, pivotObj.transform, false);
            spiderObj.name = "Spider_Labalaba_Model";
            spiderObj.transform.localPosition = Vector3.zero;
            spiderObj.transform.localRotation = Quaternion.identity;
            spiderObj.transform.localScale = Vector3.one;

            Collider[] cols = spiderObj.GetComponentsInChildren<Collider>(true);
            foreach (Collider c in cols)
            {
                if (c == null) continue;
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }

            _spiderAnimator = spiderObj.GetComponentInChildren<Animator>();
            if (_spiderAnimator == null)
            {
                _spiderAnimator = spiderObj.AddComponent<Animator>();
            }
            _spiderAnimator.applyRootMotion = false;
            _spiderAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (Application.isPlaying)
            {
                _spiderAnimator.Update(0f);
            }

            Renderer[] renderers = spiderObj.GetComponentsInChildren<Renderer>(true);
            Bounds combined = new Bounds();
            bool hasBounds = false;
            Renderer bodyRend = null;
            Renderer eyeRend = null;

            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                r.enabled = true;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;

                EcholocationSurface surf = r.GetComponent<EcholocationSurface>();
                if (surf == null) surf = r.gameObject.AddComponent<EcholocationSurface>();
                surf.shapeMode = EchoShapeMode.Sphere;
                surf.primitiveKind = EchoPrimitiveKind.ExistingMesh;
                surf.edgeColor = spiderOutlineColor;
                surf.alwaysVisibleEdge = visibleOnlyWhenScannedByPlayer ? 0f : baseOutlineVisibility;
                surf.receiveMonsterEcho = !visibleOnlyWhenScannedByPlayer;
                surf.edgeWidth = 1.95f;
                surf.ApplySetup();

                _surfaces.Add(surf);
                _renderers.Add(r);

                Bounds b = r.bounds;
                if (b.size.sqrMagnitude > 0.0001f)
                {
                    if (!hasBounds) { combined = b; hasBounds = true; }
                    else combined.Encapsulate(b);
                }

                string lower = r.name.ToLowerInvariant();
                if (eyeRend == null && (lower.Contains("yeux") || lower.Contains("eye"))) eyeRend = r;
                else if (bodyRend == null && lower.Contains("spider")) bodyRend = r;
            }

            if (hasBounds)
            {
                // Pusat mesh di Blender bisa beroffset jauh -> geser spiderObj agar berada tepat di pivot lokal
                Vector3 localCenter = pivotObj.transform.InverseTransformPoint(combined.center);
                Vector3 localMin = pivotObj.transform.InverseTransformPoint(combined.min);
                spiderObj.transform.localPosition = new Vector3(-localCenter.x, -localMin.y - surfaceOffset * 0.7f, -localCenter.z);

                // Orientasikan wajah (mata) mengarah ke +Z
                if (bodyRend != null && eyeRend != null)
                {
                    Vector3 eyeDir = pivotObj.transform.InverseTransformPoint(eyeRend.bounds.center) - pivotObj.transform.InverseTransformPoint(bodyRend.bounds.center);
                    eyeDir.y = 0f;
                    if (eyeDir.sqrMagnitude > 0.0001f)
                    {
                        if (Mathf.Abs(eyeDir.z) >= Mathf.Abs(eyeDir.x))
                        {
                            if (eyeDir.z < 0f) pivotObj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                        }
                        else
                        {
                            float yaw = eyeDir.x > 0f ? -90f : 90f;
                            pivotObj.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                        }
                    }
                }

                float horizSpan = Mathf.Max(combined.size.x, combined.size.z);
                if (horizSpan > 0.05f)
                {
                    float scaleFactor = Mathf.Clamp(desiredSpiderSpan / horizSpan, 0.15f, 4.0f);
                    pivotObj.transform.localScale = Vector3.one * scaleFactor;
                }
            }

            if (Application.isPlaying)
            {
                SetupPlayableGraph(_spiderAnimator);
            }
        }

        private void BuildFallbackSpiderPrimitives()
        {
            GameObject abdomen = EcholocationMeshBuilder.CreateSphere("Spider_Abdomen", Vector3.zero, new Vector3(0.65f, 0.50f, 0.85f), _visualRoot, 0f);
            abdomen.transform.localPosition = new Vector3(0f, 0.18f, -0.35f);
            RegisterFallbackRenderer(abdomen);

            GameObject head = EcholocationMeshBuilder.CreateSphere("Spider_Head", Vector3.zero, new Vector3(0.45f, 0.36f, 0.48f), _visualRoot, 0f);
            head.transform.localPosition = new Vector3(0f, 0.16f, 0.25f);
            RegisterFallbackRenderer(head);
        }

        private void RegisterFallbackRenderer(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }
            EcholocationSurface s = go.GetComponent<EcholocationSurface>();
            if (s != null)
            {
                s.edgeColor = spiderOutlineColor;
                s.alwaysVisibleEdge = 0f;
                s.receiveMonsterEcho = !visibleOnlyWhenScannedByPlayer;
                s.ApplySetup();
                _surfaces.Add(s);
            }
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) _renderers.Add(r);
        }

        private void SetupPlayableGraph(Animator animator)
        {
            DestroyPlayableGraph();
            if (animator == null) return;

            _boundClips[0] = idleClip != null ? idleClip : (walkClip != null ? walkClip : runClip);
            _boundClips[1] = walkClip != null ? walkClip : (runClip != null ? runClip : idleClip);
            _boundClips[2] = runClip != null ? runClip : (walkClip != null ? walkClip : idleClip);
            _boundClips[3] = attackClip != null ? attackClip : _boundClips[2];

            bool hasAny = false;
            for (int i = 0; i < 4; i++)
            {
                if (_boundClips[i] != null) hasAny = true;
                _clipWeights[i] = 0f;
                _clipTimers[i] = 0f;
            }
            if (!hasAny) return;

            _playableGraph = PlayableGraph.Create("SpiderEcholocationAnimGraph");
            _playableGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _mixerPlayable = AnimationMixerPlayable.Create(_playableGraph, 4);

            for (int i = 0; i < 4; i++)
            {
                if (_boundClips[i] != null)
                {
                    AnimationClipPlayable cp = AnimationClipPlayable.Create(_playableGraph, _boundClips[i]);
                    cp.SetSpeed(0d);
                    _playableGraph.Connect(cp, 0, _mixerPlayable, i);
                    _clipPlayables[i] = cp;
                }
            }

            int startIdx = _boundClips[1] != null ? 1 : 0;
            _clipWeights[startIdx] = 1f;
            _mixerPlayable.SetInputWeight(startIdx, 1f);

            AnimationPlayableOutput output = AnimationPlayableOutput.Create(_playableGraph, "SpiderAnimation", animator);
            output.SetSourcePlayable(_mixerPlayable);
            _playableGraph.Play();
            _graphValid = true;
        }

        private void DestroyPlayableGraph()
        {
            if (_graphValid && _playableGraph.IsValid())
            {
                _playableGraph.Destroy();
            }
            _graphValid = false;
        }
    }
}
