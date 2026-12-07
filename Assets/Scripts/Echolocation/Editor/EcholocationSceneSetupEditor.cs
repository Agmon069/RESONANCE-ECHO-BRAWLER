#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EcholocationGame.Editor
{
    [InitializeOnLoad]
    public static class EcholocationSceneSetupEditor
    {
        private const string TargetEcholocationSceneName = "SampleScene";

        static EcholocationSceneSetupEditor()
        {
            EditorApplication.delayCall += OnEditorDelayCall;
        }

        private static void OnEditorDelayCall()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid()) return;

            // Jika scene adalah MainMenu, pastikan MainMenuCanvas terlihat di Hierarchy
            if (activeScene.name == "MainMenu")
            {
                ResonanceEchoMenuUI mainMenu = Object.FindFirstObjectByType<ResonanceEchoMenuUI>();
                if (mainMenu != null)
                {
                    mainMenu.menuMode = ResonanceEchoMenuUI.MenuMode.MainMenu;
                    mainMenu.EnsureHierarchyUIBuilt();
                }
                return;
            }

            // Jika scene yang sedang dibuka BUKAN SampleScene (misal scene dari package dosen),
            // pastikan tidak ada objek Echolocation yang ikut masuk ke scene tersebut.
            if (activeScene.name != TargetEcholocationSceneName)
            {
                if (GameObject.Find("EcholocationSystem") != null ||
                    GameObject.Find("EcholocationMap_Root") != null ||
                    GameObject.Find("EcholocationPlayer") != null ||
                    GameObject.Find("EcholocationEnemy_Red") != null ||
                    GameObject.Find("PauseMenuCanvas") != null)
                {
                    RemoveEcholocationFromCurrentScene();
                }
                return;
            }

            // Hanya auto-setup di SampleScene
            EcholocationMapGenerator existingGen = Object.FindFirstObjectByType<EcholocationMapGenerator>();
            if (existingGen == null)
            {
                SetupEcholocationScene();
            }
            else
            {
                existingGen.EnsureCompleteSceneSetup();
                EcholocationEnemy enemy = Object.FindFirstObjectByType<EcholocationEnemy>(FindObjectsInactive.Include);
                if (enemy != null)
                {
                    enemy.LoadWolfAssetsInEditor();
                    EditorUtility.SetDirty(enemy);
                }

                EcholocationSpiderEnemy spider = Object.FindFirstObjectByType<EcholocationSpiderEnemy>(FindObjectsInactive.Include);
                if (spider != null)
                {
                    spider.LoadSpiderAssetsInEditor();
                    EditorUtility.SetDirty(spider);
                }

                ResonanceEchoMenuUI pauseMenu = Object.FindFirstObjectByType<ResonanceEchoMenuUI>();
                if (pauseMenu != null)
                {
                    pauseMenu.EnsureHierarchyUIBuilt();
                }
            }
        }

        [MenuItem("Tools/Echolocation/Setup Scene & Rebuild Map (SampleScene)")]
        public static void SetupEcholocationScene()
        {
            EcholocationMapGenerator mapGen = Object.FindFirstObjectByType<EcholocationMapGenerator>();
            if (mapGen == null)
            {
                GameObject sysObj = GameObject.Find("EcholocationSystem");
                if (sysObj == null)
                {
                    sysObj = new GameObject("EcholocationSystem");
                }

                if (sysObj.GetComponent<EcholocationManager>() == null)
                {
                    sysObj.AddComponent<EcholocationManager>();
                }

                mapGen = sysObj.AddComponent<EcholocationMapGenerator>();
            }

            mapGen.RebuildMap();
            mapGen.EnsureCompleteSceneSetup();

            if (!Application.isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                EditorSceneManager.SaveOpenScenes();
            }

            Debug.Log("[Echolocation] Scene setup complete!");
        }

        [MenuItem("Tools/Echolocation/Remove Echolocation From Current Scene")]
        public static void RemoveEcholocationFromCurrentScene()
        {
            // Lepaskan Main Camera dari EcholocationPlayer jika sempat menjadi child-nya
            GameObject playerObj = GameObject.Find("EcholocationPlayer");
            if (playerObj != null)
            {
                Camera cam = playerObj.GetComponentInChildren<Camera>(true);
                if (cam != null)
                {
                    Transform handVm = cam.transform.Find("HandViewModel");
                    if (handVm != null)
                    {
                        Object.DestroyImmediate(handVm.gameObject);
                    }
                    cam.transform.SetParent(null, true);
                    cam.clearFlags = CameraClearFlags.Skybox;
                }
                Object.DestroyImmediate(playerObj);
            }

            GameObject enemyObj = GameObject.Find("EcholocationEnemy_Red");
            if (enemyObj != null) Object.DestroyImmediate(enemyObj);

            GameObject spiderObj = GameObject.Find("EcholocationSpider_Wall");
            if (spiderObj != null) Object.DestroyImmediate(spiderObj);

            GameObject mapObj = GameObject.Find("EcholocationMap_Root");
            if (mapObj != null) Object.DestroyImmediate(mapObj);

            GameObject sysObj = GameObject.Find("EcholocationSystem");
            if (sysObj != null) Object.DestroyImmediate(sysObj);

            GameObject pauseCanvas = GameObject.Find("PauseMenuCanvas");
            if (pauseCanvas != null) Object.DestroyImmediate(pauseCanvas);

            GameObject mainCanvas = GameObject.Find("MainMenuCanvas");
            if (mainCanvas != null) Object.DestroyImmediate(mainCanvas);

            // Nyalakan kembali Directional Light di scene tersebut
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (Light l in lights)
            {
                l.enabled = true;
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.reflectionIntensity = 1f;
            Material defaultSkybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            if (defaultSkybox != null)
            {
                RenderSettings.skybox = defaultSkybox;
            }

            if (!Application.isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }

            Debug.Log("[Echolocation] Objek Echolocation telah dibersihkan dari scene ini.");
        }
    }
}
#endif
