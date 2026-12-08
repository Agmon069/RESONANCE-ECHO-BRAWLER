using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace EcholocationGame
{
    [RequireComponent(typeof(NavMeshAgent))]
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

        [Header("Kecepatan & Navigasi Lantai NavMesh")]
        public float patrolSpeed = 2.6f;
        public float investigateSpeed = 4.2f;
        public float maxChaseSpeed = 6.2f;
        public float turnSpeed = 9.0f;
        public float groundClearance = 0.05f;
        [HideInInspector] public float surfaceOffset = 0.05f;
        [HideInInspector] public float wallProbeDistance = 1.6f;
        [HideInInspector] public float wallStickDistance = 1.9f;
        [HideInInspector] public float fallGravity = 16.0f;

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

        [Header("Floor Patrol Points (NavMesh)")]
        public Vector3[] wallPatrolPoints = new Vector3[]
        {
            new Vector3(-15.0f, 0.05f, 2.0f),
            new Vector3(-15.0f, 0.05f, 15.0f),
            new Vector3(-13.0f, 0.05f, 24.0f),
            new Vector3( -6.5f, 0.05f, 18.0f),
            new Vector3(-13.5f, 0.05f, 4.0f)
        };

        private NavMeshAgent _agent;
        private Vector3 _spawnPosition;
        private int _currentPatrolIndex = 0;
        private float _searchTimer = 0f;
        private float _stepAccum = 0f;
        private float _proceduralLegTimer = 0f;
        private Vector3 _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
        private float _patrolStuckTimer = 0f;

        private Transform _visualRoot;
        private Transform _pivotTransform;
        private bool _calibratedFloorHeight = false;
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
            InitializeNavMeshAgent();
            EnsureCollider();
            LoadSpiderAssetsInEditor();
            BuildSpiderVisuals();
        }

        private void InitializeNavMeshAgent()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (_agent == null)
            {
                _agent = gameObject.AddComponent<NavMeshAgent>();
            }
            _agent.agentTypeID = 0;
            _agent.radius = 0.48f;
            _agent.height = 1.2f;
            _agent.baseOffset = 0f;
            _agent.speed = patrolSpeed;
            _agent.angularSpeed = Mathf.Max(380f, turnSpeed * 60f);
            _agent.acceleration = 26f;
            _agent.stoppingDistance = 0.25f;
            _agent.autoBraking = false;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            _agent.updatePosition = true;
            _agent.updateRotation = true;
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
            EnsureAgentOnNavMesh(_spawnPosition);

            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.OnPlayerEcholocationEmitted -= HandleEcholocationDetected;
                EcholocationManager.Instance.OnPlayerEcholocationEmitted += HandleEcholocationDetected;
                EcholocationManager.Instance.EmitSpiderStepPulse(transform.position + Vector3.up * 0.08f, false);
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
            _bodyCollider.center = new Vector3(0f, 0.42f, 0f);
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
            Vector3 resolvedSpawn = new Vector3(spawnPos.x, 0.05f, spawnPos.z);
            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 6.0f, NavMesh.AllAreas))
            {
                resolvedSpawn = hit.position;
            }

            _spawnPosition = resolvedSpawn;
            wallPatrolPoints = patrolPts;
            _currentPatrolIndex = 0;
            currentState = SpiderState.WallPatrol;
            _searchTimer = 0f;
            _stepAccum = 0f;
            _patrolStuckTimer = 0f;
            _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);

            if (_agent == null) InitializeNavMeshAgent();
            if (_agent != null)
            {
                _agent.enabled = false;
                transform.position = _spawnPosition;
                transform.rotation = Quaternion.identity;
                _agent.enabled = true;
                if (EnsureAgentOnNavMesh(_spawnPosition))
                {
                    _agent.Warp(_spawnPosition);
                    _agent.ResetPath();
                }
            }
            else
            {
                transform.position = _spawnPosition;
                transform.rotation = Quaternion.identity;
            }
        }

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

            currentState = SpiderState.InvestigatingEcho;
            _searchTimer = Mathf.Lerp(2.8f, 5.5f, indicatorNormalized);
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

            if (indicator01 < whiteCalmRatio && currentState != SpiderState.WallPatrol)
            {
                currentState = SpiderState.WallPatrol;
                _searchTimer = 0f;
                _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
            }

            float animMoveSpeed = 0f;
            if (EnsureAgentOnNavMesh(transform.position))
            {
                animMoveSpeed = UpdateNavMeshFloorBehavior(indicator01, dt);
            }
            else
            {
                animMoveSpeed = UpdateFallbackFloorMovement(indicator01, dt);
            }

            bool nearPlayer = CheckPlayerCatchAndProximity(out float distToPlayer);
            UpdateAnimationsAndOutline(animMoveSpeed, distToPlayer, dt);

            if (nearPlayer)
            {
                HandlePlayerCaught();
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || _pivotTransform == null || _renderers.Count == 0) return;

            float minWorldY = float.MaxValue;
            bool foundValidBounds = false;
            for (int i = 0; i < _renderers.Count; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;
                Bounds b = r.bounds;
                if (b.size.sqrMagnitude > 0.0001f)
                {
                    if (b.min.y < minWorldY) minWorldY = b.min.y;
                    foundValidBounds = true;
                }
            }
            if (!foundValidBounds) return;

            float safeGroundY = transform.position.y + Mathf.Max(0.02f, groundClearance);
            float clearanceError = safeGroundY - minWorldY;

            if (!_calibratedFloorHeight)
            {
                _calibratedFloorHeight = true;
                _pivotTransform.localPosition += Vector3.up * clearanceError;
            }
            else if (clearanceError > 0f)
            {
                _pivotTransform.localPosition += Vector3.up * clearanceError;
            }
            else if (clearanceError < -0.02f)
            {
                float relax = Mathf.Min(-clearanceError - 0.005f, Time.deltaTime * 1.2f);
                if (relax > 0f)
                {
                    _pivotTransform.localPosition -= Vector3.up * relax;
                }
            }
        }

        private float UpdateNavMeshFloorBehavior(float indicator01, float dt)
        {
            if (currentState == SpiderState.InvestigatingEcho)
            {
                float chaseSpeed = Mathf.Lerp(investigateSpeed, maxChaseSpeed, indicator01);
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

                bool arrived = (!_agent.pathPending && _agent.hasPath &&
                    (_agent.remainingDistance <= 1.25f || (_agent.pathStatus == NavMeshPathStatus.PathPartial && _agent.remainingDistance <= 0.70f)))
                    || distToEchoXZ < 1.15f;

                if (arrived)
                {
                    currentState = SpiderState.Searching;
                    _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
                }
            }
            else if (currentState == SpiderState.Searching)
            {
                _searchTimer -= dt;
                if (!_agent.isStopped || _agent.hasPath)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }
                _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);

                transform.Rotate(Vector3.up, Mathf.Sin(Time.time * 4.2f) * 85f * dt, Space.World);
                if (_searchTimer <= 0f)
                {
                    currentState = SpiderState.WallPatrol;
                }
            }
            else
            {
                _agent.isStopped = false;
                _agent.autoBraking = false;
                _agent.speed = patrolSpeed;

                if (wallPatrolPoints != null && wallPatrolPoints.Length > 0)
                {
                    Vector3 rawPatrol = wallPatrolPoints[_currentPatrolIndex];
                    Vector3 navPatrol = new Vector3(rawPatrol.x, 0.05f, rawPatrol.z);
                    if (NavMesh.SamplePosition(navPatrol, out NavMeshHit pHit, 5.0f, NavMesh.AllAreas))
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

                    bool reachedWaypoint = (!_agent.pathPending && _agent.hasPath && _agent.remainingDistance <= 1.35f)
                        || _agent.pathStatus == NavMeshPathStatus.PathInvalid
                        || _patrolStuckTimer > 1.8f;

                    if (reachedWaypoint)
                    {
                        _patrolStuckTimer = 0f;
                        _currentPatrolIndex = (_currentPatrolIndex + 1) % wallPatrolPoints.Length;
                        _lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
                    }
                }
            }

            float actualSpeed = _agent.velocity.magnitude;
            float stepDist = actualSpeed * dt;
            if (stepDist > 0.001f)
            {
                _stepAccum += stepDist;
                float interval = currentState == SpiderState.InvestigatingEcho ? 1.15f : 1.55f;
                if (_stepAccum >= interval)
                {
                    _stepAccum -= interval;
                    if (EcholocationManager.Instance != null)
                    {
                        EcholocationManager.Instance.EmitSpiderStepPulse(transform.position + Vector3.up * 0.08f, currentState == SpiderState.InvestigatingEcho);
                    }
                }
            }

            return actualSpeed;
        }

        private float UpdateFallbackFloorMovement(float indicator01, float dt)
        {
            Vector3 desiredTarget = transform.position;
            float moveSpeed = patrolSpeed;

            if (currentState == SpiderState.InvestigatingEcho)
            {
                desiredTarget = targetEchoPosition;
                moveSpeed = Mathf.Lerp(investigateSpeed, maxChaseSpeed, indicator01);
                if (Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(targetEchoPosition.x, targetEchoPosition.z)) < 1.25f)
                {
                    currentState = SpiderState.Searching;
                }
            }
            else if (currentState == SpiderState.Searching)
            {
                _searchTimer -= dt;
                transform.Rotate(Vector3.up, Mathf.Sin(Time.time * 4.2f) * 85f * dt, Space.World);
                if (_searchTimer <= 0f) currentState = SpiderState.WallPatrol;
                return 0f;
            }
            else if (wallPatrolPoints != null && wallPatrolPoints.Length > 0)
            {
                desiredTarget = wallPatrolPoints[_currentPatrolIndex];
                if (Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(desiredTarget.x, desiredTarget.z)) < 1.5f)
                {
                    _currentPatrolIndex = (_currentPatrolIndex + 1) % wallPatrolPoints.Length;
                    desiredTarget = wallPatrolPoints[_currentPatrolIndex];
                }
            }

            Vector3 toTarget = desiredTarget - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.01f && moveSpeed > 0.05f)
            {
                Vector3 dir = toTarget.normalized;
                Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * dt);
                Vector3 nextPos = transform.position + dir * (moveSpeed * dt);
                nextPos.y = 0f;
                transform.position = nextPos;

                _stepAccum += moveSpeed * dt;
                float interval = currentState == SpiderState.InvestigatingEcho ? 1.15f : 1.55f;
                if (_stepAccum >= interval)
                {
                    _stepAccum -= interval;
                    if (EcholocationManager.Instance != null)
                    {
                        EcholocationManager.Instance.EmitSpiderStepPulse(transform.position + Vector3.up * 0.08f, currentState == SpiderState.InvestigatingEcho);
                    }
                }
                return moveSpeed;
            }
            return 0f;
        }

        private bool CheckPlayerCatchAndProximity(out float distToPlayer)
        {
            distToPlayer = 999f;
            EcholocationPlayerController player = FindFirstObjectByType<EcholocationPlayerController>();
            if (player == null) return false;

            float horizDist = Vector2.Distance(
                new Vector2(transform.position.x, transform.position.z),
                new Vector2(player.transform.position.x, player.transform.position.z));
            float vertDist = Mathf.Abs((transform.position.y + 0.65f) - player.transform.position.y);

            distToPlayer = horizDist;
            return horizDist < 1.25f && vertDist < 1.75f;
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
                transform.position = _spawnPosition;
            }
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
            _pivotTransform = null;
            _calibratedFloorHeight = false;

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
            Quaternion savedRot = transform.rotation;
            transform.rotation = Quaternion.identity;

            GameObject pivotObj = new GameObject("Spider_CenterPivot");
            pivotObj.transform.SetParent(_visualRoot, false);
            pivotObj.transform.localPosition = Vector3.zero;
            pivotObj.transform.localRotation = Quaternion.identity;
            pivotObj.transform.localScale = Vector3.one;
            _pivotTransform = pivotObj.transform;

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
            _spiderAnimator.Update(0f);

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

            if (Application.isPlaying)
            {
                SetupPlayableGraph(_spiderAnimator);
            }

            // Sampel pose animasi (Idle/Walk/Run) agar titik terendah kaki saat berjalan juga ikut diukur
            float lowestWorldY = hasBounds ? combined.min.y : transform.position.y;
            if (Application.isPlaying && _graphValid && _playableGraph.IsValid())
            {
                for (int clipIdx = 0; clipIdx < 3; clipIdx++)
                {
                    if (_boundClips[clipIdx] == null || !_clipPlayables[clipIdx].IsValid()) continue;

                    for (int w = 0; w < 4; w++)
                    {
                        if (_clipPlayables[w].IsValid())
                        {
                            _mixerPlayable.SetInputWeight(w, w == clipIdx ? 1f : 0f);
                        }
                    }

                    float len = Mathf.Max(0.05f, _boundClips[clipIdx].length);
                    for (int s = 0; s < 4; s++)
                    {
                        _clipPlayables[clipIdx].SetTime(len * (s * 0.25f));
                        _playableGraph.Evaluate(0f);

                        foreach (Renderer r in _renderers)
                        {
                            if (r == null) continue;
                            Bounds animB = r.bounds;
                            if (animB.size.sqrMagnitude > 0.0001f)
                            {
                                lowestWorldY = Mathf.Min(lowestWorldY, animB.min.y);
                                if (!hasBounds)
                                {
                                    combined = animB;
                                    hasBounds = true;
                                }
                            }
                        }
                    }
                }

                // Kembalikan pose awal graph ke Walk/Idle t = 0
                int startIdx = _boundClips[1] != null ? 1 : 0;
                for (int w = 0; w < 4; w++)
                {
                    _clipWeights[w] = w == startIdx ? 1f : 0f;
                    _clipTimers[w] = 0f;
                    if (_clipPlayables[w].IsValid())
                    {
                        _clipPlayables[w].SetTime(0f);
                        _mixerPlayable.SetInputWeight(w, _clipWeights[w]);
                    }
                }
                _playableGraph.Evaluate(0f);
            }

            if (hasBounds)
            {
                // Pusat mesh & kaki terendah diukur murni tegak lurus (+Y up)
                Vector3 localCenter = pivotObj.transform.InverseTransformPoint(combined.center);
                Vector3 localMin = pivotObj.transform.InverseTransformPoint(new Vector3(combined.center.x, lowestWorldY, combined.center.z));

                Quaternion facingRot = Quaternion.identity;
                if (bodyRend != null && eyeRend != null)
                {
                    Vector3 eyeDir = pivotObj.transform.InverseTransformPoint(eyeRend.bounds.center) - pivotObj.transform.InverseTransformPoint(bodyRend.bounds.center);
                    eyeDir.y = 0f;
                    if (eyeDir.sqrMagnitude > 0.0001f)
                    {
                        if (Mathf.Abs(eyeDir.z) >= Mathf.Abs(eyeDir.x))
                        {
                            if (eyeDir.z < 0f) facingRot = Quaternion.Euler(0f, 180f, 0f);
                        }
                        else
                        {
                            float yaw = eyeDir.x > 0f ? -90f : 90f;
                            facingRot = Quaternion.Euler(0f, yaw, 0f);
                        }
                    }
                }

                float horizSpan = Mathf.Max(combined.size.x, combined.size.z);
                float scaleFactor = horizSpan > 0.05f ? Mathf.Clamp(desiredSpiderSpan / horizSpan, 0.15f, 4.0f) : 1.0f;

                // Letakkan kaki tepat di Y = 0 lokal pivotObj, baru skala & beri jarak aman di atas lantai
                spiderObj.transform.localPosition = new Vector3(-localCenter.x, -localMin.y, -localCenter.z);
                pivotObj.transform.localRotation = facingRot;
                pivotObj.transform.localScale = Vector3.one * scaleFactor;
                pivotObj.transform.localPosition = new Vector3(0f, Mathf.Max(0.04f, groundClearance), 0f);
            }

            transform.rotation = savedRot;
        }

        private void BuildFallbackSpiderPrimitives()
        {
            GameObject abdomen = EcholocationMeshBuilder.CreateSphere("Spider_Abdomen", Vector3.zero, new Vector3(0.65f, 0.50f, 0.85f), _visualRoot, 0f);
            abdomen.transform.localPosition = new Vector3(0f, 0.30f, -0.35f);
            RegisterFallbackRenderer(abdomen);

            GameObject head = EcholocationMeshBuilder.CreateSphere("Spider_Head", Vector3.zero, new Vector3(0.45f, 0.36f, 0.48f), _visualRoot, 0f);
            head.transform.localPosition = new Vector3(0f, 0.26f, 0.25f);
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
