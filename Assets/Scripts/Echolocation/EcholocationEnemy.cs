using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace EcholocationGame
{
    [RequireComponent(typeof(NavMeshAgent))]
    public class EcholocationEnemy : MonoBehaviour
    {
        public enum EnemyState
        {
            Patrol = 0,
            ApproachingEcholocation = 1,
            SearchingLastEcho = 2
        }

        [Header("Status Monster")]
        public EnemyState currentState = EnemyState.Patrol;
        public Vector3 targetEchoPosition;

        [Header("Kecepatan Gerak")]
        public float patrolSpeed = 2.0f;
        public float baseInvestigateSpeed = 3.8f;
        public float maxChaseSpeed = 7.4f;
        public float rotationSpeed = 7.0f;
        public float gravity = -19.6f;

        [Header("Visibility & Outliner Merah Settings")]
        [Tooltip("Jika true, tubuh Monster hanya terlihat saat terkena gelombang echolocation dari player/lemparan")]
        public bool visibleOnlyWhenScannedByPlayer = true;
        public Color redOutlineColor = new Color(1.0f, 0.12f, 0.12f, 1.0f);
        [Range(0f, 1f)]
        public float baseRedOutlineVisibility = 0.0f;

        [Header("Model & Animasi Serigala (Assets/Models/serigala.fbx)")]
        public GameObject wolfModelPrefab;
        public AnimationClip idleClip;
        public AnimationClip creepClip;
        public AnimationClip walkClip;
        public AnimationClip runClip;
        public AnimationClip sitClip;
        public float desiredWolfHeight = 1.18f;

        [Header("Patrol Waypoints")]
        public Vector3[] patrolPoints = new Vector3[]
        {
            new Vector3(-8f, 1.1f, 8f),
            new Vector3( 8f, 1.1f, 8f),
            new Vector3( 8f, 1.1f, 22f),
            new Vector3(-8f, 1.1f, 22f),
            new Vector3( 0f, 1.1f, 3f)
        };

        private NavMeshAgent _agent;
        private CharacterController _controller;
        private Vector3 _spawnPosition;
        private int _currentPatrolIndex = 0;
        private float _searchTimer = 0f;
        private float _stepDistanceAccum = 0f;
        private float _verticalVelocity = 0f;
        private float _animTime = 0f;
        private Vector3 _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
        private float _patrolStuckTimer = 0f;

        // Visual body parts & Wolf animation graph
        private Transform _visualRoot;
        private Transform _headPart;
        private Transform _leftArmPart;
        private Transform _rightArmPart;
        private bool _usingWolfModel;
        private Animator _wolfAnimator;
        private PlayableGraph _playableGraph;
        private AnimationMixerPlayable _mixerPlayable;
        private readonly AnimationClipPlayable[] _clipPlayables = new AnimationClipPlayable[4];
        private readonly AnimationClip[] _boundClips = new AnimationClip[4];
        private readonly float[] _clipWeights = new float[4];
        private readonly float[] _clipTimers = new float[4];
        private bool _graphValid;

        private readonly List<EcholocationSurface> _enemySurfaces = new List<EcholocationSurface>();
        private readonly List<Renderer> _enemyRenderers = new List<Renderer>();

        // Player catch event
        public static float LastCatchTime { get; private set; } = -100f;

        public static void TriggerCatchFlash()
        {
            LastCatchTime = Time.time;
        }

        private void OnValidate()
        {
            LoadWolfAssetsInEditor();
        }

        private void Awake()
        {
            InitializeNavMeshAgent();
            _spawnPosition = transform.position;
            LoadWolfAssetsInEditor();
            BuildRedOutlinedMonsterVisuals();
        }

        private void InitializeNavMeshAgent()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (_agent == null)
            {
                _agent = gameObject.AddComponent<NavMeshAgent>();
            }
            _agent.agentTypeID = 0;
            _agent.radius = 0.42f;
            _agent.height = 1.9f;
            _agent.baseOffset = 0f;
            _agent.speed = patrolSpeed;
            _agent.angularSpeed = Mathf.Max(360f, rotationSpeed * 65f);
            _agent.acceleration = 28f;
            _agent.stoppingDistance = 0.25f;
            _agent.autoBraking = false;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            _agent.updatePosition = true;
            _agent.updateRotation = true;

            _controller = GetComponent<CharacterController>();
            if (_controller != null)
            {
                _controller.enabled = false;
            }
        }

        private bool UsesGroundNavPivot()
        {
            return _agent != null || GetComponent<NavMeshAgent>() != null;
        }

        private bool EnsureAgentOnNavMesh(Vector3 preferredPos)
        {
            if (_agent == null) InitializeNavMeshAgent();
            if (_agent == null || !_agent.enabled) return false;
            if (_agent.isOnNavMesh) return true;

            if (NavMesh.SamplePosition(preferredPos, out NavMeshHit hit, 6.0f, NavMesh.AllAreas))
            {
                _agent.enabled = false;
                transform.position = hit.position;
                _agent.enabled = true;
                if (_agent.isOnNavMesh)
                {
                    _agent.Warp(hit.position);
                }
                return _agent.isOnNavMesh;
            }
            return false;
        }

        private Vector3 GetFootWorldPosition()
        {
            if (UsesGroundNavPivot())
            {
                return transform.position + Vector3.up * 0.06f;
            }
            float offset = _controller != null ? (_controller.center.y - _controller.height * 0.5f) : -1.0f;
            return new Vector3(transform.position.x, transform.position.y + offset + 0.06f, transform.position.z);
        }

        public void LoadWolfAssetsInEditor()
        {
#if UNITY_EDITOR
            const string wolfPath = "Assets/Models/serigala.fbx";
            Object[] subAssets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(wolfPath);
            if (subAssets == null || subAssets.Length == 0) return;

            if (wolfModelPrefab == null)
            {
                wolfModelPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(wolfPath);
            }

            foreach (Object obj in subAssets)
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    string lower = clip.name.ToLowerInvariant();
                    if (runClip == null && lower.Contains("run")) runClip = clip;
                    else if (walkClip == null && lower.Contains("walk")) walkClip = clip;
                    else if (creepClip == null && lower.Contains("creep")) creepClip = clip;
                    else if (idleClip == null && lower.Contains("idle")) idleClip = clip;
                    else if (sitClip == null && (lower.Contains("sit") || lower.Contains("site"))) sitClip = clip;
                }
            }
#endif
        }

        public void ConfigureForLevel(Vector3 spawnPos, Vector3[] newPatrolPoints)
        {
            Vector3 resolvedSpawn = new Vector3(spawnPos.x, 0.05f, spawnPos.z);
            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
            {
                resolvedSpawn = hit.position;
            }

            _spawnPosition = resolvedSpawn;
            patrolPoints = newPatrolPoints;
            _currentPatrolIndex = 0;
            currentState = EnemyState.Patrol;
            _searchTimer = 0f;
            _stepDistanceAccum = 0f;
            _patrolStuckTimer = 0f;
            _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);

            if (_agent == null) InitializeNavMeshAgent();
            if (_agent != null)
            {
                _agent.enabled = false;
                transform.position = _spawnPosition;
                transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                _agent.enabled = true;
                if (EnsureAgentOnNavMesh(_spawnPosition))
                {
                    _agent.Warp(_spawnPosition);
                    _agent.ResetPath();
                }
            }
            else
            {
                if (_controller != null) _controller.enabled = false;
                transform.position = _spawnPosition;
                transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                if (_controller != null) _controller.enabled = true;
            }
        }

        private void OnEnable()
        {
            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.OnPlayerEcholocationEmitted += HandleEcholocationDetected;
            }
        }

        private void Start()
        {
            EnsureAgentOnNavMesh(_spawnPosition);

            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.OnPlayerEcholocationEmitted -= HandleEcholocationDetected;
                EcholocationManager.Instance.OnPlayerEcholocationEmitted += HandleEcholocationDetected;

                EcholocationManager.Instance.EmitMonsterFootstepPulse(GetFootWorldPosition(), false);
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
            DestroyWolfPlayableGraph();
        }

        /// <summary>
        /// Dipanggil setiap kali ada echolocation (dari langkah kaki, lompatan mendarat, atau lemparan barang yang tertabrak).
        /// Monster akan mengejar menuju titik lokasi dimana echolocation itu berada!
        /// </summary>
        private void HandleEcholocationDetected(Vector3 echoOrigin, float echoRadius, float indicatorNormalized)
        {
            if (NavMesh.SamplePosition(echoOrigin, out NavMeshHit hit, 6.0f, NavMesh.AllAreas))
            {
                targetEchoPosition = hit.position;
            }
            else
            {
                targetEchoPosition = new Vector3(echoOrigin.x, transform.position.y, echoOrigin.z);
            }

            currentState = EnemyState.ApproachingEcholocation;
            _searchTimer = Mathf.Lerp(2.5f, 5.5f, indicatorNormalized);
            _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            if (EcholocationExitDoor.Instance != null && EcholocationExitDoor.Instance.isGoalReached)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh && !_agent.isStopped)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }
                return;
            }

            float dt = Time.deltaTime;
            float indicator01 = EcholocationManager.Instance != null ? EcholocationManager.Instance.IndicatorNormalized : 0f;
            float whiteCalmRatio = EcholocationManager.Instance != null ? EcholocationManager.Instance.whiteCalmRatio : 0.15f;

            // Ketika Indicator Bar sudah kembali menjadi PUTIH (< whiteCalmRatio), Monster langsung berhenti mengejar & kembali patroli
            if (indicator01 < whiteCalmRatio && currentState != EnemyState.Patrol)
            {
                currentState = EnemyState.Patrol;
                _searchTimer = 0f;
                _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
            }

            float animMoveSpeed = 0f;
            if (EnsureAgentOnNavMesh(transform.position))
            {
                animMoveSpeed = UpdateNavMeshBehavior(indicator01, dt);
            }
            else
            {
                // Fallback jika scene dibuka tanpa NavMesh
                Vector3 desiredTarget = transform.position;
                float moveSpeed = patrolSpeed;
                if (currentState == EnemyState.ApproachingEcholocation)
                {
                    desiredTarget = targetEchoPosition;
                    moveSpeed = Mathf.Lerp(baseInvestigateSpeed, maxChaseSpeed, indicator01);
                    if (Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(targetEchoPosition.x, targetEchoPosition.z)) < 1.15f)
                        currentState = EnemyState.SearchingLastEcho;
                }
                else if (currentState == EnemyState.SearchingLastEcho)
                {
                    _searchTimer -= dt;
                    moveSpeed = 0f;
                    transform.Rotate(Vector3.up * (Mathf.Sin(Time.time * 3.5f) * 65f * dt));
                    if (_searchTimer <= 0f) currentState = EnemyState.Patrol;
                }
                else if (patrolPoints != null && patrolPoints.Length > 0)
                {
                    desiredTarget = patrolPoints[_currentPatrolIndex];
                    if (Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(desiredTarget.x, desiredTarget.z)) < 1.4f)
                    {
                        _currentPatrolIndex = (_currentPatrolIndex + 1) % patrolPoints.Length;
                        desiredTarget = patrolPoints[_currentPatrolIndex];
                    }
                }
                MoveTowardsTargetWithSteering(desiredTarget, moveSpeed, dt);
                animMoveSpeed = moveSpeed;
            }

            // Animasi badan & kekuatan Outliner Merah
            UpdateMonsterAnimationAndRedOutline(animMoveSpeed, indicator01, dt);

            // Cek apakah Monster menyentuh Player
            CheckPlayerCatch();
        }

        private float UpdateNavMeshBehavior(float indicator01, float dt)
        {
            if (currentState == EnemyState.ApproachingEcholocation)
            {
                float chaseSpeed = Mathf.Lerp(baseInvestigateSpeed, maxChaseSpeed, indicator01);
                _agent.isStopped = false;
                _agent.autoBraking = true;
                _agent.speed = chaseSpeed;

                if ((targetEchoPosition - _lastNavDestination).sqrMagnitude > 0.04f || (!_agent.hasPath && !_agent.pathPending))
                {
                    _lastNavDestination = targetEchoPosition;
                    _agent.SetDestination(targetEchoPosition);
                }

                float distToEchoXZ = Vector2.Distance(
                    new Vector2(transform.position.x, transform.position.z),
                    new Vector2(targetEchoPosition.x, targetEchoPosition.z));

                bool reachedEcho = (!_agent.pathPending && _agent.hasPath &&
                    (_agent.remainingDistance <= 1.15f || (_agent.pathStatus == NavMeshPathStatus.PathPartial && _agent.remainingDistance <= 0.65f)))
                    || distToEchoXZ < 1.0f;

                if (reachedEcho)
                {
                    currentState = EnemyState.SearchingLastEcho;
                    _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
                }
            }
            else if (currentState == EnemyState.SearchingLastEcho)
            {
                _searchTimer -= dt;
                if (!_agent.isStopped || _agent.hasPath)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }
                _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);

                // Tengok kanan-kiri mencari sumber suara di titik echolocation terakhir
                transform.Rotate(Vector3.up * (Mathf.Sin(Time.time * 3.5f) * 65f * dt));

                if (_searchTimer <= 0f)
                {
                    currentState = EnemyState.Patrol;
                }
            }
            else
            {
                _agent.isStopped = false;
                _agent.autoBraking = false;
                _agent.speed = patrolSpeed;

                if (patrolPoints != null && patrolPoints.Length > 0)
                {
                    Vector3 rawPatrol = patrolPoints[_currentPatrolIndex];
                    Vector3 navPatrol = rawPatrol;
                    if (NavMesh.SamplePosition(rawPatrol, out NavMeshHit pHit, 4.0f, NavMesh.AllAreas))
                    {
                        navPatrol = pHit.position;
                    }

                    if ((navPatrol - _lastNavDestination).sqrMagnitude > 0.09f || (!_agent.hasPath && !_agent.pathPending))
                    {
                        _lastNavDestination = navPatrol;
                        _agent.SetDestination(navPatrol);
                    }

                    if (!_agent.pathPending && _agent.velocity.sqrMagnitude < 0.04f)
                    {
                        _patrolStuckTimer += dt;
                    }
                    else
                    {
                        _patrolStuckTimer = 0f;
                    }

                    bool reachedWaypoint = (!_agent.pathPending && _agent.hasPath && _agent.remainingDistance <= 1.25f)
                        || _agent.pathStatus == NavMeshPathStatus.PathInvalid
                        || _patrolStuckTimer > 1.8f;

                    if (reachedWaypoint)
                    {
                        _patrolStuckTimer = 0f;
                        _currentPatrolIndex = (_currentPatrolIndex + 1) % patrolPoints.Length;
                        _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
                    }
                }
            }

            float actualSpeed = _agent.velocity.magnitude;
            float stepDist = actualSpeed * dt;
            if (stepDist > 0.001f)
            {
                _stepDistanceAccum += stepDist;
                float stepInterval = currentState == EnemyState.ApproachingEcholocation ? 1.45f : 1.9f;
                if (_stepDistanceAccum >= stepInterval)
                {
                    _stepDistanceAccum -= stepInterval;
                    if (EcholocationManager.Instance != null)
                    {
                        EcholocationManager.Instance.EmitMonsterFootstepPulse(GetFootWorldPosition(), currentState == EnemyState.ApproachingEcholocation);
                    }
                }
            }

            return actualSpeed;
        }

        private void MoveTowardsTargetWithSteering(Vector3 targetPos, float speed, float dt)
        {
            bool useCC = _controller != null && _controller.enabled;
            if (useCC)
            {
                if (_controller.isGrounded && _verticalVelocity < 0f)
                {
                    _verticalVelocity = -2f;
                }
                _verticalVelocity += gravity * dt;
            }
            else
            {
                _verticalVelocity = 0f;
            }

            Vector3 horizMove = Vector3.zero;
            if (speed > 0.05f)
            {
                Vector3 toTarget = targetPos - transform.position;
                toTarget.y = 0f;

                if (toTarget.sqrMagnitude > 0.05f)
                {
                    Vector3 desiredDir = toTarget.normalized;
                    Vector3 steeredDir = ComputeObstacleAvoidanceDir(desiredDir);

                    Quaternion targetRot = Quaternion.LookRotation(steeredDir, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * dt);

                    horizMove = steeredDir * speed;
                }
            }

            Vector3 before = transform.position;
            if (useCC)
            {
                _controller.Move((horizMove + Vector3.up * _verticalVelocity) * dt);
            }
            else
            {
                transform.position += horizMove * dt;
            }
            Vector3 after = transform.position;

            float stepDist = Vector2.Distance(new Vector2(before.x, before.z), new Vector2(after.x, after.z));
            if ((!useCC || _controller.isGrounded) && stepDist > 0.001f)
            {
                _stepDistanceAccum += stepDist;
                float stepInterval = currentState == EnemyState.ApproachingEcholocation ? 1.45f : 1.9f;
                if (_stepDistanceAccum >= stepInterval)
                {
                    _stepDistanceAccum -= stepInterval;
                    if (EcholocationManager.Instance != null)
                    {
                        EcholocationManager.Instance.EmitMonsterFootstepPulse(GetFootWorldPosition(), currentState == EnemyState.ApproachingEcholocation);
                    }
                }
            }
        }

        private Vector3 ComputeObstacleAvoidanceDir(Vector3 desiredDir)
        {
            Vector3 origin = transform.position + Vector3.up * 0.2f;
            float checkDist = 2.4f;

            // Jika arah lurus ke sumber echolocation bebas dari tembok/balok, langsung maju
            if (!Physics.SphereCast(origin, 0.4f, desiredDir, out RaycastHit hit, checkDist) ||
                hit.collider.GetComponent<EcholocationPlayerController>() != null)
            {
                return desiredDir;
            }

            // Cari sudut alternatif untuk memutari dinding/rintangan
            float[] testAngles = { 35f, -35f, 65f, -65f, 95f, -95f, 130f, -130f };
            foreach (float angle in testAngles)
            {
                Vector3 candidateDir = Quaternion.Euler(0f, angle, 0f) * desiredDir;
                if (!Physics.SphereCast(origin, 0.38f, candidateDir, out RaycastHit sideHit, checkDist * 0.9f) ||
                    sideHit.collider.GetComponent<EcholocationPlayerController>() != null)
                {
                    return candidateDir;
                }
            }

            return -desiredDir;
        }

        private void UpdateMonsterAnimationAndRedOutline(float currentSpeed, float indicator01, float dt)
        {
            if (_usingWolfModel && _graphValid && _playableGraph.IsValid())
            {
                UpdateWolfAnimationPlayables(currentSpeed, indicator01, dt);
            }
            else if (!_usingWolfModel)
            {
                _animTime += dt * Mathf.Max(1.5f, currentSpeed * 1.6f);

                if (_visualRoot != null)
                {
                    float bob = Mathf.Abs(Mathf.Sin(_animTime)) * 0.06f;
                    _visualRoot.localPosition = new Vector3(0f, bob, 0f);
                }

                if (_leftArmPart != null && _rightArmPart != null)
                {
                    float swing = Mathf.Sin(_animTime) * (currentState == EnemyState.ApproachingEcholocation ? 38f : 18f);
                    float reachForward = currentState == EnemyState.ApproachingEcholocation ? -35f : -10f;
                    _leftArmPart.localRotation = Quaternion.Euler(reachForward + swing, 0f, 12f);
                    _rightArmPart.localRotation = Quaternion.Euler(reachForward - swing, 0f, -12f);
                }

                if (_headPart != null)
                {
                    float headTilt = Mathf.Sin(_animTime * 0.7f) * 8f;
                    _headPart.localRotation = Quaternion.Euler(0f, headTilt, 0f);
                }
            }

            // Monster aktif namun tidak terlihat dalam gelap; hanya menyala merah jika terkena gelombang echo dari kita
            for (int i = 0; i < _enemyRenderers.Count; i++)
            {
                if (_enemyRenderers[i] != null && !_enemyRenderers[i].enabled)
                {
                    _enemyRenderers[i].enabled = true;
                }
            }

            foreach (EcholocationSurface surf in _enemySurfaces)
            {
                if (surf == null) continue;
                surf.edgeColor = redOutlineColor;
                surf.alwaysVisibleEdge = visibleOnlyWhenScannedByPlayer ? 0f : baseRedOutlineVisibility;
                surf.receiveMonsterEcho = !visibleOnlyWhenScannedByPlayer;
                surf.edgeWidth = currentState == EnemyState.ApproachingEcholocation ? 2.4f : 2.0f;
                surf.ApplySetup();
            }
        }

        private void UpdateWolfAnimationPlayables(float currentSpeed, float indicator01, float dt)
        {
            // Tentukan clip target: 0 = Idle, 1 = Creep, 2 = Walk, 3 = Run
            int activeIdx;
            if (currentSpeed < 0.15f || currentState == EnemyState.SearchingLastEcho)
            {
                activeIdx = 0; // 04_Idle_Object_4
            }
            else if (currentState == EnemyState.ApproachingEcholocation)
            {
                activeIdx = (indicator01 >= 0.45f || currentSpeed >= 4.0f) ? 3 : 1; // 01_Run atau 03_creep
            }
            else
            {
                activeIdx = 2; // 02_walk_Object_4
            }

            // Jika clip pada indeks target tidak tersedia, cari fallback yang ada
            if (_boundClips[activeIdx] == null)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (_boundClips[i] != null)
                    {
                        activeIdx = i;
                        break;
                    }
                }
            }

            float[] rateByClip =
            {
                1.0f,
                Mathf.Max(0.75f, currentSpeed / 2.2f),
                Mathf.Max(0.80f, currentSpeed / 2.0f),
                Mathf.Max(0.95f, currentSpeed / 4.4f)
            };

            float totalWeight = 0f;
            for (int i = 0; i < 4; i++)
            {
                float targetW = (i == activeIdx && _boundClips[i] != null) ? 1f : 0f;
                _clipWeights[i] = Mathf.MoveTowards(_clipWeights[i], targetW, dt * 8f);
                totalWeight += _clipWeights[i];

                if (_boundClips[i] != null && _clipPlayables[i].IsValid())
                {
                    _clipTimers[i] += dt * rateByClip[i];
                    float len = Mathf.Max(0.05f, _boundClips[i].length);
                    _clipPlayables[i].SetTime(Mathf.Repeat(_clipTimers[i], len));
                }
            }

            if (totalWeight > 0.001f)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (_clipPlayables[i].IsValid())
                    {
                        _mixerPlayable.SetInputWeight(i, _clipWeights[i] / totalWeight);
                    }
                }
            }
        }

        private void CheckPlayerCatch()
        {
            if (EcholocationExitDoor.Instance != null && EcholocationExitDoor.Instance.isGoalReached) return;
            EcholocationPlayerController player = FindFirstObjectByType<EcholocationPlayerController>();
            if (player == null) return;

            float horizDist = Vector2.Distance(
                new Vector2(transform.position.x, transform.position.z),
                new Vector2(player.transform.position.x, player.transform.position.z));
            float monsterCenterY = UsesGroundNavPivot() ? (transform.position.y + 0.9f) : transform.position.y;
            float vertDist = Mathf.Abs(monsterCenterY - player.transform.position.y);

            if (horizDist < 1.25f && vertDist < 1.85f)
            {
                LastCatchTime = Time.time;

                // Reset posisi player & monster ke titik spawn level aktif agar tidak tertembus dinding
                Vector3 levelSpawn = EcholocationMapGenerator.GetPlayerSpawnPosition(ResonanceEchoSettings.CurrentLevel);
                CharacterController playerCC = player.GetComponent<CharacterController>();
                if (playerCC != null) playerCC.enabled = false;
                player.transform.position = levelSpawn;
                player.transform.rotation = Quaternion.identity;
                if (playerCC != null) playerCC.enabled = true;
                player.ResetGroundingState();

                _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
                if (_agent != null && _agent.enabled)
                {
                    if (_agent.isOnNavMesh)
                    {
                        _agent.Warp(_spawnPosition);
                        _agent.ResetPath();
                    }
                    else
                    {
                        transform.position = _spawnPosition;
                        EnsureAgentOnNavMesh(_spawnPosition);
                    }
                }
                else
                {
                    if (_controller != null) _controller.enabled = false;
                    transform.position = _spawnPosition;
                    if (_controller != null) _controller.enabled = true;
                }

                currentState = EnemyState.Patrol;
                if (EcholocationManager.Instance != null)
                {
                    EcholocationManager.Instance.indicatorValue = 0f;
                    EcholocationManager.Instance.EmitMonsterFootstepPulse(player.transform.position, true);
                }
            }
        }

        public void BuildRedOutlinedMonsterVisuals()
        {
            DestroyWolfPlayableGraph();

            Transform existing = transform.Find("MonsterVisual_Root");
            if (existing != null)
            {
                if (Application.isPlaying) Destroy(existing.gameObject);
                else DestroyImmediate(existing.gameObject);
            }
            _enemySurfaces.Clear();
            _enemyRenderers.Clear();
            _headPart = null;
            _leftArmPart = null;
            _rightArmPart = null;
            _wolfAnimator = null;
            _usingWolfModel = false;

            GameObject root = new GameObject("MonsterVisual_Root");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.zero;
            _visualRoot = root.transform;

            LoadWolfAssetsInEditor();

            if (wolfModelPrefab != null)
            {
                BuildWolfModelVisuals();
                return;
            }

            if (UsesGroundNavPivot())
            {
                root.transform.localPosition = new Vector3(0f, 1.08f, 0f);
            }

            // Fallback prosedural jika model FBX belum terhubung
            // 1. Torso (Balok Tegak dengan Outliner Merah)
            GameObject torso = EcholocationMeshBuilder.CreateBox(
                "Monster_Torso",
                Vector3.zero,
                new Vector3(0.75f, 1.25f, 0.45f),
                Quaternion.identity,
                _visualRoot,
                baseRedOutlineVisibility);
            torso.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            StripColliderAndRegisterRed(torso);

            // 2. Head (Bola + Tanduk Segitiga dengan Outliner Merah)
            GameObject head = EcholocationMeshBuilder.CreateSphere(
                "Monster_Head",
                Vector3.zero,
                new Vector3(0.52f, 0.55f, 0.52f),
                _visualRoot,
                baseRedOutlineVisibility);
            head.transform.localPosition = new Vector3(0f, 0.98f, 0.04f);
            StripColliderAndRegisterRed(head);
            _headPart = head.transform;

            // Left & Right Horns (Segitiga Limas Tajam)
            GameObject hornL = EcholocationMeshBuilder.CreatePyramid(
                "Monster_HornL",
                Vector3.zero,
                new Vector3(0.35f, 0.75f, 0.35f),
                Quaternion.identity,
                _headPart,
                true,
                baseRedOutlineVisibility);
            hornL.transform.localPosition = new Vector3(-0.35f, 0.45f, 0f);
            hornL.transform.localRotation = Quaternion.Euler(15f, 0f, 28f);
            StripColliderAndRegisterRed(hornL);

            GameObject hornR = EcholocationMeshBuilder.CreatePyramid(
                "Monster_HornR",
                Vector3.zero,
                new Vector3(0.35f, 0.75f, 0.35f),
                Quaternion.identity,
                _headPart,
                true,
                baseRedOutlineVisibility);
            hornR.transform.localPosition = new Vector3(0.35f, 0.45f, 0f);
            hornR.transform.localRotation = Quaternion.Euler(15f, 0f, -28f);
            StripColliderAndRegisterRed(hornR);

            // 3. Shoulder Spikes (Segitiga di Bahu Kiri & Kanan)
            GameObject spikeL = EcholocationMeshBuilder.CreatePyramid(
                "Monster_ShoulderSpikeL",
                Vector3.zero,
                new Vector3(0.32f, 0.5f, 0.32f),
                Quaternion.identity,
                _visualRoot,
                true,
                baseRedOutlineVisibility);
            spikeL.transform.localPosition = new Vector3(-0.52f, 0.65f, 0f);
            spikeL.transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
            StripColliderAndRegisterRed(spikeL);

            GameObject spikeR = EcholocationMeshBuilder.CreatePyramid(
                "Monster_ShoulderSpikeR",
                Vector3.zero,
                new Vector3(0.32f, 0.5f, 0.32f),
                Quaternion.identity,
                _visualRoot,
                true,
                baseRedOutlineVisibility);
            spikeR.transform.localPosition = new Vector3(0.52f, 0.65f, 0f);
            spikeR.transform.localRotation = Quaternion.Euler(0f, 0f, -35f);
            StripColliderAndRegisterRed(spikeR);

            // 4. Arms (Tangan Panjang Beroutline Merah)
            GameObject armL = EcholocationMeshBuilder.CreateBox(
                "Monster_ArmL",
                Vector3.zero,
                new Vector3(0.22f, 0.95f, 0.22f),
                Quaternion.identity,
                _visualRoot,
                baseRedOutlineVisibility);
            armL.transform.localPosition = new Vector3(-0.55f, 0.15f, 0.1f);
            StripColliderAndRegisterRed(armL);
            _leftArmPart = armL.transform;

            GameObject armR = EcholocationMeshBuilder.CreateBox(
                "Monster_ArmR",
                Vector3.zero,
                new Vector3(0.22f, 0.95f, 0.22f),
                Quaternion.identity,
                _visualRoot,
                baseRedOutlineVisibility);
            armR.transform.localPosition = new Vector3(0.55f, 0.15f, 0.1f);
            StripColliderAndRegisterRed(armR);
            _rightArmPart = armR.transform;

            // 5. Legs
            GameObject legL = EcholocationMeshBuilder.CreateBox(
                "Monster_LegL",
                Vector3.zero,
                new Vector3(0.26f, 0.75f, 0.26f),
                Quaternion.identity,
                _visualRoot,
                baseRedOutlineVisibility);
            legL.transform.localPosition = new Vector3(-0.22f, -0.72f, 0f);
            StripColliderAndRegisterRed(legL);

            GameObject legR = EcholocationMeshBuilder.CreateBox(
                "Monster_LegR",
                Vector3.zero,
                new Vector3(0.26f, 0.75f, 0.26f),
                Quaternion.identity,
                _visualRoot,
                baseRedOutlineVisibility);
            legR.transform.localPosition = new Vector3(0.22f, -0.72f, 0f);
            StripColliderAndRegisterRed(legR);
        }

        private void StripColliderAndRegisterRed(GameObject go)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }

            EcholocationSurface surf = go.GetComponent<EcholocationSurface>();
            if (surf != null)
            {
                surf.edgeColor = redOutlineColor;
                surf.alwaysVisibleEdge = 0f;
                surf.receiveMonsterEcho = !visibleOnlyWhenScannedByPlayer;
                surf.edgeWidth = 2.0f;
                surf.ApplySetup();
                _enemySurfaces.Add(surf);
            }

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.enabled = true;
                _enemyRenderers.Add(rend);
            }
        }

        private void BuildWolfModelVisuals()
        {
            GameObject wolfObj = Instantiate(wolfModelPrefab, _visualRoot, false);
            wolfObj.name = "Wolf_Serigala_Model";
            wolfObj.transform.localPosition = Vector3.zero;
            wolfObj.transform.localRotation = Quaternion.identity;
            wolfObj.transform.localScale = Vector3.one;
            _usingWolfModel = true;

            Collider[] wolfCols = wolfObj.GetComponentsInChildren<Collider>(true);
            foreach (Collider c in wolfCols)
            {
                if (c == null) continue;
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }

            _wolfAnimator = wolfObj.GetComponentInChildren<Animator>();
            if (_wolfAnimator == null)
            {
                _wolfAnimator = wolfObj.AddComponent<Animator>();
            }
            _wolfAnimator.applyRootMotion = false;
            _wolfAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (Application.isPlaying)
            {
                _wolfAnimator.Update(0f);
            }

            Renderer[] renderers = wolfObj.GetComponentsInChildren<Renderer>(true);
            Bounds combinedWorldBounds = new Bounds();
            bool hasBounds = false;
            Renderer bodyRend = null;
            Renderer eyeRend = null;

            foreach (Renderer rend in renderers)
            {
                if (rend == null) continue;
                rend.enabled = true;
                if (rend is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
                }

                EcholocationSurface surf = rend.GetComponent<EcholocationSurface>();
                if (surf == null) surf = rend.gameObject.AddComponent<EcholocationSurface>();
                surf.shapeMode = EchoShapeMode.Sphere;
                surf.primitiveKind = EchoPrimitiveKind.ExistingMesh;
                surf.edgeColor = redOutlineColor;
                surf.alwaysVisibleEdge = visibleOnlyWhenScannedByPlayer ? 0f : baseRedOutlineVisibility;
                surf.receiveMonsterEcho = !visibleOnlyWhenScannedByPlayer;
                surf.edgeWidth = 2.0f;
                surf.ApplySetup();

                _enemySurfaces.Add(surf);
                _enemyRenderers.Add(rend);

                Bounds b = rend.bounds;
                if (b.size.sqrMagnitude > 0.0001f)
                {
                    if (!hasBounds)
                    {
                        combinedWorldBounds = b;
                        hasBounds = true;
                    }
                    else
                    {
                        combinedWorldBounds.Encapsulate(b);
                    }
                }

                string n = rend.name.ToLowerInvariant();
                if (bodyRend == null && (n.Contains("wolf1") || n.Contains("wolf2") || n.Contains("fur")))
                {
                    bodyRend = rend;
                }
                if (eyeRend == null && (n.Contains("eye") || n.Contains("teeth")))
                {
                    eyeRend = rend;
                }
            }

            // Orientasikan arah hadap serigala ke depan (+Z) menggunakan posisi mata/gigi relatif terhadap badan
            if (bodyRend != null && eyeRend != null)
            {
                Vector3 eyeDirLocal = _visualRoot.InverseTransformPoint(eyeRend.bounds.center) - _visualRoot.InverseTransformPoint(bodyRend.bounds.center);
                eyeDirLocal.y = 0f;
                if (eyeDirLocal.sqrMagnitude > 0.0001f)
                {
                    if (Mathf.Abs(eyeDirLocal.z) >= Mathf.Abs(eyeDirLocal.x))
                    {
                        if (eyeDirLocal.z < 0f)
                        {
                            wolfObj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                        }
                    }
                    else
                    {
                        float yaw = eyeDirLocal.x > 0f ? -90f : 90f;
                        wolfObj.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    }
                }
            }

            // Normalisasi ukuran serigala & tempelkan cakarnya tepat di permukaan lantai
            if (hasBounds && combinedWorldBounds.size.y > 0.02f)
            {
                float scaleFactor = Mathf.Clamp(desiredWolfHeight / combinedWorldBounds.size.y, 0.5f, 4.0f);
                wolfObj.transform.localScale = Vector3.one * scaleFactor;

                // Hitung jarak dasar kaki setelah diskalakan agar menapak lantai NavMesh (0f) atau kapsul
                float targetMinYLocal = UsesGroundNavPivot()
                    ? 0f
                    : (_controller != null ? (_controller.center.y - _controller.height * 0.5f) : -1.0f);
                float currentMinYLocal = _visualRoot.InverseTransformPoint(new Vector3(0f, combinedWorldBounds.min.y, 0f)).y;
                float offsetY = targetMinYLocal - currentMinYLocal * scaleFactor;
                wolfObj.transform.localPosition = new Vector3(0f, offsetY, 0f);
            }
            else
            {
                wolfObj.transform.localScale = Vector3.one * 2.1f;
                wolfObj.transform.localPosition = new Vector3(0f, UsesGroundNavPivot() ? 0f : -1.0f, 0f);
            }

            if (Application.isPlaying)
            {
                SetupWolfPlayableGraph(_wolfAnimator);
            }
        }

        private void SetupWolfPlayableGraph(Animator animator)
        {
            DestroyWolfPlayableGraph();
            if (animator == null) return;

            _boundClips[0] = idleClip != null ? idleClip : (walkClip != null ? walkClip : runClip);
            _boundClips[1] = creepClip != null ? creepClip : (walkClip != null ? walkClip : idleClip);
            _boundClips[2] = walkClip != null ? walkClip : (runClip != null ? runClip : idleClip);
            _boundClips[3] = runClip != null ? runClip : (walkClip != null ? walkClip : idleClip);

            bool hasAnyClip = false;
            for (int i = 0; i < 4; i++)
            {
                if (_boundClips[i] != null) hasAnyClip = true;
                _clipWeights[i] = 0f;
                _clipTimers[i] = 0f;
            }
            if (!hasAnyClip) return;

            _playableGraph = PlayableGraph.Create("WolfEcholocationAnimGraph");
            _playableGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

            _mixerPlayable = AnimationMixerPlayable.Create(_playableGraph, 4);
            for (int i = 0; i < 4; i++)
            {
                if (_boundClips[i] != null)
                {
                    AnimationClipPlayable clipPlayable = AnimationClipPlayable.Create(_playableGraph, _boundClips[i]);
                    clipPlayable.SetSpeed(0d); // SetTime di Update menangani looping halus tanpa terhenti di akhir klip FBX
                    _playableGraph.Connect(clipPlayable, 0, _mixerPlayable, i);
                    _clipPlayables[i] = clipPlayable;
                }
            }

            // Mulai dengan animasi Walk/Idle aktif penuh
            int startIdx = _boundClips[2] != null ? 2 : 0;
            _clipWeights[startIdx] = 1f;
            _mixerPlayable.SetInputWeight(startIdx, 1f);

            AnimationPlayableOutput output = AnimationPlayableOutput.Create(_playableGraph, "WolfAnimation", animator);
            output.SetSourcePlayable(_mixerPlayable);

            _playableGraph.Play();
            _graphValid = true;
        }

        private void DestroyWolfPlayableGraph()
        {
            if (_graphValid && _playableGraph.IsValid())
            {
                _playableGraph.Destroy();
            }
            _graphValid = false;
        }
    }
}
