using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

namespace EcholocationGame
{
    [ExecuteAlways]
    public class EcholocationMapGenerator : MonoBehaviour
    {
        [Header("Map Settings")]
        public bool autoBuildOnAwake = true;
        public Transform mapRoot;

        public static Vector3 GetPlayerSpawnPosition(int level)
        {
            return level switch
            {
                1 => new Vector3(0f, 0.90f, -10.5f),
                2 => new Vector3(-9.0f, 0.90f, -11.0f),
                _ => new Vector3(0f, 0.90f, -12.0f)
            };
        }

        public static Vector3 GetEnemySpawnPosition(int level)
        {
            return level switch
            {
                2 => new Vector3(5.5f, 0.05f, 9.5f),
                _ => new Vector3(0f, 0.05f, 8.5f)
            };
        }

        public static Vector3[] GetEnemyPatrolPoints(int level)
        {
            if (level == 2)
            {
                return new Vector3[]
                {
                    new Vector3(-8.5f, 0.05f, 2.0f),
                    new Vector3( 0.0f, 0.05f, 6.0f),
                    new Vector3( 8.0f, 0.05f, 13.5f),
                    new Vector3( 0.0f, 0.05f, 22.5f),
                    new Vector3(-9.5f, 0.05f, 18.0f)
                };
            }

            return new Vector3[]
            {
                new Vector3(-9.0f, 0.05f, 4.0f),
                new Vector3( 9.0f, 0.05f, 4.0f),
                new Vector3(10.5f, 0.05f, 21.0f),
                new Vector3(-9.2f, 0.05f, 22.0f),
                new Vector3(-13.5f, 0.05f, 14.5f)
            };
        }

        public static Vector3 GetSpiderSpawnPosition(int level)
        {
            return level == 2
                ? new Vector3(-13.5f, 0.05f, 4.0f)
                : new Vector3(17.2f, 0.05f, 8.0f);
        }

        public static Vector3 GetSpiderInitialNormal(int level)
        {
            return Vector3.up;
        }

        public static Vector3[] GetSpiderPatrolPoints(int level)
        {
            if (level == 2)
            {
                return new Vector3[]
                {
                    new Vector3(-15.0f, 0.05f, 2.0f),
                    new Vector3(-15.0f, 0.05f, 15.0f),
                    new Vector3(-13.0f, 0.05f, 24.0f),
                    new Vector3( -6.5f, 0.05f, 18.0f),
                    new Vector3(-13.5f, 0.05f, 4.0f)
                };
            }

            return new Vector3[]
            {
                new Vector3(17.2f, 0.05f,  8.0f),
                new Vector3(17.2f, 0.05f, 22.0f),
                new Vector3(11.0f, 0.05f, 25.0f),
                new Vector3( 6.0f, 0.05f, 12.0f),
                new Vector3(16.8f, 0.05f, -5.0f)
            };
        }

        private void Awake()
        {
            if (autoBuildOnAwake)
            {
                EnsureCompleteSceneSetup();
            }
        }

        [ContextMenu("Rebuild Echolocation Map")]
        public void RebuildMap()
        {
            if (mapRoot != null)
            {
                DestroyMapRootSafe(mapRoot.gameObject);
                mapRoot = null;
            }

            GameObject existing = GameObject.Find("EcholocationMap_Root");
            if (existing != null)
            {
                DestroyMapRootSafe(existing);
            }

            BuildPrimitiveMap();
        }

        private static void DestroyMapRootSafe(GameObject rootObj)
        {
            if (rootObj == null) return;
            NavMeshSurface surface = rootObj.GetComponent<NavMeshSurface>();
            if (surface != null)
            {
                surface.RemoveData();
            }
            if (Application.isPlaying) Destroy(rootObj);
            else DestroyImmediate(rootObj);
        }

        public void EnsureCompleteSceneSetup()
        {
            // 1. Ensure EcholocationManager exists
            EcholocationManager mgr = FindFirstObjectByType<EcholocationManager>();
            if (mgr == null)
            {
                mgr = gameObject.GetComponent<EcholocationManager>();
                if (mgr == null) mgr = gameObject.AddComponent<EcholocationManager>();
            }
            mgr.EnsureShaderAndMaterial();
            mgr.ConfigureBlackVisionEnvironment();

            // 2. Ensure Map exists and matches active level during Play Mode
            int activeLevel = Application.isPlaying ? ResonanceEchoSettings.CurrentLevel : 3;
            if (mapRoot == null)
            {
                GameObject existing = GameObject.Find("EcholocationMap_Root");
                if (existing != null)
                {
                    mapRoot = existing.transform;
                }
            }

            bool levelMismatch = Application.isPlaying && (mapRoot == null || mapRoot.Find($"LevelTag_{activeLevel}") == null);
            if (mapRoot == null || mapRoot.childCount == 0 || levelMismatch)
            {
                if (mapRoot != null)
                {
                    DestroyMapRootSafe(mapRoot.gameObject);
                    mapRoot = null;
                }
                BuildPrimitiveMapForLevel(activeLevel);
            }
            else
            {
                // Refresh all surfaces in existing map
                EcholocationSurface[] surfaces = mapRoot.GetComponentsInChildren<EcholocationSurface>(true);
                foreach (EcholocationSurface s in surfaces)
                {
                    s.ApplySetup();
                }

                NavMeshSurface navSurface = mapRoot.GetComponent<NavMeshSurface>();
                if (navSurface == null || navSurface.navMeshData == null)
                {
                    BuildArenaNavMesh();
                }
            }

            // 3. Ensure Arena Pickups, Key (Level 3), & Exit Door + NavMesh exist before Enemies
            EnsurePickupsAndGoalSetup();
            EnsureNavMeshBuilt();

            // 4. Ensure Player exists & placed at active level spawn
            EnsurePlayerSetup();

            // 5. Ensure Monster (Wolf & Wall-Crawling Spider) match level rule
            EnsureEnemySetup();
            EnsureSpiderSetup();

            // 6. Ensure Pause Menu exists in Gameplay Scene
            EnsurePauseMenuSetup();
        }

        private void EnsureNavMeshBuilt()
        {
            if (mapRoot == null) return;
            NavMeshSurface navSurface = mapRoot.GetComponent<NavMeshSurface>();
            if (navSurface == null || navSurface.navMeshData == null)
            {
                BuildArenaNavMesh();
            }
        }

        public void EnsurePauseMenuSetup()
        {
            ResonanceEchoMenuUI pauseMenu = FindFirstObjectByType<ResonanceEchoMenuUI>();
            if (pauseMenu == null)
            {
                pauseMenu = gameObject.AddComponent<ResonanceEchoMenuUI>();
            }
            pauseMenu.menuMode = ResonanceEchoMenuUI.MenuMode.PauseMenu;
            pauseMenu.mainMenuSceneName = "MainMenu";
            pauseMenu.gameplaySceneName = "SampleScene";
        }

        public void EnsureEnemySetup()
        {
            int activeLevel = Application.isPlaying ? ResonanceEchoSettings.CurrentLevel : 3;
            bool shouldHaveEnemy = !Application.isPlaying || ResonanceEchoSettings.LevelHasEnemy;

            EcholocationEnemy enemy = FindFirstObjectByType<EcholocationEnemy>(FindObjectsInactive.Include);
            if (enemy == null)
            {
                if (!shouldHaveEnemy) return;

                GameObject enemyObj = GameObject.Find("EcholocationEnemy_Red");
                if (enemyObj == null)
                {
                    enemyObj = new GameObject("EcholocationEnemy_Red");
                    enemyObj.transform.position = GetEnemySpawnPosition(activeLevel);
                    enemyObj.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                }

                enemy = enemyObj.GetComponent<EcholocationEnemy>();
                if (enemy == null)
                {
                    enemy = enemyObj.AddComponent<EcholocationEnemy>();
                }
            }

            enemy.gameObject.SetActive(shouldHaveEnemy);
            if (!shouldHaveEnemy) return;

            ConfigureEnemyNavAgent(enemy.gameObject);
            if (Application.isPlaying)
            {
                enemy.ConfigureForLevel(GetEnemySpawnPosition(activeLevel), GetEnemyPatrolPoints(activeLevel));
            }
            else if (enemy.transform.position.y > 0.4f)
            {
                Vector3 editSpawn = GetEnemySpawnPosition(activeLevel);
                if (NavMesh.SamplePosition(editSpawn, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                {
                    editSpawn = hit.position;
                }
                enemy.transform.position = editSpawn;
            }
            enemy.BuildRedOutlinedMonsterVisuals();
        }

        private static void ConfigureEnemyNavAgent(GameObject enemyObj)
        {
            if (enemyObj == null) return;

            NavMeshAgent agent = enemyObj.GetComponent<NavMeshAgent>();
            if (agent == null)
            {
                agent = enemyObj.AddComponent<NavMeshAgent>();
            }
            agent.agentTypeID = 0;
            agent.radius = 0.42f;
            agent.height = 1.9f;
            agent.baseOffset = 0f;

            CharacterController cc = enemyObj.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = false;
            }
        }

        public void EnsureSpiderSetup()
        {
            int activeLevel = Application.isPlaying ? ResonanceEchoSettings.CurrentLevel : 3;
            bool shouldHaveEnemy = !Application.isPlaying || ResonanceEchoSettings.LevelHasEnemy;

            EcholocationSpiderEnemy spider = FindFirstObjectByType<EcholocationSpiderEnemy>(FindObjectsInactive.Include);
            if (spider == null)
            {
                if (!shouldHaveEnemy) return;

                GameObject spiderObj = GameObject.Find("EcholocationSpider_Wall");
                if (spiderObj == null)
                {
                    spiderObj = new GameObject("EcholocationSpider_Wall");
                    spiderObj.transform.position = GetSpiderSpawnPosition(activeLevel);
                    spiderObj.transform.rotation = Quaternion.identity;
                }

                spider = spiderObj.GetComponent<EcholocationSpiderEnemy>();
                if (spider == null)
                {
                    spider = spiderObj.AddComponent<EcholocationSpiderEnemy>();
                }
            }

            spider.gameObject.SetActive(shouldHaveEnemy);
            if (!shouldHaveEnemy) return;

            ConfigureSpiderNavAgent(spider.gameObject);
            if (Application.isPlaying)
            {
                spider.ConfigureForLevel(
                    GetSpiderSpawnPosition(activeLevel),
                    GetSpiderInitialNormal(activeLevel),
                    GetSpiderPatrolPoints(activeLevel));
            }
            else if (spider.transform.position.y > 0.35f || Mathf.Abs(spider.transform.up.y - 1f) > 0.05f)
            {
                Vector3 editSpawn = GetSpiderSpawnPosition(activeLevel);
                if (NavMesh.SamplePosition(editSpawn, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                {
                    editSpawn = hit.position;
                }
                spider.transform.position = editSpawn;
                spider.transform.rotation = Quaternion.identity;
            }
            spider.BuildSpiderVisuals();
        }

        private static void ConfigureSpiderNavAgent(GameObject spiderObj)
        {
            if (spiderObj == null) return;

            NavMeshAgent agent = spiderObj.GetComponent<NavMeshAgent>();
            if (agent == null)
            {
                agent = spiderObj.AddComponent<NavMeshAgent>();
            }
            agent.agentTypeID = 0;
            agent.radius = 0.48f;
            agent.height = 1.2f;
            agent.baseOffset = 0f;
        }

        public void EnsurePlayerSetup()
        {
            int activeLevel = Application.isPlaying ? ResonanceEchoSettings.CurrentLevel : 3;
            Vector3 spawnPos = GetPlayerSpawnPosition(activeLevel);

            EcholocationPlayerController player = FindFirstObjectByType<EcholocationPlayerController>();
            if (player != null)
            {
                if (Application.isPlaying)
                {
                    CharacterController pcc = player.GetComponent<CharacterController>();
                    if (pcc != null) pcc.enabled = false;
                    player.transform.position = spawnPos;
                    player.transform.rotation = Quaternion.identity;
                    if (pcc != null) pcc.enabled = true;
                    player.ResetGroundingState();
                }

                Rightjoystick existingRj = player.GetComponent<Rightjoystick>();
                if (existingRj == null)
                {
                    existingRj = player.gameObject.AddComponent<Rightjoystick>();
                }
                existingRj.echoPlayer = player;
                player.rightJoystick = existingRj;
                return;
            }

            GameObject playerObj = GameObject.Find("EcholocationPlayer");
            if (playerObj == null)
            {
                playerObj = new GameObject("EcholocationPlayer");
                playerObj.transform.position = spawnPos;
                playerObj.transform.rotation = Quaternion.identity;
            }

            CharacterController cc = playerObj.GetComponent<CharacterController>();
            if (cc == null)
            {
                cc = playerObj.AddComponent<CharacterController>();
                cc.height = 1.8f;
                cc.radius = 0.38f;
                cc.center = Vector3.zero;
            }

            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                mainCam = FindFirstObjectByType<Camera>();
            }
            if (mainCam == null)
            {
                GameObject camObj = new GameObject("Main Camera");
                camObj.tag = "MainCamera";
                mainCam = camObj.AddComponent<Camera>();
                camObj.AddComponent<AudioListener>();
            }

            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = Color.black;
            mainCam.nearClipPlane = 0.05f;
            mainCam.transform.SetParent(playerObj.transform, false);
            mainCam.transform.localPosition = new Vector3(0f, 0.72f, 0f);
            mainCam.transform.localRotation = Quaternion.identity;

            player = playerObj.GetComponent<EcholocationPlayerController>();
            if (player == null)
            {
                player = playerObj.AddComponent<EcholocationPlayerController>();
            }
            player.playerCamera = mainCam.transform;

            Rightjoystick rj = playerObj.GetComponent<Rightjoystick>();
            if (rj == null)
            {
                rj = playerObj.AddComponent<Rightjoystick>();
            }
            rj.echoPlayer = player;
            player.rightJoystick = rj;
        }

        public void BuildPrimitiveMap()
        {
            int level = Application.isPlaying ? ResonanceEchoSettings.CurrentLevel : 3;
            BuildPrimitiveMapForLevel(level);
        }

        public void BuildPrimitiveMapForLevel(int level)
        {
            level = Mathf.Clamp(level, 1, ResonanceEchoSettings.MaxLevel);

            GameObject rootObj = new GameObject("EcholocationMap_Root");
            mapRoot = rootObj.transform;

            GameObject tagObj = new GameObject($"LevelTag_{level}");
            tagObj.transform.SetParent(mapRoot, false);

            Transform wallsGroup = new GameObject("01_Lantai_Dan_Dinding_Plane").transform;
            wallsGroup.SetParent(mapRoot, false);
            Transform centerGroup = new GameObject("02_Objek_Balok_Cubes").transform;
            centerGroup.SetParent(mapRoot, false);
            Transform triangleGroup = new GameObject("03_Objek_Segitiga_Triangles").transform;
            triangleGroup.SetParent(mapRoot, false);
            Transform roundGroup = new GameObject("04_Objek_Bulat_Spheres_Cylinders").transform;
            roundGroup.SetParent(mapRoot, false);

            switch (level)
            {
                case 1:
                    BuildLevel1Arena(wallsGroup, centerGroup, triangleGroup, roundGroup);
                    break;
                case 2:
                    BuildLevel2Arena(wallsGroup, centerGroup, triangleGroup, roundGroup);
                    break;
                default:
                    BuildLevel3Arena(wallsGroup, centerGroup, triangleGroup, roundGroup);
                    break;
            }

            EnsurePickupsAndGoalSetup();
            BuildArenaNavMesh();
        }

        public void BuildArenaNavMesh()
        {
            if (mapRoot == null) return;

            NavMeshSurface surface = mapRoot.GetComponent<NavMeshSurface>();
            if (surface == null)
            {
                surface = mapRoot.gameObject.AddComponent<NavMeshSurface>();
            }

            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.defaultArea = 0;
            surface.ignoreNavMeshAgent = true;
            surface.ignoreNavMeshObstacle = true;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.10f;

            Physics.SyncTransforms();
            surface.BuildNavMesh();
        }

        private static void CreateOuterRoom(Transform wallsGroup, float width, float minZ, float maxZ, float wallHeight)
        {
            float length = maxZ - minZ;
            float centerZ = (minZ + maxZ) * 0.5f;
            float halfW = width * 0.5f;
            float wallY = wallHeight * 0.5f;

            EcholocationMeshBuilder.CreateBox("Lantai_Utama", new Vector3(0f, -0.1f, centerZ), new Vector3(width, 0.2f, length), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_Selatan", new Vector3(0f, wallY, minZ), new Vector3(width, wallHeight, 0.3f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_Utara", new Vector3(0f, wallY, maxZ), new Vector3(width, wallHeight, 0.3f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_Barat", new Vector3(-halfW, wallY, centerZ), new Vector3(0.3f, wallHeight, length), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_Timur", new Vector3(halfW, wallY, centerZ), new Vector3(0.3f, wallHeight, length), Quaternion.identity, wallsGroup);
        }

        private void BuildLevel1Arena(Transform wallsGroup, Transform centerGroup, Transform triangleGroup, Transform roundGroup)
        {
            // LEVEL 1: Lorong S-Curve Latihan Echo (Tanpa Monster & Pintu Tanpa Kunci)
            CreateOuterRoom(wallsGroup, 26f, -14f, 26f, 4.2f);

            // Sekat S-Curve yang memandu navigasi echo
            EcholocationMeshBuilder.CreateBox("Dinding_L1_Sekat_A", new Vector3(-3.8f, 1.8f, -3.5f), new Vector3(16f, 3.6f, 0.35f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L1_Sekat_B", new Vector3(3.8f, 1.8f, 4.5f), new Vector3(16f, 3.6f, 0.35f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L1_GerbangKiri", new Vector3(-7.2f, 1.9f, 13.0f), new Vector3(11.4f, 3.8f, 0.35f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L1_GerbangKanan", new Vector3(7.2f, 1.9f, 13.0f), new Vector3(11.4f, 3.8f, 0.35f), Quaternion.identity, wallsGroup);

            // Balok & Platform
            EcholocationMeshBuilder.CreateBox("Balok_L1_DepanKiri", new Vector3(-4.5f, 0.7f, -7.8f), new Vector3(1.4f, 1.4f, 1.4f), Quaternion.Euler(0f, 14f, 0f), centerGroup);
            EcholocationMeshBuilder.CreateBox("Balok_L1_TengahKanan", new Vector3(7.5f, 0.8f, 0.2f), new Vector3(1.6f, 1.6f, 1.6f), Quaternion.Euler(0f, -18f, 0f), centerGroup);
            EcholocationMeshBuilder.CreateBox("Balok_L1_PlatformUtara", new Vector3(0f, 0.7f, 19.5f), new Vector3(5.4f, 1.4f, 3.8f), Quaternion.identity, centerGroup);

            // Segitiga Ramp & Limas
            EcholocationMeshBuilder.CreateTriangleRamp("Segitiga_L1_RampDepan", new Vector3(4.2f, 0.45f, -7.2f), new Vector3(2.2f, 0.9f, 1.8f), Quaternion.Euler(0f, -25f, 0f), triangleGroup);
            EcholocationMeshBuilder.CreateTriangleRamp("Segitiga_L1_RampNaik", new Vector3(0f, 0.7f, 16.0f), new Vector3(3.2f, 1.4f, 3.2f), Quaternion.identity, triangleGroup);
            EcholocationMeshBuilder.CreatePyramid("Segitiga_L1_LimasTengah", new Vector3(0.5f, 1.0f, 0.8f), new Vector3(2.0f, 2.0f, 2.0f), Quaternion.Euler(0f, 28f, 0f), triangleGroup);

            // Bola & Silinder
            EcholocationMeshBuilder.CreateSphere("Bulat_L1_BolaDepan", new Vector3(0.5f, 0.85f, -6.5f), new Vector3(1.7f, 1.7f, 1.7f), roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L1_PilarKiri", new Vector3(-8.0f, 1.6f, 0.5f), new Vector3(1.3f, 1.6f, 1.3f), Quaternion.identity, roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L1_PilarUtaraKiri", new Vector3(-7.5f, 1.8f, 20.5f), new Vector3(1.4f, 1.8f, 1.4f), Quaternion.identity, roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L1_PilarUtaraKanan", new Vector3(7.5f, 1.8f, 20.5f), new Vector3(1.4f, 1.8f, 1.4f), Quaternion.identity, roundGroup);
        }

        private void BuildLevel2Arena(Transform wallsGroup, Transform centerGroup, Transform triangleGroup, Transform roundGroup)
        {
            // LEVEL 2: Galeri Pilar Kembar & Jalur Stealth 3-Lajur (Ada Monster Serigala, Pintu Tanpa Kunci)
            CreateOuterRoom(wallsGroup, 34f, -15f, 27f, 4.4f);

            // Dinding pengaman awal & sekat koridor stealth
            EcholocationMeshBuilder.CreateBox("Dinding_L2_CoverSW", new Vector3(-6.0f, 1.8f, -6.5f), new Vector3(7.0f, 3.6f, 0.35f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L2_LorongBarat", new Vector3(-9.5f, 1.9f, 9.5f), new Vector3(0.35f, 3.8f, 14.0f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L2_LorongTimur", new Vector3(9.5f, 1.9f, 5.5f), new Vector3(0.35f, 3.8f, 14.0f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L2_Tengah", new Vector3(0f, 1.9f, 13.5f), new Vector3(8.5f, 3.8f, 0.35f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L2_Utara", new Vector3(2.0f, 1.9f, 20.5f), new Vector3(12.0f, 3.8f, 0.35f), Quaternion.identity, wallsGroup);

            // Balok rintangan & deck timur
            EcholocationMeshBuilder.CreateBox("Balok_L2_MejaSelatan", new Vector3(2.5f, 0.65f, -7.8f), new Vector3(2.2f, 1.3f, 1.4f), Quaternion.Euler(0f, 15f, 0f), centerGroup);
            EcholocationMeshBuilder.CreateBox("Balok_L2_DeckTimur", new Vector3(13.2f, 0.7f, 19.5f), new Vector3(4.2f, 1.4f, 3.8f), Quaternion.identity, centerGroup);
            EcholocationMeshBuilder.CreateBox("Balok_L2_PilarUtaraBarat", new Vector3(-13.2f, 1.2f, 19.5f), new Vector3(1.8f, 2.4f, 1.8f), Quaternion.Euler(0f, 20f, 0f), centerGroup);

            // Segitiga
            EcholocationMeshBuilder.CreateTriangleRamp("Segitiga_L2_RampTimur", new Vector3(13.2f, 0.7f, 16.0f), new Vector3(3.0f, 1.4f, 3.2f), Quaternion.identity, triangleGroup);
            EcholocationMeshBuilder.CreatePyramid("Segitiga_L2_LimasTimur", new Vector3(13.0f, 1.1f, -3.5f), new Vector3(2.2f, 2.2f, 2.2f), Quaternion.Euler(0f, 35f, 0f), triangleGroup);
            EcholocationMeshBuilder.CreatePyramid("Segitiga_L2_LimasTengahUtara", new Vector3(-1.5f, 1.0f, 17.0f), new Vector3(1.8f, 2.0f, 1.8f), Quaternion.Euler(0f, 10f, 0f), triangleGroup);

            // Bola & Barisan Pilar Kembar
            EcholocationMeshBuilder.CreateSphere("Bulat_L2_BolaTengah", new Vector3(0f, 1.1f, 2.0f), new Vector3(2.2f, 2.2f, 2.2f), roundGroup);
            EcholocationMeshBuilder.CreateSphere("Bulat_L2_BolaUtaraBarat", new Vector3(-12.5f, 1.1f, 22.5f), new Vector3(2.2f, 2.2f, 2.2f), roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L2_Pilar_1L", new Vector3(-4.2f, 1.7f, -1.5f), new Vector3(1.3f, 1.7f, 1.3f), Quaternion.identity, roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L2_Pilar_1R", new Vector3(4.2f, 1.7f, -1.5f), new Vector3(1.3f, 1.7f, 1.3f), Quaternion.identity, roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L2_Pilar_2L", new Vector3(-4.2f, 1.7f, 7.0f), new Vector3(1.3f, 1.7f, 1.3f), Quaternion.identity, roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L2_Pilar_2R", new Vector3(4.2f, 1.7f, 7.0f), new Vector3(1.3f, 1.7f, 1.3f), Quaternion.identity, roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L2_PilarSayapBarat", new Vector3(-13.2f, 1.7f, 12.0f), new Vector3(1.4f, 1.7f, 1.4f), Quaternion.identity, roundGroup);
        }

        private void BuildLevel3Arena(Transform wallsGroup, Transform centerGroup, Transform triangleGroup, Transform roundGroup)
        {
            // LEVEL 3: Labirin Penuh & Ruang Kunci Barat (Ada Monster Serigala, Pintu & Kunci Kuning)
            CreateOuterRoom(wallsGroup, 38f, -16f, 30f, 4.4f);

            // Sayap Atrium Selatan & Sekat Ruang Kunci Barat-Utara
            EcholocationMeshBuilder.CreateBox("Dinding_L3_AtriumBarat", new Vector3(-7.5f, 1.9f, -5.0f), new Vector3(0.35f, 3.8f, 10.0f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L3_AtriumTimur", new Vector3(7.5f, 1.9f, -5.0f), new Vector3(0.35f, 3.8f, 10.0f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L3_RuangKunci_Selatan", new Vector3(-12.5f, 2.0f, 12.5f), new Vector3(12.5f, 4.0f, 0.35f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L3_RuangKunci_Timur", new Vector3(-7.5f, 2.0f, 20.5f), new Vector3(0.35f, 4.0f, 9.5f), Quaternion.identity, wallsGroup);
            EcholocationMeshBuilder.CreateBox("Dinding_L3_SekatTengah", new Vector3(0f, 2.0f, 17.5f), new Vector3(9.0f, 4.0f, 0.35f), Quaternion.identity, wallsGroup);

            // Balok & Deck Timur
            EcholocationMeshBuilder.CreateBox("Balok_L3_DepanKiri", new Vector3(-2.6f, 1.0f, -7.2f), new Vector3(2.2f, 2.0f, 0.5f), Quaternion.Euler(0f, 14f, 0f), centerGroup);
            EcholocationMeshBuilder.CreateBox("Balok_L3_BatuKanan", new Vector3(3.0f, 0.7f, -6.5f), new Vector3(1.4f, 1.4f, 1.4f), Quaternion.Euler(0f, -16f, 0f), centerGroup);
            EcholocationMeshBuilder.CreateBox("Balok_L3_DeckTimur", new Vector3(12.5f, 0.8f, 14.5f), new Vector3(6.5f, 1.6f, 5.5f), Quaternion.identity, centerGroup);
            EcholocationMeshBuilder.CreateBox("Balok_L3_PenjagaKunci", new Vector3(-13.0f, 1.1f, 17.5f), new Vector3(2.2f, 2.2f, 1.4f), Quaternion.Euler(0f, 22f, 0f), centerGroup);
            EcholocationMeshBuilder.CreateBox("Balok_L3_RintanganUtara", new Vector3(4.5f, 1.1f, 24.0f), new Vector3(2.4f, 2.2f, 1.8f), Quaternion.Euler(0f, -25f, 0f), centerGroup);

            // Segitiga
            EcholocationMeshBuilder.CreateTriangleRamp("Segitiga_L3_RampAtrium", new Vector3(-1.2f, 0.4f, -8.2f), new Vector3(2.0f, 0.8f, 1.5f), Quaternion.Euler(0f, -75f, 0f), triangleGroup);
            EcholocationMeshBuilder.CreateTriangleRamp("Segitiga_L3_RampDeckTimur", new Vector3(12.5f, 0.8f, 9.8f), new Vector3(3.8f, 1.6f, 4.0f), Quaternion.identity, triangleGroup);
            EcholocationMeshBuilder.CreatePyramid("Segitiga_L3_LimasBarat", new Vector3(-13.0f, 1.0f, 4.5f), new Vector3(2.0f, 2.0f, 2.0f), Quaternion.Euler(0f, 20f, 0f), triangleGroup);
            EcholocationMeshBuilder.CreatePyramid("Segitiga_L3_LimasDeck", new Vector3(12.5f, 2.4f, 14.5f), new Vector3(1.6f, 1.6f, 1.6f), Quaternion.Euler(0f, 15f, 0f), triangleGroup);

            // Bola & Silinder
            EcholocationMeshBuilder.CreateSphere("Bulat_L3_BolaTengah", new Vector3(0f, 1.05f, 2.2f), new Vector3(2.1f, 2.1f, 2.1f), roundGroup);
            EcholocationMeshBuilder.CreateSphere("Bulat_L3_BolaTimurSelatan", new Vector3(13.2f, 1.15f, -2.5f), new Vector3(2.3f, 2.3f, 2.3f), roundGroup);
            EcholocationMeshBuilder.CreateSphere("Bulat_L3_BolaUtaraTengah", new Vector3(-2.5f, 1.1f, 23.5f), new Vector3(2.2f, 2.2f, 2.2f), roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L3_PilarKiri", new Vector3(-3.8f, 1.7f, -1.5f), new Vector3(1.3f, 1.7f, 1.3f), Quaternion.identity, roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L3_PilarKanan", new Vector3(3.8f, 1.7f, -1.5f), new Vector3(1.3f, 1.7f, 1.3f), Quaternion.identity, roundGroup);
            EcholocationMeshBuilder.CreateCylinder("Bulat_L3_PilarKunci", new Vector3(-16.2f, 1.8f, 26.2f), new Vector3(1.5f, 1.8f, 1.5f), Quaternion.identity, roundGroup);
        }

        public void EnsurePickupsAndGoalSetup()
        {
            if (mapRoot == null)
            {
                GameObject existing = GameObject.Find("EcholocationMap_Root");
                if (existing != null) mapRoot = existing.transform;
            }
            if (mapRoot == null) return;

            int activeLevel = Application.isPlaying ? ResonanceEchoSettings.CurrentLevel : 3;
            bool needsKey = !Application.isPlaying || ResonanceEchoSettings.LevelRequiresKey;

            Transform goalGroup = mapRoot.Find("05_Arena_Pickups_And_Goal");
            if (goalGroup != null)
            {
                NavMeshModifier existingMod = goalGroup.GetComponent<NavMeshModifier>();
                if (existingMod == null) existingMod = goalGroup.gameObject.AddComponent<NavMeshModifier>();
                existingMod.ignoreFromBuild = true;
                existingMod.applyToChildren = true;

                Transform existingKey = goalGroup.Find("Kunci_Kuning");
                if (existingKey != null)
                {
                    existingKey.gameObject.SetActive(needsKey);
                }

                EcholocationExitDoor door = goalGroup.GetComponentInChildren<EcholocationExitDoor>(true);
                if (door != null)
                {
                    door.ApplyLevelDoorRule();
                }
                return;
            }

            goalGroup = new GameObject("05_Arena_Pickups_And_Goal").transform;
            goalGroup.SetParent(mapRoot, false);

            NavMeshModifier goalMod = goalGroup.gameObject.AddComponent<NavMeshModifier>();
            goalMod.ignoreFromBuild = true;
            goalMod.applyToChildren = true;

            Vector3 doorPos;
            if (activeLevel == 1)
            {
                CreateArenaThrowablePickup("Pickup_Balok_L1_A", EchoItemType.BalokKecil, new Vector3(2.2f, 0.12f, -8.5f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Bola_L1_B", EchoItemType.BolaKecil, new Vector3(8.2f, 0.12f, -2.5f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Segitiga_L1_C", EchoItemType.SegitigaKecil, new Vector3(-6.5f, 0.138f, 4.2f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Balok_L1_D", EchoItemType.BalokKecil, new Vector3(-1.2f, 0.12f, 9.8f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Bola_L1_E", EchoItemType.BolaKecil, new Vector3(5.5f, 0.12f, 17.5f), goalGroup);
                doorPos = new Vector3(0f, 1.55f, 25.65f);
            }
            else if (activeLevel == 2)
            {
                CreateArenaThrowablePickup("Pickup_Balok_L2_A", EchoItemType.BalokKecil, new Vector3(-6.8f, 0.12f, -8.5f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Bola_L2_B", EchoItemType.BolaKecil, new Vector3(2.5f, 0.12f, -6.0f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Segitiga_L2_C", EchoItemType.SegitigaKecil, new Vector3(-13.0f, 0.138f, 5.0f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Balok_L2_D", EchoItemType.BalokKecil, new Vector3(12.8f, 0.12f, 4.5f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Bola_L2_E", EchoItemType.BolaKecil, new Vector3(-4.0f, 0.12f, 18.0f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Segitiga_L2_F", EchoItemType.SegitigaKecil, new Vector3(5.0f, 0.138f, 23.0f), goalGroup);
                doorPos = new Vector3(8.5f, 1.55f, 26.65f);
            }
            else
            {
                CreateArenaThrowablePickup("Pickup_Balok_L3_A", EchoItemType.BalokKecil, new Vector3(2.2f, 0.12f, -9.2f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Bola_L3_B", EchoItemType.BolaKecil, new Vector3(-4.8f, 0.12f, -2.5f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Segitiga_L3_C", EchoItemType.SegitigaKecil, new Vector3(5.0f, 0.138f, 1.5f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Balok_L3_D", EchoItemType.BalokKecil, new Vector3(-13.5f, 0.12f, 7.0f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Bola_L3_E", EchoItemType.BolaKecil, new Vector3(12.5f, 1.72f, 14.5f), goalGroup);
                CreateArenaThrowablePickup("Pickup_Segitiga_L3_F", EchoItemType.SegitigaKecil, new Vector3(2.5f, 0.138f, 23.0f), goalGroup);
                doorPos = new Vector3(9.5f, 1.55f, 29.65f);
            }

            // Kunci Kuning (hanya aktif di Level 3)
            GameObject keyObj = EcholocationMeshBuilder.CreateYellowKeyVisual("Kunci_Kuning", new Vector3(-14.2f, 0.72f, 22.5f), goalGroup, true);
            EchoPickupItem keyPickup = keyObj.AddComponent<EchoPickupItem>();
            keyPickup.itemType = EchoItemType.Kunci;
            keyPickup.isThrownObject = false;
            keyPickup.floatAndRotate = true;
            keyObj.SetActive(needsKey);

            // Pintu Hijau sebagai tujuan bermain di Dinding Utara level tersebut
            GameObject doorObj = EcholocationMeshBuilder.CreateGreenExitDoor("Pintu_Hijau_Tujuan", doorPos, Quaternion.identity, goalGroup);
            EcholocationExitDoor createdDoor = doorObj.GetComponent<EcholocationExitDoor>();
            if (createdDoor != null)
            {
                createdDoor.ApplyLevelDoorRule();
            }
        }

        private static GameObject CreateArenaThrowablePickup(string name, EchoItemType shapeType, Vector3 pos, Transform parent)
        {
            Vector3 scale = Vector3.one * 0.24f;
            GameObject go;
            switch (shapeType)
            {
                case EchoItemType.BolaKecil:
                    go = EcholocationMeshBuilder.CreateSphere(name, pos, scale, parent, 0f);
                    break;
                case EchoItemType.SegitigaKecil:
                    go = EcholocationMeshBuilder.CreatePyramid(name, pos, scale * 1.15f, Quaternion.identity, parent, true, 0f);
                    break;
                default:
                    go = EcholocationMeshBuilder.CreateBox(name, pos, scale, Quaternion.identity, parent, 0f);
                    break;
            }

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            EchoPickupItem pickup = go.AddComponent<EchoPickupItem>();
            pickup.itemType = shapeType;
            pickup.isThrownObject = false;
            pickup.floatAndRotate = false;
            return go;
        }
    }
}
