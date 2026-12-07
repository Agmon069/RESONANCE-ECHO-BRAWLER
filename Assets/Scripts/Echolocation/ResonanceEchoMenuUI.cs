using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
#endif

namespace EcholocationGame
{
    [ExecuteAlways]
    public class ResonanceEchoMenuUI : MonoBehaviour
    {
        public enum MenuMode
        {
            MainMenu = 0,
            PauseMenu = 1
        }

        private enum MenuPage
        {
            Root = 0,
            Options = 1,
            Guide = 2,
            LevelSelect = 3,
            Controls = 4
        }

        private struct SonarRingAnim
        {
            public Image image;
            public RectTransform rect;
            public Vector2 center;
            public float phase;
            public float speed;
            public float maxRadius;
            public bool isRed;
        }

        private class MenuButtonSlot
        {
            public Button button;
            public Image image;
            public Text label;
            public RectTransform rect;
        }

        public static bool IsGamePaused { get; private set; }

        [Header("Menu Configuration")]
        public MenuMode menuMode = MenuMode.MainMenu;
        public string mainMenuSceneName = "MainMenu";
        public string gameplaySceneName = "SampleScene";

        [Header("UI Sprites (Assets/_ResonanceProject/UI/Sprites)")]
        public Sprite primaryButtonSprite;
        public Sprite secondaryButtonSprite;
        public Sprite darkPanelSprite;
        public Sprite sonarIconSprite;

        [Header("UI Textures (Fallback)")]
        public Texture2D primaryButtonTexture;
        public Texture2D secondaryButtonTexture;
        public Texture2D darkPanelTexture;
        public Texture2D sonarIconTexture;

        [Header("Hierarchy UI References (Auto-Generated)")]
        public Canvas menuCanvas;
        public GameObject menuOverlay;

        private MenuPage _currentPage = MenuPage.Root;
        private bool _isPaused;
        private int _selectedIndex;
        private float _navCooldown;
        private bool _prevPausePressed;
        private EchoBindAction? _listeningAction;
        private bool _listeningIsGamepad;
        private float _listenStartTime;
        private int _controlsColumnIndex; // 0 = Keyboard, 1 = Controller/Gamepad
        private Vector2 _lastMousePos;

        // Cached hierarchy UI widgets
        private GameObject _headerRoot;
        private GameObject _rootPanel;
        private GameObject _levelSelectPanel;
        private GameObject _optionsPanel;
        private GameObject _controlsPanel;
        private GameObject _guidePanel;
        private Text _titleText;
        private Text _subtitleText;
        private Text _footerHintText;

        // Options widgets
        private Slider _volumeSlider;
        private Text _volumeValueText;
        private Slider _mouseSensSlider;
        private Text _mouseSensValueText;
        private Slider _gamepadSensSlider;
        private Text _gamepadSensValueText;
        private Text _invertYText;
        private Text _screenModeText;
        private Text _windowSizeTitleText;
        private Text _windowSizeValueText;

        // Guide widgets
        private Text _guideControlsText;
        private Text _guideMechanicsText;

        // Rebind widgets
        private readonly List<Text> _rebindKbTexts = new List<Text>();
        private readonly List<Text> _rebindGpTexts = new List<Text>();
        private readonly List<MenuButtonSlot> _rebindKbSlots = new List<MenuButtonSlot>();
        private readonly List<MenuButtonSlot> _rebindGpSlots = new List<MenuButtonSlot>();

        // Page buttons in selection order for keyboard/gamepad/hover highlights
        private readonly List<MenuButtonSlot> _rootButtons = new List<MenuButtonSlot>();
        private readonly List<MenuButtonSlot> _levelButtons = new List<MenuButtonSlot>();
        private readonly List<MenuButtonSlot> _optionRowHighlightTargets = new List<MenuButtonSlot>();
        private readonly List<Image> _optionRowHighlights = new List<Image>();
        private readonly List<Image> _controlRowHighlights = new List<Image>();
        private MenuButtonSlot _guideBackSlot;
        private MenuButtonSlot _controlsResetSlot;
        private MenuButtonSlot _controlsBackSlot;

        // Procedural UI sprites (sonar rings & solid fallback)
        private Texture2D _ringTex;
        private Sprite _ringSprite;
        private Texture2D _solidTex;
        private Sprite _solidSprite;
        private Sprite _runtimePrimarySprite;
        private Sprite _runtimeSecondarySprite;
        private Sprite _runtimePanelSprite;
        private Sprite _runtimeSonarSprite;
        private SonarRingAnim[] _rings;
        private Font _uiFont;
        private bool _uiBound;
        private bool _listenersBound;

        private const float VirtualWidth = 1280f;
        private const float VirtualHeight = 720f;

        private void OnValidate()
        {
            LoadDefaultSpritesInEditor();
        }

        private void Awake()
        {
            IsGamePaused = false;
            _isPaused = false;
            if (Application.isPlaying)
            {
                Time.timeScale = 1f;
                ResonanceEchoSettings.EnsureDisplayAppliedOnStartup();
            }

            LoadDefaultSpritesInEditor();
            EnsureProceduralSprites();
            EnsureHierarchyUIBuilt();

            if (Application.isPlaying)
            {
                BindRuntimeListeners();
                ResonanceEchoSettings.ApplyToActiveScene();
                if (menuMode == MenuMode.PauseMenu)
                {
                    SetOverlayVisible(false);
                }
                else
                {
                    SetOverlayVisible(true);
                    RefreshAllPagesUI();
                }
            }
        }

        private void OnEnable()
        {
            if (!_uiBound)
            {
                LoadDefaultSpritesInEditor();
                EnsureProceduralSprites();
                EnsureHierarchyUIBuilt();
            }

            if (Application.isPlaying && !_listenersBound)
            {
                BindRuntimeListeners();
            }
        }

        private void Start()
        {
            if (!Application.isPlaying) return;

            if (menuMode == MenuMode.MainMenu)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                SetOverlayVisible(true);
            }
            else
            {
                SetOverlayVisible(_isPaused);
            }

            ResonanceEchoSettings.ApplyToActiveScene();
            RefreshAllPagesUI();
        }

        private void OnDestroy()
        {
            if (Application.isPlaying && IsGamePaused)
            {
                IsGamePaused = false;
                Time.timeScale = 1f;
            }

            if (_ringSprite != null) DestroyImmediateSafe(_ringSprite);
            if (_ringTex != null) DestroyImmediateSafe(_ringTex);
            if (_solidSprite != null) DestroyImmediateSafe(_solidSprite);
            if (_solidTex != null) DestroyImmediateSafe(_solidTex);
            if (_runtimePrimarySprite != null) DestroyImmediateSafe(_runtimePrimarySprite);
            if (_runtimeSecondarySprite != null) DestroyImmediateSafe(_runtimeSecondarySprite);
            if (_runtimePanelSprite != null) DestroyImmediateSafe(_runtimePanelSprite);
            if (_runtimeSonarSprite != null) DestroyImmediateSafe(_runtimeSonarSprite);
        }

        [ContextMenu("Rebuild UI Hierarchy")]
        public void RebuildUIHierarchy()
        {
            LoadDefaultSpritesInEditor();
            EnsureProceduralSprites();

            string canvasName = GetExpectedCanvasName();
            GameObject existing = GameObject.Find(canvasName);
            if (existing != null)
            {
                DestroyImmediateSafe(existing);
            }
            if (menuCanvas != null)
            {
                DestroyImmediateSafe(menuCanvas.gameObject);
            }

            menuCanvas = null;
            menuOverlay = null;
            _uiBound = false;
            _listenersBound = false;

            EnsureHierarchyUIBuilt();
            if (Application.isPlaying)
            {
                BindRuntimeListeners();
                RefreshAllPagesUI();
            }
        }

        public void EnsureHierarchyUIBuilt()
        {
            EnsureProceduralSprites();
            EnsureEventSystemExists();

            string canvasName = GetExpectedCanvasName();
            if (menuCanvas == null)
            {
                GameObject existing = GameObject.Find(canvasName);
                if (existing != null)
                {
                    menuCanvas = existing.GetComponent<Canvas>();
                }
            }

            if (menuCanvas != null && HasValidHierarchyChildren(menuCanvas.transform))
            {
                BindExistingHierarchy(menuCanvas.transform);
                _uiBound = true;
                return;
            }

            if (menuCanvas != null)
            {
                // Rebuild bersih jika struktur child lama tidak lengkap
                for (int i = menuCanvas.transform.childCount - 1; i >= 0; i--)
                {
                    DestroyImmediateSafe(menuCanvas.transform.GetChild(i).gameObject);
                }
            }
            else
            {
                GameObject canvasGo = new GameObject(canvasName);
                menuCanvas = canvasGo.AddComponent<Canvas>();
            }

            menuCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            menuCanvas.sortingOrder = menuMode == MenuMode.MainMenu ? 100 : 200;

            CanvasScaler scaler = menuCanvas.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = menuCanvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(VirtualWidth, VirtualHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (menuCanvas.GetComponent<GraphicRaycaster>() == null)
            {
                menuCanvas.gameObject.AddComponent<GraphicRaycaster>();
            }

            BuildMenuHierarchyTree(menuCanvas.transform);
            _uiBound = true;

            if (!Application.isPlaying)
            {
                // Di Edit Mode: Main Menu tampil langsung, Pause Menu tidak menutupi arena 3D kecuali diaktifkan manual
                SetOverlayVisible(menuMode == MenuMode.MainMenu);
            }
            RefreshAllPagesUI();
        }

        private string GetExpectedCanvasName()
        {
            return menuMode == MenuMode.MainMenu ? "MainMenuCanvas" : "PauseMenuCanvas";
        }

        private void LoadDefaultSpritesInEditor()
        {
#if UNITY_EDITOR
            if (primaryButtonSprite == null)
                primaryButtonSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_ResonanceProject/UI/Sprites/button-primary.png");
            if (secondaryButtonSprite == null)
                secondaryButtonSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_ResonanceProject/UI/Sprites/button-secondary.png");
            if (darkPanelSprite == null)
                darkPanelSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_ResonanceProject/UI/Sprites/panel-dark.png");
            if (sonarIconSprite == null)
                sonarIconSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_ResonanceProject/UI/Sprites/icon-sonar.png");

            if (primaryButtonTexture == null && primaryButtonSprite != null) primaryButtonTexture = primaryButtonSprite.texture;
            if (secondaryButtonTexture == null && secondaryButtonSprite != null) secondaryButtonTexture = secondaryButtonSprite.texture;
            if (darkPanelTexture == null && darkPanelSprite != null) darkPanelTexture = darkPanelSprite.texture;
            if (sonarIconTexture == null && sonarIconSprite != null) sonarIconTexture = sonarIconSprite.texture;
#endif
        }

        private void EnsureProceduralSprites()
        {
            if (_uiFont == null)
            {
                _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_uiFont == null) _uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            if (_solidTex == null)
            {
                _solidTex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                Color[] px = new Color[16];
                for (int i = 0; i < px.Length; i++) px[i] = Color.white;
                _solidTex.SetPixels(px);
                _solidTex.Apply();
            }

            if (_solidSprite == null)
            {
                _solidSprite = Sprite.Create(_solidTex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
            }

            if (_ringTex == null)
            {
                const int size = 256;
                _ringTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };

                Color[] pixels = new Color[size * size];
                float half = size * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x + 0.5f - half) / half;
                        float dy = (y + 0.5f - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float ring = Mathf.Exp(-Mathf.Pow((r - 0.92f) / 0.038f, 2f));
                        float mask = r <= 1.0f ? 1f : 0f;
                        pixels[y * size + x] = new Color(1f, 1f, 1f, ring * mask);
                    }
                }
                _ringTex.SetPixels(pixels);
                _ringTex.Apply();
            }

            if (_ringSprite == null)
            {
                _ringSprite = Sprite.Create(_ringTex, new Rect(0, 0, 256, 256), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        private Sprite ResolvePrimarySprite()
        {
            if (primaryButtonSprite != null) return primaryButtonSprite;
            if (_runtimePrimarySprite == null && primaryButtonTexture != null)
            {
                _runtimePrimarySprite = Sprite.Create(primaryButtonTexture, new Rect(0, 0, primaryButtonTexture.width, primaryButtonTexture.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
            }
            return _runtimePrimarySprite != null ? _runtimePrimarySprite : _solidSprite;
        }

        private Sprite ResolveSecondarySprite()
        {
            if (secondaryButtonSprite != null) return secondaryButtonSprite;
            if (_runtimeSecondarySprite == null && secondaryButtonTexture != null)
            {
                _runtimeSecondarySprite = Sprite.Create(secondaryButtonTexture, new Rect(0, 0, secondaryButtonTexture.width, secondaryButtonTexture.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
            }
            return _runtimeSecondarySprite != null ? _runtimeSecondarySprite : _solidSprite;
        }

        private Sprite ResolvePanelSprite()
        {
            if (darkPanelSprite != null) return darkPanelSprite;
            if (_runtimePanelSprite == null && darkPanelTexture != null)
            {
                _runtimePanelSprite = Sprite.Create(darkPanelTexture, new Rect(0, 0, darkPanelTexture.width, darkPanelTexture.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
            }
            return _runtimePanelSprite != null ? _runtimePanelSprite : _solidSprite;
        }

        private Sprite ResolveSonarSprite()
        {
            if (sonarIconSprite != null) return sonarIconSprite;
            if (_runtimeSonarSprite == null && sonarIconTexture != null)
            {
                _runtimeSonarSprite = Sprite.Create(sonarIconTexture, new Rect(0, 0, sonarIconTexture.width, sonarIconTexture.height), new Vector2(0.5f, 0.5f), 100f);
            }
            return _runtimeSonarSprite != null ? _runtimeSonarSprite : _ringSprite;
        }

        private static void EnsureEventSystemExists()
        {
            EventSystem es = FindFirstObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
            }
            es.sendNavigationEvents = false; // Navigasi keyboard/gamepad ditangani terpusat tanpa double-submit

#if ENABLE_INPUT_SYSTEM
            if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                es.gameObject.AddComponent<InputSystemUIInputModule>();
            }
#endif
        }

        private bool HasValidHierarchyChildren(Transform canvasTf)
        {
            Transform overlay = canvasTf.Find("MenuOverlay");
            if (overlay == null) return false;
            if (overlay.Find("Header") == null) return false;
            if (overlay.Find("Panel_Root") == null) return false;
            if (overlay.Find("Panel_Options") == null) return false;
            if (overlay.Find("Panel_Controls") == null) return false;
            if (overlay.Find("Panel_Guide") == null) return false;
            if (menuMode == MenuMode.MainMenu && overlay.Find("Panel_LevelSelect") == null) return false;
            return true;
        }

        private void BuildMenuHierarchyTree(Transform canvasTf)
        {
            GameObject overlayGo = CreateUINode("MenuOverlay", canvasTf, Vector2.zero, new Vector2(VirtualWidth, VirtualHeight), true);
            Image bgImg = overlayGo.AddComponent<Image>();
            bgImg.sprite = _solidSprite;
            bgImg.color = menuMode == MenuMode.MainMenu
                ? new Color(0.01f, 0.01f, 0.01f, 1f)
                : new Color(0f, 0f, 0f, 0.86f);
            menuOverlay = overlayGo;

            // Sonar rings
            GameObject ringsGo = CreateUINode("SonarRings", overlayGo.transform, Vector2.zero, Vector2.zero, true);
            BuildSonarRingNodes(ringsGo.transform);

            // Header
            _headerRoot = CreateUINode("Header", overlayGo.transform, Vector2.zero, Vector2.zero, true);
            GameObject iconGo = CreateCenterNode("Icon_Sonar", _headerRoot.transform, 0f, 282f, 48f, 48f);
            Image iconImg = iconGo.AddComponent<Image>();
            iconImg.sprite = ResolveSonarSprite();
            iconImg.color = new Color(0.45f, 0.95f, 1f, 0.9f);
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            _titleText = CreateLabel("Text_Title", _headerRoot.transform, 0f, 219f, 900f, 72f, "RESONANCE ECHO", 54, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            string subStr = menuMode == MenuMode.MainMenu ? "SURVIVAL ECHOLOCATION" : $"PAUSE MENU  —  LEVEL {ResonanceEchoSettings.CurrentLevel}";
            _subtitleText = CreateLabel("Text_Subtitle", _headerRoot.transform, 0f, 174f, 900f, 28f, subStr, 15, FontStyle.Bold, new Color(0.75f, 0.75f, 0.75f, 0.9f), TextAnchor.MiddleCenter);

            GameObject divGo = CreateCenterNode("Divider", _headerRoot.transform, 0f, 149f, 340f, 2f);
            Image divImg = divGo.AddComponent<Image>();
            divImg.sprite = _solidSprite;
            divImg.color = new Color(0.35f, 0.92f, 0.98f, 0.55f);
            divImg.raycastTarget = false;

            // Root Panel
            _rootPanel = CreateUINode("Panel_Root", overlayGo.transform, Vector2.zero, Vector2.zero, true);
            BuildRootButtons(_rootPanel.transform);

            // Level Select Panel (Main Menu)
            if (menuMode == MenuMode.MainMenu)
            {
                _levelSelectPanel = CreatePanelBox("Panel_LevelSelect", overlayGo.transform, 0f, 15f, 640f, 470f);
                BuildLevelSelectPanel(_levelSelectPanel.transform);
            }

            // Options Panel
            _optionsPanel = CreatePanelBox("Panel_Options", overlayGo.transform, 0f, 8f, 740f, 560f);
            BuildOptionsPanel(_optionsPanel.transform);

            // Controls Rebind Panel
            _controlsPanel = CreatePanelBox("Panel_Controls", overlayGo.transform, 0f, 5f, 920f, 590f);
            BuildControlsPanel(_controlsPanel.transform);

            // Guide Panel
            _guidePanel = CreatePanelBox("Panel_Guide", overlayGo.transform, 0f, 10f, 1040f, 540f);
            BuildGuidePanel(_guidePanel.transform);

            // Footer hint
            _footerHintText = CreateLabel(
                "Text_FooterHint",
                overlayGo.transform,
                0f,
                -336f,
                1220f,
                26f,
                "Navigasi: Mouse / W-S / Panah / Analog Kiri  •  Pilih: Klik / Enter / Cross (A)  •  Kembali: Esc / Bulat (B)",
                13,
                FontStyle.Normal,
                new Color(0.65f, 0.65f, 0.65f, 0.95f),
                TextAnchor.MiddleCenter);
        }

        private void BuildSonarRingNodes(Transform parent)
        {
            Vector2[] centers =
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 0f),
                new Vector2(-430f, -180f),
                new Vector2(420f, 170f)
            };
            float[] phases = { 0f, 0.5f, 0.25f, 0.7f };
            float[] speeds = { 0.22f, 0.22f, 0.18f, 0.19f };
            float[] maxR = { 560f, 560f, 320f, 340f };
            bool[] reds = { false, false, true, false };

            _rings = new SonarRingAnim[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject rGo = CreateCenterNode($"SonarRing_{i}", parent, centers[i].x, centers[i].y, 120f, 120f);
                Image img = rGo.AddComponent<Image>();
                img.sprite = _ringSprite;
                img.color = reds[i] ? new Color(1f, 0.18f, 0.18f, 0.2f) : new Color(1f, 1f, 1f, 0.2f);
                img.raycastTarget = false;

                _rings[i] = new SonarRingAnim
                {
                    image = img,
                    rect = rGo.GetComponent<RectTransform>(),
                    center = centers[i],
                    phase = phases[i],
                    speed = speeds[i],
                    maxRadius = maxR[i],
                    isRed = reds[i]
                };
            }
        }

        private void BuildRootButtons(Transform parent)
        {
            _rootButtons.Clear();
            float btnW = 340f;
            float btnH = 54f;
            float step = 66f;
            float topY = 91f;

            if (menuMode == MenuMode.MainMenu)
            {
                _rootButtons.Add(CreateSpriteButton("Btn_Play", parent, 0f, topY - step * 0, btnW, btnH, "PLAY", false));
                _rootButtons.Add(CreateSpriteButton("Btn_Option", parent, 0f, topY - step * 1, btnW, btnH, "OPTION", false));
                _rootButtons.Add(CreateSpriteButton("Btn_Panduan", parent, 0f, topY - step * 2, btnW, btnH, "PANDUAN", false));
                _rootButtons.Add(CreateSpriteButton("Btn_Exit", parent, 0f, topY - step * 3, btnW, btnH, "EXIT", false));
            }
            else
            {
                _rootButtons.Add(CreateSpriteButton("Btn_Resume", parent, 0f, topY - step * 0, btnW, btnH, "PLAY (LANJUTKAN)", false));
                _rootButtons.Add(CreateSpriteButton("Btn_Option", parent, 0f, topY - step * 1, btnW, btnH, "OPTION", false));
                _rootButtons.Add(CreateSpriteButton("Btn_Panduan", parent, 0f, topY - step * 2, btnW, btnH, "PANDUAN", false));
                _rootButtons.Add(CreateSpriteButton("Btn_MainMenu", parent, 0f, topY - step * 3, btnW, btnH, "MAIN MENU", false));
                _rootButtons.Add(CreateSpriteButton("Btn_Exit", parent, 0f, topY - step * 4, btnW, btnH, "EXIT", false));
            }
        }

        private void BuildLevelSelectPanel(Transform parent)
        {
            _levelButtons.Clear();
            CreateLabel("Text_Header", parent, 0f, 196f, 600f, 42f, "PILIH LEVEL", 28, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);

            float btnW = 500f;
            float btnH = 54f;
            float topY = 126f;
            float rowStep = 94f;

            for (int lvl = 1; lvl <= 3; lvl++)
            {
                float y = topY - rowStep * (lvl - 1);
                _levelButtons.Add(CreateSpriteButton($"Btn_Level{lvl}", parent, 0f, y, btnW, btnH, ResonanceEchoSettings.GetLevelLabel(lvl), false));
                CreateLabel($"Text_Desc{lvl}", parent, 0f, y - 40f, btnW, 24f, ResonanceEchoSettings.GetLevelDescription(lvl), 13, FontStyle.Normal, new Color(0.68f, 0.88f, 0.92f, 0.95f), TextAnchor.MiddleCenter);
            }

            _levelButtons.Add(CreateSpriteButton("Btn_Back", parent, 0f, -190f, 260f, 46f, "KEMBALI", false));
        }

        private void BuildOptionsPanel(Transform parent)
        {
            _optionRowHighlights.Clear();
            _optionRowHighlightTargets.Clear();

            CreateLabel("Text_Header", parent, 0f, 243f, 680f, 42f, "OPTION", 28, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);

            float rowW = 652f;
            float topY = 184f;
            float rowStep = 48f;

            // 0..2 Sliders
            BuildSliderRow("Row_Volume", parent, topY - rowStep * 0, rowW, "Volume Suara", 0f, 1f, out _volumeSlider, out _volumeValueText, out Image hl0);
            _optionRowHighlights.Add(hl0);

            BuildSliderRow("Row_MouseSens", parent, topY - rowStep * 1, rowW, "Sensitivitas Mouse", 0.04f, 0.60f, out _mouseSensSlider, out _mouseSensValueText, out Image hl1);
            _optionRowHighlights.Add(hl1);

            BuildSliderRow("Row_GamepadSens", parent, topY - rowStep * 2, rowW, "Sensitivitas Analog Gamepad", 40f, 260f, out _gamepadSensSlider, out _gamepadSensValueText, out Image hl2);
            _optionRowHighlights.Add(hl2);

            // 3. Invert Y
            GameObject r3 = CreateRowHighlightBox("Row_InvertY", parent, 0f, topY - rowStep * 3, rowW + 20f, 40f, out Image hl3);
            _optionRowHighlights.Add(hl3);
            CreateLabel("Text_Label", r3.transform, -180f, 0f, 280f, 34f, "Invert Kamera Y (Gamepad)", 16, FontStyle.Normal, new Color(0.90f, 0.90f, 0.90f, 1f), TextAnchor.MiddleLeft);
            MenuButtonSlot invSlot = CreateSpriteButton("Btn_InvertY", r3.transform, 236f, 0f, 180f, 34f, "OFF", true);
            _invertYText = invSlot.label;
            _optionRowHighlightTargets.Add(invSlot);

            // 4. Screen Mode
            GameObject r4 = CreateRowHighlightBox("Row_ScreenMode", parent, 0f, topY - rowStep * 4, rowW + 20f, 40f, out Image hl4);
            _optionRowHighlights.Add(hl4);
            CreateLabel("Text_Label", r4.transform, -180f, 0f, 280f, 34f, "Mode Layar", 16, FontStyle.Normal, new Color(0.90f, 0.90f, 0.90f, 1f), TextAnchor.MiddleLeft);
            MenuButtonSlot modeSlot = CreateSpriteButton("Btn_ScreenMode", r4.transform, 236f, 0f, 180f, 34f, "FULLSCREEN", true);
            _screenModeText = modeSlot.label;
            _optionRowHighlightTargets.Add(modeSlot);

            // 5. Window Size
            GameObject r5 = CreateRowHighlightBox("Row_WindowSize", parent, 0f, topY - rowStep * 5, rowW + 20f, 40f, out Image hl5);
            _optionRowHighlights.Add(hl5);
            _windowSizeTitleText = CreateLabel("Text_Label", r5.transform, -180f, 0f, 280f, 34f, "Ukuran Window", 16, FontStyle.Normal, new Color(0.90f, 0.90f, 0.90f, 1f), TextAnchor.MiddleLeft);
            CreateSpriteButton("Btn_ResPrev", r5.transform, 125f, 0f, 38f, 34f, "<", true);
            MenuButtonSlot resValSlot = CreateSpriteButton("Btn_ResValue", r5.transform, 216f, 0f, 136f, 34f, "1280 x 720", true);
            _windowSizeValueText = resValSlot.label;
            _optionRowHighlightTargets.Add(resValSlot);
            CreateSpriteButton("Btn_ResNext", r5.transform, 307f, 0f, 38f, 34f, ">", true);

            // 6. Controls Rebind Button
            _optionRowHighlightTargets.Add(CreateSpriteButton("Btn_ControlsRebind", parent, 0f, topY - rowStep * 6 - 14f, rowW, 44f, "ATUR KONTROL (REBIND KEY & CONTROLLER)", false));

            // 7 & 8 Bottom buttons
            _optionRowHighlightTargets.Add(CreateSpriteButton("Btn_ResetDefault", parent, -191f, -239f, 270f, 46f, "RESET DEFAULT", false));
            _optionRowHighlightTargets.Add(CreateSpriteButton("Btn_Back", parent, 191f, -239f, 270f, 46f, "KEMBALI", false));
        }

        private void BuildControlsPanel(Transform parent)
        {
            _controlRowHighlights.Clear();
            _rebindKbTexts.Clear();
            _rebindGpTexts.Clear();
            _rebindKbSlots.Clear();
            _rebindGpSlots.Clear();

            CreateLabel("Text_Header", parent, 0f, 261f, 880f, 40f, "ATUR KONTROL (KEYBOARD & CONTROLLER)", 26, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);

            Color headerCyan = new Color(0.45f, 0.94f, 1f, 1f);
            CreateLabel("ColHeader_Action", parent, -270f, 223f, 300f, 24f, "AKSI", 15, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            CreateLabel("ColHeader_Keyboard", parent, 20f, 223f, 240f, 24f, "KEYBOARD", 14, FontStyle.Bold, headerCyan, TextAnchor.MiddleCenter);
            CreateLabel("ColHeader_Gamepad", parent, 280f, 223f, 240f, 24f, "CONTROLLER / GAMEPAD", 14, FontStyle.Bold, headerCyan, TextAnchor.MiddleCenter);

            GameObject divGo = CreateCenterNode("Divider", parent, 0f, 208f, 840f, 1.5f);
            Image divImg = divGo.AddComponent<Image>();
            divImg.sprite = _solidSprite;
            divImg.color = new Color(0.35f, 0.92f, 0.98f, 0.35f);
            divImg.raycastTarget = false;

            float topY = 184f;
            float rowStep = 36f;
            EchoBindAction[] actions = ResonanceEchoInputBindings.AllActions;
            for (int i = 0; i < actions.Length; i++)
            {
                EchoBindAction act = actions[i];
                float ry = topY - rowStep * i;
                GameObject rowGo = CreateRowHighlightBox($"Row_{act}", parent, 0f, ry, 856f, 33f, out Image hlImg);
                _controlRowHighlights.Add(hlImg);

                CreateLabel("Text_Action", rowGo.transform, -270f, 0f, 300f, 30f, ResonanceEchoInputBindings.GetActionLabel(act), 15, FontStyle.Normal, new Color(0.90f, 0.90f, 0.90f, 1f), TextAnchor.MiddleLeft);

                MenuButtonSlot kbSlot = CreateSpriteButton("Btn_Keyboard", rowGo.transform, 20f, 0f, 240f, 29f, ResonanceEchoInputBindings.GetKeyboardDisplayName(act), true);
                _rebindKbSlots.Add(kbSlot);
                _rebindKbTexts.Add(kbSlot.label);

                if (ResonanceEchoInputBindings.SupportsGamepadRebind(act))
                {
                    MenuButtonSlot gpSlot = CreateSpriteButton("Btn_Gamepad", rowGo.transform, 280f, 0f, 240f, 29f, ResonanceEchoInputBindings.GetGamepadDisplayName(act), true);
                    _rebindGpSlots.Add(gpSlot);
                    _rebindGpTexts.Add(gpSlot.label);
                }
                else
                {
                    CreateLabel("Text_GamepadFixed", rowGo.transform, 280f, 0f, 240f, 29f, "Analog Kiri", 13, FontStyle.Normal, new Color(0.62f, 0.72f, 0.75f, 0.85f), TextAnchor.MiddleCenter);
                    _rebindGpSlots.Add(null);
                    _rebindGpTexts.Add(null);
                }
            }

            _controlsResetSlot = CreateSpriteButton("Btn_ResetControls", parent, -285f, -257f, 270f, 44f, "RESET KONTROL", false);
            _controlsBackSlot = CreateSpriteButton("Btn_Back", parent, 285f, -257f, 270f, 44f, "KEMBALI", false);
        }

        private void BuildGuidePanel(Transform parent)
        {
            CreateLabel("Text_Header", parent, 0f, 233f, 980f, 42f, "PANDUAN BERMAIN — RESONANCE ECHO", 28, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);

            GameObject divGo = CreateCenterNode("Divider", parent, 0f, 205f, 976f, 1.5f);
            Image divImg = divGo.AddComponent<Image>();
            divImg.sprite = _solidSprite;
            divImg.color = new Color(1f, 1f, 1f, 0.25f);
            divImg.raycastTarget = false;

            _guideControlsText = CreateLabel("Text_Controls", parent, -242f, 0f, 472f, 380f, string.Empty, 14, FontStyle.Normal, new Color(0.90f, 0.90f, 0.90f, 1f), TextAnchor.UpperLeft);
            _guideControlsText.supportRichText = true;

            _guideMechanicsText = CreateLabel("Text_Mechanics", parent, 242f, 0f, 472f, 380f, string.Empty, 14, FontStyle.Normal, new Color(0.90f, 0.90f, 0.90f, 1f), TextAnchor.UpperLeft);
            _guideMechanicsText.supportRichText = true;

            _guideBackSlot = CreateSpriteButton("Btn_Back", parent, 0f, -229f, 260f, 46f, "KEMBALI", false);
        }

        private void BindExistingHierarchy(Transform canvasTf)
        {
            Transform overlayTf = canvasTf.Find("MenuOverlay");
            menuOverlay = overlayTf.gameObject;

            Transform ringsTf = overlayTf.Find("SonarRings");
            if (ringsTf != null && ringsTf.childCount >= 4)
            {
                Vector2[] centers = { Vector2.zero, Vector2.zero, new Vector2(-430f, -180f), new Vector2(420f, 170f) };
                float[] phases = { 0f, 0.5f, 0.25f, 0.7f };
                float[] speeds = { 0.22f, 0.22f, 0.18f, 0.19f };
                float[] maxR = { 560f, 560f, 320f, 340f };
                bool[] reds = { false, false, true, false };
                _rings = new SonarRingAnim[4];
                for (int i = 0; i < 4; i++)
                {
                    Transform rTf = ringsTf.Find($"SonarRing_{i}");
                    if (rTf != null)
                    {
                        _rings[i] = new SonarRingAnim
                        {
                            image = rTf.GetComponent<Image>(),
                            rect = rTf.GetComponent<RectTransform>(),
                            center = centers[i],
                            phase = phases[i],
                            speed = speeds[i],
                            maxRadius = maxR[i],
                            isRed = reds[i]
                        };
                    }
                }
            }

            _headerRoot = overlayTf.Find("Header")?.gameObject;
            if (_headerRoot != null)
            {
                _titleText = _headerRoot.transform.Find("Text_Title")?.GetComponent<Text>();
                _subtitleText = _headerRoot.transform.Find("Text_Subtitle")?.GetComponent<Text>();
            }

            _rootPanel = overlayTf.Find("Panel_Root")?.gameObject;
            if (_rootPanel != null)
            {
                _rootButtons.Clear();
                if (menuMode == MenuMode.MainMenu)
                {
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_Play", false);
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_Option", false);
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_Panduan", false);
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_Exit", false);
                }
                else
                {
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_Resume", false);
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_Option", false);
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_Panduan", false);
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_MainMenu", false);
                    AddExistingSlot(_rootButtons, _rootPanel.transform, "Btn_Exit", false);
                }
            }

            _levelSelectPanel = overlayTf.Find("Panel_LevelSelect")?.gameObject;
            if (_levelSelectPanel != null)
            {
                _levelButtons.Clear();
                AddExistingSlot(_levelButtons, _levelSelectPanel.transform, "Btn_Level1", false);
                AddExistingSlot(_levelButtons, _levelSelectPanel.transform, "Btn_Level2", false);
                AddExistingSlot(_levelButtons, _levelSelectPanel.transform, "Btn_Level3", false);
                AddExistingSlot(_levelButtons, _levelSelectPanel.transform, "Btn_Back", false);
            }

            _optionsPanel = overlayTf.Find("Panel_Options")?.gameObject;
            if (_optionsPanel != null)
            {
                _optionRowHighlights.Clear();
                _optionRowHighlightTargets.Clear();

                Transform r0 = _optionsPanel.transform.Find("Row_Volume");
                _volumeSlider = r0?.Find("Slider")?.GetComponent<Slider>();
                _volumeValueText = r0?.Find("Text_Value")?.GetComponent<Text>();
                _optionRowHighlights.Add(r0?.GetComponent<Image>());

                Transform r1 = _optionsPanel.transform.Find("Row_MouseSens");
                _mouseSensSlider = r1?.Find("Slider")?.GetComponent<Slider>();
                _mouseSensValueText = r1?.Find("Text_Value")?.GetComponent<Text>();
                _optionRowHighlights.Add(r1?.GetComponent<Image>());

                Transform r2 = _optionsPanel.transform.Find("Row_GamepadSens");
                _gamepadSensSlider = r2?.Find("Slider")?.GetComponent<Slider>();
                _gamepadSensValueText = r2?.Find("Text_Value")?.GetComponent<Text>();
                _optionRowHighlights.Add(r2?.GetComponent<Image>());

                Transform r3 = _optionsPanel.transform.Find("Row_InvertY");
                _optionRowHighlights.Add(r3?.GetComponent<Image>());
                MenuButtonSlot invSlot = ExtractSlot(r3?.Find("Btn_InvertY"), true);
                _invertYText = invSlot?.label;
                _optionRowHighlightTargets.Add(invSlot);

                Transform r4 = _optionsPanel.transform.Find("Row_ScreenMode");
                _optionRowHighlights.Add(r4?.GetComponent<Image>());
                MenuButtonSlot modeSlot = ExtractSlot(r4?.Find("Btn_ScreenMode"), true);
                _screenModeText = modeSlot?.label;
                _optionRowHighlightTargets.Add(modeSlot);

                Transform r5 = _optionsPanel.transform.Find("Row_WindowSize");
                _optionRowHighlights.Add(r5?.GetComponent<Image>());
                _windowSizeTitleText = r5?.Find("Text_Label")?.GetComponent<Text>();
                MenuButtonSlot resSlot = ExtractSlot(r5?.Find("Btn_ResValue"), true);
                _windowSizeValueText = resSlot?.label;
                _optionRowHighlightTargets.Add(resSlot);

                _optionRowHighlightTargets.Add(ExtractSlot(_optionsPanel.transform.Find("Btn_ControlsRebind"), false));
                _optionRowHighlightTargets.Add(ExtractSlot(_optionsPanel.transform.Find("Btn_ResetDefault"), false));
                _optionRowHighlightTargets.Add(ExtractSlot(_optionsPanel.transform.Find("Btn_Back"), false));
            }

            _controlsPanel = overlayTf.Find("Panel_Controls")?.gameObject;
            if (_controlsPanel != null)
            {
                _controlRowHighlights.Clear();
                _rebindKbTexts.Clear();
                _rebindGpTexts.Clear();
                _rebindKbSlots.Clear();
                _rebindGpSlots.Clear();

                foreach (EchoBindAction act in ResonanceEchoInputBindings.AllActions)
                {
                    Transform rowTf = _controlsPanel.transform.Find($"Row_{act}");
                    _controlRowHighlights.Add(rowTf?.GetComponent<Image>());
                    MenuButtonSlot kbSlot = ExtractSlot(rowTf?.Find("Btn_Keyboard"), true);
                    _rebindKbSlots.Add(kbSlot);
                    _rebindKbTexts.Add(kbSlot?.label);

                    MenuButtonSlot gpSlot = ExtractSlot(rowTf?.Find("Btn_Gamepad"), true);
                    _rebindGpSlots.Add(gpSlot);
                    _rebindGpTexts.Add(gpSlot?.label);
                }

                _controlsResetSlot = ExtractSlot(_controlsPanel.transform.Find("Btn_ResetControls"), false);
                _controlsBackSlot = ExtractSlot(_controlsPanel.transform.Find("Btn_Back"), false);
            }

            _guidePanel = overlayTf.Find("Panel_Guide")?.gameObject;
            if (_guidePanel != null)
            {
                _guideControlsText = _guidePanel.transform.Find("Text_Controls")?.GetComponent<Text>();
                _guideMechanicsText = _guidePanel.transform.Find("Text_Mechanics")?.GetComponent<Text>();
                _guideBackSlot = ExtractSlot(_guidePanel.transform.Find("Btn_Back"), false);
            }

            _footerHintText = overlayTf.Find("Text_FooterHint")?.GetComponent<Text>();
        }

        private void BindRuntimeListeners()
        {
            if (_listenersBound) return;
            _listenersBound = true;

            // Root buttons
            if (menuMode == MenuMode.MainMenu)
            {
                WireButton(_rootButtons, 0, OpenLevelSelect);
                WireButton(_rootButtons, 1, OpenOptions);
                WireButton(_rootButtons, 2, OpenGuide);
                WireButton(_rootButtons, 3, OnExitClicked);
            }
            else
            {
                WireButton(_rootButtons, 0, () => SetPaused(false));
                WireButton(_rootButtons, 1, OpenOptions);
                WireButton(_rootButtons, 2, OpenGuide);
                WireButton(_rootButtons, 3, ReturnToMainMenu);
                WireButton(_rootButtons, 4, OnExitClicked);
            }

            // Level Select
            if (_levelSelectPanel != null)
            {
                WireButton(_levelButtons, 0, () => StartLevel(1));
                WireButton(_levelButtons, 1, () => StartLevel(2));
                WireButton(_levelButtons, 2, () => StartLevel(3));
                WireButton(_levelButtons, 3, () => { _currentPage = MenuPage.Root; _selectedIndex = 0; RefreshAllPagesUI(); });
            }

            // Options sliders & buttons
            if (_volumeSlider != null)
            {
                _volumeSlider.onValueChanged.RemoveAllListeners();
                _volumeSlider.onValueChanged.AddListener(v =>
                {
                    ResonanceEchoSettings.MasterVolume = v;
                    ResonanceEchoSettings.ApplyToActiveScene();
                    RefreshOptionsUI();
                });
            }
            if (_mouseSensSlider != null)
            {
                _mouseSensSlider.onValueChanged.RemoveAllListeners();
                _mouseSensSlider.onValueChanged.AddListener(v =>
                {
                    ResonanceEchoSettings.MouseSensitivity = v;
                    ResonanceEchoSettings.ApplyToActiveScene();
                    RefreshOptionsUI();
                });
            }
            if (_gamepadSensSlider != null)
            {
                _gamepadSensSlider.onValueChanged.RemoveAllListeners();
                _gamepadSensSlider.onValueChanged.AddListener(v =>
                {
                    ResonanceEchoSettings.GamepadSensitivity = v;
                    ResonanceEchoSettings.ApplyToActiveScene();
                    RefreshOptionsUI();
                });
            }

            if (_optionsPanel != null)
            {
                WireTransformButton(_optionsPanel.transform.Find("Row_InvertY/Btn_InvertY"), () =>
                {
                    _selectedIndex = 3;
                    ResonanceEchoSettings.InvertGamepadY = !ResonanceEchoSettings.InvertGamepadY;
                    ResonanceEchoSettings.ApplyToActiveScene();
                    RefreshOptionsUI();
                });
                WireTransformButton(_optionsPanel.transform.Find("Row_ScreenMode/Btn_ScreenMode"), () =>
                {
                    _selectedIndex = 4;
                    ResonanceEchoSettings.IsFullscreen = !ResonanceEchoSettings.IsFullscreen;
                    ResonanceEchoSettings.Save();
                    ResonanceEchoSettings.ApplyDisplaySettings();
                    RefreshOptionsUI();
                });
                WireTransformButton(_optionsPanel.transform.Find("Row_WindowSize/Btn_ResPrev"), () =>
                {
                    _selectedIndex = 5;
                    ResonanceEchoSettings.CycleWindowResolution(-1);
                    RefreshOptionsUI();
                });
                WireTransformButton(_optionsPanel.transform.Find("Row_WindowSize/Btn_ResValue"), () =>
                {
                    _selectedIndex = 5;
                    ResonanceEchoSettings.CycleWindowResolution(1);
                    RefreshOptionsUI();
                });
                WireTransformButton(_optionsPanel.transform.Find("Row_WindowSize/Btn_ResNext"), () =>
                {
                    _selectedIndex = 5;
                    ResonanceEchoSettings.CycleWindowResolution(1);
                    RefreshOptionsUI();
                });
                WireTransformButton(_optionsPanel.transform.Find("Btn_ControlsRebind"), OpenControlsRebind);
                WireTransformButton(_optionsPanel.transform.Find("Btn_ResetDefault"), () =>
                {
                    ResonanceEchoSettings.ResetToDefaults();
                    RefreshOptionsUI();
                });
                WireTransformButton(_optionsPanel.transform.Find("Btn_Back"), () =>
                {
                    ResonanceEchoSettings.Save();
                    _currentPage = MenuPage.Root;
                    _selectedIndex = 1;
                    RefreshAllPagesUI();
                });
            }

            // Controls Rebind buttons
            EchoBindAction[] actions = ResonanceEchoInputBindings.AllActions;
            for (int i = 0; i < actions.Length; i++)
            {
                int rowIdx = i;
                EchoBindAction act = actions[i];
                if (rowIdx < _rebindKbSlots.Count && _rebindKbSlots[rowIdx]?.button != null)
                {
                    _rebindKbSlots[rowIdx].button.onClick.RemoveAllListeners();
                    _rebindKbSlots[rowIdx].button.onClick.AddListener(() =>
                    {
                        _selectedIndex = rowIdx;
                        _controlsColumnIndex = 0;
                        BeginRebind(act, false);
                    });
                }
                if (rowIdx < _rebindGpSlots.Count && _rebindGpSlots[rowIdx]?.button != null)
                {
                    _rebindGpSlots[rowIdx].button.onClick.RemoveAllListeners();
                    _rebindGpSlots[rowIdx].button.onClick.AddListener(() =>
                    {
                        _selectedIndex = rowIdx;
                        _controlsColumnIndex = 1;
                        BeginRebind(act, true);
                    });
                }
            }

            if (_controlsResetSlot?.button != null)
            {
                _controlsResetSlot.button.onClick.RemoveAllListeners();
                _controlsResetSlot.button.onClick.AddListener(() =>
                {
                    _listeningAction = null;
                    ResonanceEchoInputBindings.ResetAllToDefaults();
                    RefreshControlsUI();
                });
            }
            if (_controlsBackSlot?.button != null)
            {
                _controlsBackSlot.button.onClick.RemoveAllListeners();
                _controlsBackSlot.button.onClick.AddListener(() =>
                {
                    _listeningAction = null;
                    _currentPage = MenuPage.Options;
                    _selectedIndex = 6;
                    RefreshAllPagesUI();
                });
            }

            // Guide Back
            if (_guideBackSlot?.button != null)
            {
                _guideBackSlot.button.onClick.RemoveAllListeners();
                _guideBackSlot.button.onClick.AddListener(() =>
                {
                    _currentPage = MenuPage.Root;
                    _selectedIndex = 2;
                    RefreshAllPagesUI();
                });
            }
        }

        private void Update()
        {
            float dt = Application.isPlaying ? Time.unscaledDeltaTime : 0.016f;

            // Update animasi cincin sonar latar belakang saat overlay aktif
            if (menuOverlay != null && menuOverlay.activeSelf && _rings != null)
            {
                for (int i = 0; i < _rings.Length; i++)
                {
                    _rings[i].phase += _rings[i].speed * dt;
                    if (_rings[i].phase >= 1f) _rings[i].phase -= 1f;

                    SonarRingAnim ring = _rings[i];
                    if (ring.rect != null && ring.image != null)
                    {
                        float r = Mathf.Lerp(18f, ring.maxRadius, ring.phase);
                        float alpha = (1f - ring.phase) * (ring.phase < 0.1f ? ring.phase / 0.1f : 1f) * 0.32f;
                        ring.rect.sizeDelta = new Vector2(r * 2f, r * 2f);
                        ring.image.color = ring.isRed
                            ? new Color(1f, 0.18f, 0.18f, alpha)
                            : new Color(1f, 1f, 1f, alpha);
                    }
                }
            }

            if (!Application.isPlaying) return;

            if (menuMode == MenuMode.PauseMenu)
            {
                HandlePauseToggleInput();
                if (!_isPaused) return;
            }

            HandleMouseHoverTracking();
            HandleMenuNavigationInput(dt);
            RefreshHighlightsAndVisuals();
        }

        private void HandleMouseHoverTracking()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse == null || _listeningAction.HasValue) return;

            Vector2 mousePos = mouse.position.ReadValue();
            if ((mousePos - _lastMousePos).sqrMagnitude < 2f) return;
            _lastMousePos = mousePos;

            if (_currentPage == MenuPage.Root)
            {
                for (int i = 0; i < _rootButtons.Count; i++)
                {
                    if (_rootButtons[i]?.rect != null && RectTransformUtility.RectangleContainsScreenPoint(_rootButtons[i].rect, mousePos, null))
                    {
                        _selectedIndex = i;
                        return;
                    }
                }
            }
            else if (_currentPage == MenuPage.LevelSelect)
            {
                for (int i = 0; i < _levelButtons.Count; i++)
                {
                    if (_levelButtons[i]?.rect != null && RectTransformUtility.RectangleContainsScreenPoint(_levelButtons[i].rect, mousePos, null))
                    {
                        _selectedIndex = i;
                        return;
                    }
                }
            }
            else if (_currentPage == MenuPage.Options)
            {
                for (int i = 0; i < _optionRowHighlights.Count; i++)
                {
                    if (_optionRowHighlights[i] != null)
                    {
                        RectTransform rt = _optionRowHighlights[i].rectTransform;
                        if (RectTransformUtility.RectangleContainsScreenPoint(rt, mousePos, null))
                        {
                            _selectedIndex = i;
                            return;
                        }
                    }
                }
                for (int i = 3; i < _optionRowHighlightTargets.Count; i++)
                {
                    if (_optionRowHighlightTargets[i]?.rect != null && RectTransformUtility.RectangleContainsScreenPoint(_optionRowHighlightTargets[i].rect, mousePos, null))
                    {
                        _selectedIndex = i + 3;
                        return;
                    }
                }
            }
            else if (_currentPage == MenuPage.Controls)
            {
                for (int i = 0; i < _rebindKbSlots.Count; i++)
                {
                    if (_rebindKbSlots[i]?.rect != null && RectTransformUtility.RectangleContainsScreenPoint(_rebindKbSlots[i].rect, mousePos, null))
                    {
                        _selectedIndex = i;
                        _controlsColumnIndex = 0;
                        return;
                    }
                    if (_rebindGpSlots[i]?.rect != null && RectTransformUtility.RectangleContainsScreenPoint(_rebindGpSlots[i].rect, mousePos, null))
                    {
                        _selectedIndex = i;
                        _controlsColumnIndex = 1;
                        return;
                    }
                }
                if (_controlsResetSlot?.rect != null && RectTransformUtility.RectangleContainsScreenPoint(_controlsResetSlot.rect, mousePos, null))
                {
                    _selectedIndex = ResonanceEchoInputBindings.AllActions.Length;
                }
                else if (_controlsBackSlot?.rect != null && RectTransformUtility.RectangleContainsScreenPoint(_controlsBackSlot.rect, mousePos, null))
                {
                    _selectedIndex = ResonanceEchoInputBindings.AllActions.Length + 1;
                }
            }
#endif
        }

        private void HandlePauseToggleInput()
        {
            if (_listeningAction.HasValue) return;

            bool pausePressedNow = false;
            bool pauseDown = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                pauseDown |= kb.escapeKey.wasPressedThisFrame;
            }

            pauseDown |= ResonanceEchoInputBindings.WasActionPressedThisFrame(EchoBindAction.Pause);

            var js = Joystick.current;
            if (js != null && string.Equals(ResonanceEchoInputBindings.GetGamepadBinding(EchoBindAction.Pause), "start", StringComparison.OrdinalIgnoreCase))
            {
                bool btn10 = IsJoystickButtonPressed(js, "button10") || IsJoystickButtonPressed(js, "button9");
                pausePressedNow = btn10;
                if (pausePressedNow && !_prevPausePressed)
                {
                    pauseDown = true;
                }
            }
#endif
            _prevPausePressed = pausePressedNow;

            if (pauseDown)
            {
                if (_isPaused && _currentPage != MenuPage.Root)
                {
                    _currentPage = _currentPage == MenuPage.Controls ? MenuPage.Options : MenuPage.Root;
                    _selectedIndex = 0;
                    RefreshAllPagesUI();
                    return;
                }

                SetPaused(!_isPaused);
            }
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            IsGamePaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            _listeningAction = null;
            _currentPage = MenuPage.Root;
            _selectedIndex = 0;

            SetOverlayVisible(paused);

            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;

            if (!paused)
            {
                ResonanceEchoSettings.Save();
                ResonanceEchoSettings.ApplyToActiveScene();
            }
            else
            {
                RefreshAllPagesUI();
            }
        }

        private void SetOverlayVisible(bool visible)
        {
            if (menuOverlay != null && menuOverlay.activeSelf != visible)
            {
                menuOverlay.SetActive(visible);
            }
        }

        private void HandleMenuNavigationInput(float dt)
        {
            if (_navCooldown > 0f) _navCooldown -= dt;

            if (_listeningAction.HasValue)
            {
                HandleRebindCaptureInput();
                return;
            }

            int optionCount = GetCurrentPageItemCount();
            if (optionCount <= 0) return;

            float vert = 0f;
            float horiz = 0f;
            bool submitPressed = false;
            bool backPressed = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) { vert = 1f; _navCooldown = 0f; }
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) { vert = -1f; _navCooldown = 0f; }
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) { horiz = -1f; _navCooldown = 0f; }
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) { horiz = 1f; _navCooldown = 0f; }
                submitPressed |= kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
                if (menuMode == MenuMode.MainMenu)
                {
                    backPressed |= kb.escapeKey.wasPressedThisFrame;
                }
            }

            var gp = Gamepad.current;
            if (gp != null)
            {
                Vector2 stick = gp.leftStick.ReadValue();
                Vector2 dpad = gp.dpad.ReadValue();
                float gy = Mathf.Abs(dpad.y) > 0.4f ? dpad.y : (Mathf.Abs(stick.y) > 0.55f ? stick.y : 0f);
                float gx = Mathf.Abs(dpad.x) > 0.4f ? dpad.x : (Mathf.Abs(stick.x) > 0.55f ? stick.x : 0f);

                if (Mathf.Abs(gy) > 0.4f && _navCooldown <= 0f) vert = Mathf.Sign(gy);
                if (Mathf.Abs(gx) > 0.4f && _navCooldown <= 0f) horiz = Mathf.Sign(gx);

                submitPressed |= gp.buttonSouth.wasPressedThisFrame;
                backPressed |= gp.buttonEast.wasPressedThisFrame;
            }

            var js = Joystick.current;
            if (js != null)
            {
                Vector2 jstick = js.stick.ReadValue();
                if (Mathf.Abs(jstick.y) > 0.55f && _navCooldown <= 0f) vert = Mathf.Sign(jstick.y);
                if (Mathf.Abs(jstick.x) > 0.55f && _navCooldown <= 0f) horiz = Mathf.Sign(jstick.x);

                submitPressed |= WasJoystickButtonPressedThisFrame(js, "button2") || WasJoystickButtonPressedThisFrame(js, "button3");
                backPressed |= WasJoystickButtonPressedThisFrame(js, "button1");
            }
#endif

            if (Mathf.Abs(vert) > 0.5f && _navCooldown <= 0f)
            {
                _selectedIndex = (_selectedIndex + (vert < 0 ? 1 : optionCount - 1)) % optionCount;
                _navCooldown = 0.18f;
            }

            if (Mathf.Abs(horiz) > 0.5f && _navCooldown <= 0f)
            {
                if (_currentPage == MenuPage.Options)
                {
                    AdjustOptionBySelection(horiz > 0 ? 1 : -1);
                    _navCooldown = 0.14f;
                }
                else if (_currentPage == MenuPage.Controls && _selectedIndex < ResonanceEchoInputBindings.AllActions.Length)
                {
                    _controlsColumnIndex = horiz > 0 ? 1 : 0;
                    _navCooldown = 0.14f;
                }
            }

            if (backPressed && _currentPage != MenuPage.Root)
            {
                if (_currentPage == MenuPage.Controls)
                {
                    _currentPage = MenuPage.Options;
                    _selectedIndex = 6;
                }
                else
                {
                    _currentPage = MenuPage.Root;
                    _selectedIndex = 0;
                }
                ResonanceEchoSettings.Save();
                RefreshAllPagesUI();
                return;
            }

            if (submitPressed)
            {
                ActivateCurrentSelection();
            }
        }

        private void HandleRebindCaptureInput()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                _listeningAction = null;
                _navCooldown = 0.20f;
                RefreshControlsUI();
                return;
            }

            if (Time.unscaledTime - _listenStartTime < 0.18f) return;

            EchoBindAction act = _listeningAction.Value;
            if (_listeningIsGamepad)
            {
                if (ResonanceEchoInputBindings.TryCaptureGamepadPress(out string gpControl))
                {
                    ResonanceEchoInputBindings.SetGamepadBinding(act, gpControl);
                    _listeningAction = null;
                    _navCooldown = 0.22f;
                    RefreshControlsUI();
                }
            }
            else
            {
                if (ResonanceEchoInputBindings.TryCaptureKeyboardPress(out string kbKey))
                {
                    ResonanceEchoInputBindings.SetKeyboardBinding(act, kbKey);
                    _listeningAction = null;
                    _navCooldown = 0.22f;
                    RefreshControlsUI();
                }
            }
#endif
        }

        private void BeginRebind(EchoBindAction action, bool isGamepad)
        {
            if (isGamepad && !ResonanceEchoInputBindings.SupportsGamepadRebind(action)) return;
            _listeningAction = action;
            _listeningIsGamepad = isGamepad;
            _listenStartTime = Time.unscaledTime;
            RefreshControlsUI();
        }

        private int GetCurrentPageItemCount()
        {
            return _currentPage switch
            {
                MenuPage.Options => 9,
                MenuPage.Controls => ResonanceEchoInputBindings.AllActions.Length + 2,
                MenuPage.Guide => 1,
                MenuPage.LevelSelect => 4,
                _ => menuMode == MenuMode.MainMenu ? 4 : 5
            };
        }

        private void ActivateCurrentSelection()
        {
            if (_currentPage == MenuPage.Root)
            {
                if (menuMode == MenuMode.MainMenu)
                {
                    switch (_selectedIndex)
                    {
                        case 0: OpenLevelSelect(); break;
                        case 1: OpenOptions(); break;
                        case 2: OpenGuide(); break;
                        case 3: OnExitClicked(); break;
                    }
                }
                else
                {
                    switch (_selectedIndex)
                    {
                        case 0: SetPaused(false); break;
                        case 1: OpenOptions(); break;
                        case 2: OpenGuide(); break;
                        case 3: ReturnToMainMenu(); break;
                        case 4: OnExitClicked(); break;
                    }
                }
            }
            else if (_currentPage == MenuPage.LevelSelect)
            {
                switch (_selectedIndex)
                {
                    case 0: StartLevel(1); break;
                    case 1: StartLevel(2); break;
                    case 2: StartLevel(3); break;
                    case 3:
                        _currentPage = MenuPage.Root;
                        _selectedIndex = 0;
                        RefreshAllPagesUI();
                        break;
                }
            }
            else if (_currentPage == MenuPage.Options)
            {
                switch (_selectedIndex)
                {
                    case 3:
                        ResonanceEchoSettings.InvertGamepadY = !ResonanceEchoSettings.InvertGamepadY;
                        ResonanceEchoSettings.ApplyToActiveScene();
                        RefreshOptionsUI();
                        break;
                    case 4:
                        ResonanceEchoSettings.IsFullscreen = !ResonanceEchoSettings.IsFullscreen;
                        ResonanceEchoSettings.Save();
                        ResonanceEchoSettings.ApplyDisplaySettings();
                        RefreshOptionsUI();
                        break;
                    case 5:
                        ResonanceEchoSettings.CycleWindowResolution(1);
                        RefreshOptionsUI();
                        break;
                    case 6:
                        OpenControlsRebind();
                        break;
                    case 7:
                        ResonanceEchoSettings.ResetToDefaults();
                        RefreshOptionsUI();
                        break;
                    case 8:
                        ResonanceEchoSettings.Save();
                        _currentPage = MenuPage.Root;
                        _selectedIndex = 1;
                        RefreshAllPagesUI();
                        break;
                }
            }
            else if (_currentPage == MenuPage.Controls)
            {
                int actionCount = ResonanceEchoInputBindings.AllActions.Length;
                if (_selectedIndex >= 0 && _selectedIndex < actionCount)
                {
                    EchoBindAction act = ResonanceEchoInputBindings.AllActions[_selectedIndex];
                    bool useGp = _controlsColumnIndex == 1 && ResonanceEchoInputBindings.SupportsGamepadRebind(act);
                    BeginRebind(act, useGp);
                }
                else if (_selectedIndex == actionCount)
                {
                    ResonanceEchoInputBindings.ResetAllToDefaults();
                    RefreshControlsUI();
                }
                else
                {
                    _currentPage = MenuPage.Options;
                    _selectedIndex = 6;
                    RefreshAllPagesUI();
                }
            }
            else if (_currentPage == MenuPage.Guide)
            {
                _currentPage = MenuPage.Root;
                _selectedIndex = 2;
                RefreshAllPagesUI();
            }
        }

        private void AdjustOptionBySelection(int dir)
        {
            switch (_selectedIndex)
            {
                case 0:
                    ResonanceEchoSettings.MasterVolume = Mathf.Clamp01(ResonanceEchoSettings.MasterVolume + dir * 0.1f);
                    break;
                case 1:
                    ResonanceEchoSettings.MouseSensitivity = Mathf.Clamp(ResonanceEchoSettings.MouseSensitivity + dir * 0.02f, 0.04f, 0.60f);
                    break;
                case 2:
                    ResonanceEchoSettings.GamepadSensitivity = Mathf.Clamp(ResonanceEchoSettings.GamepadSensitivity + dir * 10f, 40f, 260f);
                    break;
                case 3:
                    ResonanceEchoSettings.InvertGamepadY = !ResonanceEchoSettings.InvertGamepadY;
                    break;
                case 4:
                    ResonanceEchoSettings.IsFullscreen = !ResonanceEchoSettings.IsFullscreen;
                    ResonanceEchoSettings.Save();
                    ResonanceEchoSettings.ApplyDisplaySettings();
                    break;
                case 5:
                    ResonanceEchoSettings.CycleWindowResolution(dir);
                    break;
            }
            ResonanceEchoSettings.ApplyToActiveScene();
            RefreshOptionsUI();
        }

        private void OpenLevelSelect()
        {
            _currentPage = MenuPage.LevelSelect;
            _selectedIndex = Mathf.Clamp(ResonanceEchoSettings.CurrentLevel - 1, 0, 2);
            RefreshAllPagesUI();
        }

        private void OpenOptions()
        {
            _currentPage = MenuPage.Options;
            _selectedIndex = 0;
            RefreshAllPagesUI();
        }

        private void OpenControlsRebind()
        {
            _listeningAction = null;
            _controlsColumnIndex = 0;
            _currentPage = MenuPage.Controls;
            _selectedIndex = 0;
            RefreshAllPagesUI();
        }

        private void OpenGuide()
        {
            _currentPage = MenuPage.Guide;
            _selectedIndex = 0;
            RefreshAllPagesUI();
        }

        private void StartLevel(int level)
        {
            ResonanceEchoSettings.CurrentLevel = level;
            ResonanceEchoSettings.Save();
            Time.timeScale = 1f;
            IsGamePaused = false;
            SceneManager.LoadScene(gameplaySceneName);
        }

        private void ReturnToMainMenu()
        {
            Time.timeScale = 1f;
            IsGamePaused = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private void OnExitClicked()
        {
            ResonanceEchoSettings.Save();
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        private void RefreshAllPagesUI()
        {
            if (_headerRoot != null) _headerRoot.SetActive(_currentPage == MenuPage.Root);
            if (_rootPanel != null) _rootPanel.SetActive(_currentPage == MenuPage.Root);
            if (_levelSelectPanel != null) _levelSelectPanel.SetActive(_currentPage == MenuPage.LevelSelect);
            if (_optionsPanel != null) _optionsPanel.SetActive(_currentPage == MenuPage.Options);
            if (_controlsPanel != null) _controlsPanel.SetActive(_currentPage == MenuPage.Controls);
            if (_guidePanel != null) _guidePanel.SetActive(_currentPage == MenuPage.Guide);

            if (_subtitleText != null)
            {
                _subtitleText.text = menuMode == MenuMode.MainMenu
                    ? "SURVIVAL ECHOLOCATION"
                    : $"PAUSE MENU  —  LEVEL {ResonanceEchoSettings.CurrentLevel}";
            }

            RefreshOptionsUI();
            RefreshControlsUI();
            RefreshGuideUI();
            RefreshHighlightsAndVisuals();
        }

        private void RefreshOptionsUI()
        {
            if (_volumeSlider != null) _volumeSlider.SetValueWithoutNotify(ResonanceEchoSettings.MasterVolume);
            if (_volumeValueText != null) _volumeValueText.text = $"{Mathf.RoundToInt(ResonanceEchoSettings.MasterVolume * 100f)}%";

            if (_mouseSensSlider != null) _mouseSensSlider.SetValueWithoutNotify(ResonanceEchoSettings.MouseSensitivity);
            if (_mouseSensValueText != null) _mouseSensValueText.text = ResonanceEchoSettings.MouseSensitivity.ToString("0.00");

            if (_gamepadSensSlider != null) _gamepadSensSlider.SetValueWithoutNotify(ResonanceEchoSettings.GamepadSensitivity);
            if (_gamepadSensValueText != null) _gamepadSensValueText.text = $"{Mathf.RoundToInt(ResonanceEchoSettings.GamepadSensitivity)}";

            if (_invertYText != null) _invertYText.text = ResonanceEchoSettings.InvertGamepadY ? "ON" : "OFF";
            if (_screenModeText != null) _screenModeText.text = ResonanceEchoSettings.IsFullscreen ? "FULLSCREEN" : "WINDOWED";
            if (_windowSizeTitleText != null)
            {
                _windowSizeTitleText.text = ResonanceEchoSettings.IsFullscreen ? "Ukuran Window (Windowed)" : "Ukuran Window";
            }
            if (_windowSizeValueText != null) _windowSizeValueText.text = ResonanceEchoSettings.GetWindowResolutionLabel();
        }

        private void RefreshControlsUI()
        {
            EchoBindAction[] actions = ResonanceEchoInputBindings.AllActions;
            for (int i = 0; i < actions.Length; i++)
            {
                EchoBindAction act = actions[i];
                if (i < _rebindKbTexts.Count && _rebindKbTexts[i] != null)
                {
                    bool listeningKb = _listeningAction == act && !_listeningIsGamepad;
                    _rebindKbTexts[i].text = listeningKb ? "TEKAN TOMBOL..." : ResonanceEchoInputBindings.GetKeyboardDisplayName(act);
                }
                if (i < _rebindGpTexts.Count && _rebindGpTexts[i] != null && ResonanceEchoInputBindings.SupportsGamepadRebind(act))
                {
                    bool listeningGp = _listeningAction == act && _listeningIsGamepad;
                    _rebindGpTexts[i].text = listeningGp ? "TEKAN TOMBOL..." : ResonanceEchoInputBindings.GetGamepadDisplayName(act);
                }
            }

            if (_footerHintText != null)
            {
                _footerHintText.text = _listeningAction.HasValue
                    ? "Tekan tombol Keyboard / Controller baru untuk mengatur kontrol  •  Esc untuk batal"
                    : "Navigasi: Mouse / W-S / Panah / Analog Kiri  •  Pilih: Klik / Enter / Cross (A)  •  Kembali: Esc / Bulat (B)";
            }
        }

        private void RefreshGuideUI()
        {
            if (_guideControlsText != null)
            {
                string moveKeys = $"{ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.MoveForward)}/{ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.MoveLeft)}/{ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.MoveBackward)}/{ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.MoveRight)}";
                string sprintStr = $"{ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.Sprint)} / {ResonanceEchoInputBindings.GetGamepadDisplayName(EchoBindAction.Sprint)}";
                string crouchStr = $"{ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.Crouch)} / {ResonanceEchoInputBindings.GetGamepadDisplayName(EchoBindAction.Crouch)} (Tekan Sekali)";
                string jumpStr = $"{ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.Jump)} / {ResonanceEchoInputBindings.GetGamepadDisplayName(EchoBindAction.Jump)}";
                string throwStr = $"Klik Kiri / {ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.Throw)} / {ResonanceEchoInputBindings.GetGamepadDisplayName(EchoBindAction.Throw)}";
                string interactStr = $"{ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.Interact)} / {ResonanceEchoInputBindings.GetGamepadDisplayName(EchoBindAction.Interact)}";
                string clapStr = $"Klik Kanan / {ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.Clap)} / {ResonanceEchoInputBindings.GetGamepadDisplayName(EchoBindAction.Clap)}";
                string pauseStr = $"Esc / {ResonanceEchoInputBindings.GetKeyboardDisplayName(EchoBindAction.Pause)} / {ResonanceEchoInputBindings.GetGamepadDisplayName(EchoBindAction.Pause)}";

                _guideControlsText.text =
                    "<size=17><b>KONTROL PEMAIN</b></size>\n\n" +
                    $"• <b>Melangkah</b> : <color=#CCCCCC>{moveKeys} / Panah / Analog Kiri</color>\n" +
                    "• <b>Putar Kamera</b> : <color=#CCCCCC>Mouse / Analog Kanan (Z & ZR)</color>\n" +
                    $"• <b>Berlari (Echo Besar)</b> : <color=#CCCCCC>{sprintStr}</color>\n" +
                    $"• <b>Crouch (Senyap)</b> : <color=#CCCCCC>{crouchStr}</color>\n" +
                    $"• <b>Lompat (Echo Saat Mendarat)</b> : <color=#CCCCCC>{jumpStr}</color>\n" +
                    $"• <b>Lempar Objek</b> : <color=#CCCCCC>Tahan & Lepas {throwStr}</color>\n" +
                    $"• <b>Ambil Barang & Buka Pintu</b> : <color=#CCCCCC>{interactStr}</color>\n" +
                    "• <b>Quick Access Kanan Bawah</b> : <color=#CCCCCC>1 - 4 / Scroll / D-Pad / L1-R1</color>\n" +
                    $"• <b>Tepuk Tangan Echo</b> : <color=#CCCCCC>{clapStr}</color> | <b>Pause</b> : <color=#CCCCCC>{pauseStr}</color>";
            }

            if (_guideMechanicsText != null)
            {
                _guideMechanicsText.text =
                    "<size=17><b>MEKANIK & 3 LEVEL GAME</b></size>\n\n" +
                    "• <b>Level 1</b> : Latihan echolocation di arena — <b>tanpa monster</b> & <color=#33FF55><b>pintu tanpa kunci</b></color>.\n" +
                    "• <b>Level 2</b> : Ada <color=#FF4444><b>Serigala & Laba-Laba Dinding</b></color>, buka <color=#33FF55><b>Pintu Hijau</b></color> tanpa kunci.\n" +
                    "• <b>Level 3</b> : Ada <color=#FF4444><b>Serigala & Laba-Laba Dinding</b></color>, cari <color=#FFE620><b>Kunci Kuning</b></color> lalu buka <color=#33FF55><b>Pintu Hijau</b></color>.\n" +
                    "• <b>Barang Lempar & Tepuk Tangan</b> : Lempar barang atau klik kanan (tepuk tangan) untuk memancarkan gelombang echo.\n" +
                    "• <b>Crouch (Merunduk)</b> : Echo lebih kecil & <b>TIDAK terdengar</b> oleh Monster.\n" +
                    "• <b>Bar Suara</b> : Saat <color=#FF4444><b>MERAH</b></color>, monster mengejar sumber suara; saat kembali <color=#FFFFFF><b>PUTIH</b></color>, monster berhenti.";
            }
        }

        private void RefreshHighlightsAndVisuals()
        {
            Sprite primary = ResolvePrimarySprite();
            Sprite secondary = ResolveSecondarySprite();

            if (_currentPage == MenuPage.Root)
            {
                for (int i = 0; i < _rootButtons.Count; i++)
                {
                    ApplySlotHighlight(_rootButtons[i], _selectedIndex == i, primary, secondary);
                }
            }
            else if (_currentPage == MenuPage.LevelSelect)
            {
                for (int i = 0; i < _levelButtons.Count; i++)
                {
                    ApplySlotHighlight(_levelButtons[i], _selectedIndex == i, primary, secondary);
                }
            }
            else if (_currentPage == MenuPage.Options)
            {
                for (int i = 0; i < _optionRowHighlights.Count; i++)
                {
                    if (_optionRowHighlights[i] != null)
                    {
                        _optionRowHighlights[i].color = (_selectedIndex == i) ? new Color(1f, 1f, 1f, 0.12f) : new Color(1f, 1f, 1f, 0f);
                    }
                }
                // Option button indices map to items 3..8 in _optionRowHighlightTargets[0..5]
                for (int i = 0; i < _optionRowHighlightTargets.Count; i++)
                {
                    int optIndex = i + 3;
                    ApplySlotHighlight(_optionRowHighlightTargets[i], _selectedIndex == optIndex, primary, secondary);
                }
            }
            else if (_currentPage == MenuPage.Controls)
            {
                EchoBindAction[] actions = ResonanceEchoInputBindings.AllActions;
                for (int i = 0; i < actions.Length; i++)
                {
                    bool rowSelected = _selectedIndex == i;
                    if (i < _controlRowHighlights.Count && _controlRowHighlights[i] != null)
                    {
                        _controlRowHighlights[i].color = rowSelected ? new Color(1f, 1f, 1f, 0.12f) : new Color(1f, 1f, 1f, 0f);
                    }

                    bool kbActive = (_listeningAction == actions[i] && !_listeningIsGamepad) || (rowSelected && _controlsColumnIndex == 0);
                    bool gpActive = (_listeningAction == actions[i] && _listeningIsGamepad) || (rowSelected && _controlsColumnIndex == 1);

                    if (i < _rebindKbSlots.Count) ApplySlotHighlight(_rebindKbSlots[i], kbActive, primary, secondary);
                    if (i < _rebindGpSlots.Count) ApplySlotHighlight(_rebindGpSlots[i], gpActive, primary, secondary);
                }
                ApplySlotHighlight(_controlsResetSlot, _selectedIndex == actions.Length, primary, secondary);
                ApplySlotHighlight(_controlsBackSlot, _selectedIndex == actions.Length + 1, primary, secondary);
            }
            else if (_currentPage == MenuPage.Guide)
            {
                ApplySlotHighlight(_guideBackSlot, true, primary, secondary);
            }
        }

        private static void ApplySlotHighlight(MenuButtonSlot slot, bool highlighted, Sprite primary, Sprite secondary)
        {
            if (slot == null) return;
            if (slot.image != null)
            {
                slot.image.sprite = highlighted ? primary : secondary;
                slot.image.color = Color.white;
                slot.image.type = Image.Type.Sliced;
            }
            if (slot.label != null)
            {
                slot.label.color = highlighted
                    ? new Color(0.03f, 0.09f, 0.12f, 1f)
                    : new Color(0.88f, 0.96f, 0.98f, 1f);
            }
        }

        #region UI Hierarchy Builder Helpers

        private static GameObject CreateUINode(string name, Transform parent, Vector2 anchoredPos, Vector2 sizeDelta, bool stretchFull = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            if (stretchFull)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            else
            {
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = anchoredPos;
                rt.sizeDelta = sizeDelta;
            }
            return go;
        }

        private static GameObject CreateCenterNode(string name, Transform parent, float x, float y, float w, float h)
        {
            return CreateUINode(name, parent, new Vector2(x, y), new Vector2(w, h), false);
        }

        private GameObject CreatePanelBox(string name, Transform parent, float x, float y, float w, float h)
        {
            GameObject go = CreateCenterNode(name, parent, x, y, w, h);
            Image img = go.AddComponent<Image>();
            img.sprite = ResolvePanelSprite();
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            return go;
        }

        private GameObject CreateRowHighlightBox(string name, Transform parent, float x, float y, float w, float h, out Image img)
        {
            GameObject go = CreateCenterNode(name, parent, x, y, w, h);
            img = go.AddComponent<Image>();
            img.sprite = _solidSprite;
            img.color = new Color(1f, 1f, 1f, 0f);
            return go;
        }

        private Text CreateLabel(string name, Transform parent, float x, float y, float w, float h, string content, int fontSize, FontStyle style, Color col, TextAnchor alignment)
        {
            GameObject go = CreateCenterNode(name, parent, x, y, w, h);
            Text txt = go.AddComponent<Text>();
            txt.font = _uiFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = col;
            txt.alignment = alignment;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        private MenuButtonSlot CreateSpriteButton(string name, Transform parent, float x, float y, float w, float h, string text, bool isSmall)
        {
            GameObject go = CreateCenterNode(name, parent, x, y, w, h);
            Image img = go.AddComponent<Image>();
            img.sprite = ResolveSecondarySprite();
            img.type = Image.Type.Sliced;
            img.color = Color.white;

            Button btn = go.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;

            Text txt = CreateLabel("Text", go.transform, 0f, 0f, w - 16f, h - 4f, text, isSmall ? 14 : 20, FontStyle.Bold, new Color(0.88f, 0.96f, 0.98f, 1f), TextAnchor.MiddleCenter);

            return new MenuButtonSlot
            {
                button = btn,
                image = img,
                label = txt,
                rect = go.GetComponent<RectTransform>()
            };
        }

        private void BuildSliderRow(string name, Transform parent, float y, float rowW, string labelTitle, float min, float max, out Slider slider, out Text valText, out Image hlImg)
        {
            GameObject rowGo = CreateRowHighlightBox(name, parent, 0f, y, rowW + 20f, 40f, out hlImg);
            CreateLabel("Text_Label", rowGo.transform, -195f, 0f, 250f, 34f, labelTitle, 16, FontStyle.Normal, new Color(0.90f, 0.90f, 0.90f, 1f), TextAnchor.MiddleLeft);

            float sliderW = rowW - 350f;
            GameObject sliderGo = CreateCenterNode("Slider", rowGo.transform, 95f, 0f, sliderW, 24f);
            slider = sliderGo.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;

            GameObject bgGo = CreateUINode("Background", sliderGo.transform, Vector2.zero, new Vector2(0f, 10f), false);
            RectTransform bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.25f);
            bgRt.anchorMax = new Vector2(1f, 0.75f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = ResolveSecondarySprite();
            bgImg.type = Image.Type.Sliced;
            bgImg.color = Color.white;

            GameObject fillArea = CreateUINode("Fill Area", sliderGo.transform, Vector2.zero, Vector2.zero, true);
            RectTransform faRt = fillArea.GetComponent<RectTransform>();
            faRt.offsetMin = new Vector2(4f, 6f);
            faRt.offsetMax = new Vector2(-4f, -6f);

            GameObject fillGo = CreateUINode("Fill", fillArea.transform, Vector2.zero, Vector2.zero, true);
            Image fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = _solidSprite;
            fillImg.color = new Color(0.32f, 0.92f, 0.98f, 0.95f);

            GameObject handleArea = CreateUINode("Handle Slide Area", sliderGo.transform, Vector2.zero, Vector2.zero, true);
            RectTransform haRt = handleArea.GetComponent<RectTransform>();
            haRt.offsetMin = new Vector2(8f, 0f);
            haRt.offsetMax = new Vector2(-8f, 0f);

            GameObject handleGo = CreateCenterNode("Handle", handleArea.transform, 0f, 0f, 16f, 22f);
            Image handleImg = handleGo.AddComponent<Image>();
            handleImg.sprite = ResolvePrimarySprite();
            handleImg.type = Image.Type.Sliced;
            handleImg.color = Color.white;

            slider.fillRect = fillGo.GetComponent<RectTransform>();
            slider.handleRect = handleGo.GetComponent<RectTransform>();
            slider.targetGraphic = handleImg;
            slider.transition = Selectable.Transition.None;

            valText = CreateLabel("Text_Value", rowGo.transform, 286f, 0f, 80f, 34f, string.Empty, 16, FontStyle.Bold, Color.white, TextAnchor.MiddleRight);
        }

        private static void AddExistingSlot(List<MenuButtonSlot> list, Transform parent, string childName, bool isSmall)
        {
            list.Add(ExtractSlot(parent.Find(childName), isSmall));
        }

        private static MenuButtonSlot ExtractSlot(Transform tf, bool isSmall)
        {
            if (tf == null) return null;
            return new MenuButtonSlot
            {
                button = tf.GetComponent<Button>(),
                image = tf.GetComponent<Image>(),
                label = tf.Find("Text")?.GetComponent<Text>(),
                rect = tf.GetComponent<RectTransform>()
            };
        }

        private static void WireButton(List<MenuButtonSlot> list, int idx, Action onClick)
        {
            if (idx < 0 || idx >= list.Count || list[idx]?.button == null) return;
            list[idx].button.onClick.RemoveAllListeners();
            list[idx].button.onClick.AddListener(() => onClick());
        }

        private static void WireTransformButton(Transform tf, Action onClick)
        {
            if (tf == null) return;
            Button btn = tf.GetComponent<Button>();
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => onClick());
        }

        private static void DestroyImmediateSafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        #endregion

#if ENABLE_INPUT_SYSTEM
        private static bool IsJoystickButtonPressed(Joystick js, string buttonName)
        {
            return js != null && js.TryGetChildControl<ButtonControl>(buttonName) is ButtonControl btn && btn.isPressed;
        }

        private static bool WasJoystickButtonPressedThisFrame(Joystick js, string buttonName)
        {
            return js != null && js.TryGetChildControl<ButtonControl>(buttonName) is ButtonControl btn && btn.wasPressedThisFrame;
        }
#endif
    }
}
