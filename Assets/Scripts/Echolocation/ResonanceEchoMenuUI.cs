using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace EcholocationGame
{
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
            Guide = 2
        }

        private struct SonarRingAnim
        {
            public Vector2 center;
            public float phase;
            public float speed;
            public float maxRadius;
            public bool isRed;
        }

        public static bool IsGamePaused { get; private set; }

        [Header("Menu Configuration")]
        public MenuMode menuMode = MenuMode.MainMenu;
        public string mainMenuSceneName = "MainMenu";
        public string gameplaySceneName = "SampleScene";

        private MenuPage _currentPage = MenuPage.Root;
        private bool _isPaused;
        private int _selectedIndex;
        private float _navCooldown;
        private bool _prevPausePressed;

        // Cached textures & styles
        private Texture2D _ringTex;
        private Texture2D _solidTex;
        private SonarRingAnim[] _rings;
        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _buttonSelectedStyle;
        private GUIStyle _panelHeaderStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _labelBoldStyle;
        private GUIStyle _guideBodyStyle;
        private GUIStyle _footerHintStyle;
        private bool _stylesInitialized;

        private const float VirtualWidth = 1280f;
        private const float VirtualHeight = 720f;

        private void Awake()
        {
            IsGamePaused = false;
            _isPaused = false;
            Time.timeScale = 1f;

            ResonanceEchoSettings.ApplyToActiveScene();
            InitSonarBackground();
        }

        private void Start()
        {
            if (menuMode == MenuMode.MainMenu)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            ResonanceEchoSettings.ApplyToActiveScene();
        }

        private void OnDestroy()
        {
            if (IsGamePaused)
            {
                IsGamePaused = false;
                Time.timeScale = 1f;
            }
            if (_ringTex != null) Destroy(_ringTex);
        }

        private void InitSonarBackground()
        {
            _solidTex = Texture2D.whiteTexture;

            // Buat tekstur cincin sonar anti-aliased 256x256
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
                    // Puncak di r = 0.94 dengan tepi halus
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.92f) / 0.038f, 2f));
                    float mask = r <= 1.0f ? 1f : 0f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, ring * mask);
                }
            }
            _ringTex.SetPixels(pixels);
            _ringTex.Apply();

            _rings = new SonarRingAnim[]
            {
                new SonarRingAnim { center = new Vector2(640f, 360f), phase = 0.0f, speed = 0.22f, maxRadius = 560f, isRed = false },
                new SonarRingAnim { center = new Vector2(640f, 360f), phase = 0.5f, speed = 0.22f, maxRadius = 560f, isRed = false },
                new SonarRingAnim { center = new Vector2(210f, 540f), phase = 0.25f, speed = 0.18f, maxRadius = 320f, isRed = true },
                new SonarRingAnim { center = new Vector2(1060f, 190f), phase = 0.7f, speed = 0.19f, maxRadius = 340f, isRed = false }
            };
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // Update animasi gelombang sonar latar belakang
            if (_rings != null)
            {
                for (int i = 0; i < _rings.Length; i++)
                {
                    _rings[i].phase += _rings[i].speed * dt;
                    if (_rings[i].phase >= 1f) _rings[i].phase -= 1f;
                }
            }

            if (menuMode == MenuMode.PauseMenu)
            {
                HandlePauseToggleInput();
                if (!_isPaused) return;
            }

            HandleMenuNavigationInput(dt);
        }

        private void HandlePauseToggleInput()
        {
            bool pausePressedNow = false;
            bool pauseDown = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                pauseDown |= kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame;
            }

            var gp = Gamepad.current;
            if (gp != null)
            {
                pauseDown |= gp.startButton.wasPressedThisFrame;
            }

            var js = Joystick.current;
            if (js != null)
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
                    // Jika sedang di Option atau Panduan, Esc/Start kembali ke halaman utama Pause dulu
                    _currentPage = MenuPage.Root;
                    _selectedIndex = 0;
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
            _currentPage = MenuPage.Root;
            _selectedIndex = 0;

            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;

            if (!paused)
            {
                ResonanceEchoSettings.Save();
                ResonanceEchoSettings.ApplyToActiveScene();
            }
        }

        private void HandleMenuNavigationInput(float dt)
        {
            if (_navCooldown > 0f) _navCooldown -= dt;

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

            if (_currentPage == MenuPage.Options && Mathf.Abs(horiz) > 0.5f && _navCooldown <= 0f)
            {
                AdjustOptionBySelection(horiz > 0 ? 1 : -1);
                _navCooldown = 0.14f;
            }

            if (backPressed && _currentPage != MenuPage.Root)
            {
                _currentPage = MenuPage.Root;
                _selectedIndex = 0;
                ResonanceEchoSettings.Save();
                return;
            }

            if (submitPressed)
            {
                ActivateCurrentSelection();
            }
        }

        private int GetCurrentPageItemCount()
        {
            return _currentPage switch
            {
                MenuPage.Options => 6,
                MenuPage.Guide => 1,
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
                        case 0: OnPlayClicked(); break;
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
            else if (_currentPage == MenuPage.Options)
            {
                switch (_selectedIndex)
                {
                    case 3:
                        ResonanceEchoSettings.InvertGamepadY = !ResonanceEchoSettings.InvertGamepadY;
                        ResonanceEchoSettings.ApplyToActiveScene();
                        break;
                    case 4:
                        ResonanceEchoSettings.ResetToDefaults();
                        break;
                    case 5:
                        ResonanceEchoSettings.Save();
                        _currentPage = MenuPage.Root;
                        _selectedIndex = 1;
                        break;
                }
            }
            else if (_currentPage == MenuPage.Guide)
            {
                _currentPage = MenuPage.Root;
                _selectedIndex = 2;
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
            }
            ResonanceEchoSettings.ApplyToActiveScene();
        }

        private void OpenOptions()
        {
            _currentPage = MenuPage.Options;
            _selectedIndex = 0;
        }

        private void OpenGuide()
        {
            _currentPage = MenuPage.Guide;
            _selectedIndex = 0;
        }

        private void OnPlayClicked()
        {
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

        private void EnsureStyles()
        {
            if (_stylesInitialized) return;
            _stylesInitialized = true;

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 54,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };

            _subtitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.75f, 0.75f, 0.75f, 0.9f) }
            };

            _buttonStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.92f, 0.92f, 0.92f, 1f) },
                hover = { textColor = Color.black },
                active = { textColor = Color.black }
            };

            _buttonSelectedStyle = new GUIStyle(_buttonStyle)
            {
                normal = { textColor = Color.black }
            };

            _panelHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 28,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 16,
                normal = { textColor = new Color(0.90f, 0.90f, 0.90f, 1f) }
            };

            _labelBoldStyle = new GUIStyle(_labelStyle)
            {
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };

            _guideBodyStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 14,
                richText = true,
                wordWrap = true,
                normal = { textColor = new Color(0.90f, 0.90f, 0.90f, 1f) }
            };

            _footerHintStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                normal = { textColor = new Color(0.65f, 0.65f, 0.65f, 0.95f) }
            };
        }

        private void OnGUI()
        {
            if (menuMode == MenuMode.PauseMenu && !_isPaused) return;

            EnsureStyles();

            Matrix4x4 prevMatrix = GUI.matrix;
            float scaleX = Screen.width / VirtualWidth;
            float scaleY = Screen.height / VirtualHeight;
            float uniformScale = Mathf.Min(scaleX, scaleY);
            float offsetX = (Screen.width - VirtualWidth * uniformScale) * 0.5f;
            float offsetY = (Screen.height - VirtualHeight * uniformScale) * 0.5f;
            GUI.matrix = Matrix4x4.TRS(new Vector3(offsetX, offsetY, 0f), Quaternion.identity, new Vector3(uniformScale, uniformScale, 1f));

            // Latar belakang penuh
            GUI.color = menuMode == MenuMode.MainMenu
                ? new Color(0.01f, 0.01f, 0.01f, 1f)
                : new Color(0f, 0f, 0f, 0.86f);
            GUI.DrawTexture(new Rect(-offsetX / uniformScale, -offsetY / uniformScale, Screen.width / uniformScale, Screen.height / uniformScale), _solidTex);

            DrawAnimatedSonarRings();

            switch (_currentPage)
            {
                case MenuPage.Options:
                    DrawOptionsPage();
                    break;
                case MenuPage.Guide:
                    DrawGuidePage();
                    break;
                default:
                    DrawRootPage();
                    break;
            }

            GUI.color = Color.white;
            GUI.Label(
                new Rect(0f, VirtualHeight - 36f, VirtualWidth, 24f),
                "Navigasi: Mouse / W-S / Panah / Analog Kiri  •  Pilih: Klik / Enter / Cross (A)  •  Kembali: Esc / Bulat (B)",
                _footerHintStyle);

            GUI.matrix = prevMatrix;
        }

        private void DrawAnimatedSonarRings()
        {
            if (_rings == null || _ringTex == null) return;

            for (int i = 0; i < _rings.Length; i++)
            {
                SonarRingAnim ring = _rings[i];
                float r = Mathf.Lerp(18f, ring.maxRadius, ring.phase);
                float alpha = (1f - ring.phase) * (ring.phase < 0.1f ? ring.phase / 0.1f : 1f) * 0.32f;

                GUI.color = ring.isRed
                    ? new Color(1f, 0.18f, 0.18f, alpha)
                    : new Color(1f, 1f, 1f, alpha);

                Rect rect = new Rect(ring.center.x - r, ring.center.y - r, r * 2f, r * 2f);
                GUI.DrawTexture(rect, _ringTex);
            }
            GUI.color = Color.white;
        }

        private void DrawRootPage()
        {
            // Title
            GUI.color = Color.white;
            GUI.Label(new Rect(0f, 105f, VirtualWidth, 72f), "RESONANCE ECHO", _titleStyle);

            string subtitle = menuMode == MenuMode.MainMenu
                ? "SURVIVAL ECHOLOCATION"
                : "PAUSE MENU";
            GUI.Label(new Rect(0f, 172f, VirtualWidth, 28f), subtitle, _subtitleStyle);

            // Garis pemisah putih tipis
            GUI.color = new Color(1f, 1f, 1f, 0.35f);
            GUI.DrawTexture(new Rect(VirtualWidth * 0.5f - 170f, 212f, 340f, 2f), _solidTex);

            float btnWidth = 340f;
            float btnHeight = 52f;
            float spacing = 14f;
            float startX = (VirtualWidth - btnWidth) * 0.5f;
            float startY = 250f;

            if (menuMode == MenuMode.MainMenu)
            {
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 0, btnWidth, btnHeight), "PLAY", 0)) OnPlayClicked();
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 1, btnWidth, btnHeight), "OPTION", 1)) OpenOptions();
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 2, btnWidth, btnHeight), "PANDUAN", 2)) OpenGuide();
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 3, btnWidth, btnHeight), "EXIT", 3)) OnExitClicked();
            }
            else
            {
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 0, btnWidth, btnHeight), "PLAY (LANJUTKAN)", 0)) SetPaused(false);
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 1, btnWidth, btnHeight), "OPTION", 1)) OpenOptions();
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 2, btnWidth, btnHeight), "PANDUAN", 2)) OpenGuide();
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 3, btnWidth, btnHeight), "MAIN MENU", 3)) ReturnToMainMenu();
                if (DrawMenuButton(new Rect(startX, startY + (btnHeight + spacing) * 4, btnWidth, btnHeight), "EXIT", 4)) OnExitClicked();
            }
        }

        private void DrawOptionsPage()
        {
            float panelW = 660f;
            float panelH = 470f;
            float px = (VirtualWidth - panelW) * 0.5f;
            float py = 115f;

            DrawFramedPanel(new Rect(px, py, panelW, panelH));
            GUI.Label(new Rect(px, py + 18f, panelW, 42f), "OPTION", _panelHeaderStyle);

            float rowX = px + 44f;
            float rowW = panelW - 88f;
            float y = py + 84f;
            float rowStep = 56f;

            // 0. Master Volume
            DrawSliderRow(rowX, y, rowW, "Volume Suara", ResonanceEchoSettings.MasterVolume, 0f, 1f,
                v => $"{Mathf.RoundToInt(v * 100f)}%",
                v => { ResonanceEchoSettings.MasterVolume = v; ResonanceEchoSettings.ApplyToActiveScene(); },
                0);

            // 1. Mouse Sensitivity
            DrawSliderRow(rowX, y + rowStep * 1, rowW, "Sensitivitas Mouse", ResonanceEchoSettings.MouseSensitivity, 0.04f, 0.60f,
                v => v.ToString("0.00"),
                v => { ResonanceEchoSettings.MouseSensitivity = v; ResonanceEchoSettings.ApplyToActiveScene(); },
                1);

            // 2. Gamepad Sensitivity
            DrawSliderRow(rowX, y + rowStep * 2, rowW, "Sensitivitas Analog Gamepad", ResonanceEchoSettings.GamepadSensitivity, 40f, 260f,
                v => $"{Mathf.RoundToInt(v)}",
                v => { ResonanceEchoSettings.GamepadSensitivity = v; ResonanceEchoSettings.ApplyToActiveScene(); },
                2);

            // 3. Invert Gamepad Y
            float invertYPos = y + rowStep * 3;
            DrawRowHighlight(new Rect(rowX - 10f, invertYPos - 4f, rowW + 20f, 42f), _selectedIndex == 3);
            GUI.Label(new Rect(rowX, invertYPos, 280f, 34f), "Invert Kamera Y (Gamepad)", _selectedIndex == 3 ? _labelBoldStyle : _labelStyle);
            string toggleLabel = ResonanceEchoSettings.InvertGamepadY ? "ON" : "OFF";
            if (DrawSmallButton(new Rect(rowX + rowW - 140f, invertYPos, 140f, 34f), toggleLabel, _selectedIndex == 3))
            {
                ResonanceEchoSettings.InvertGamepadY = !ResonanceEchoSettings.InvertGamepadY;
                ResonanceEchoSettings.ApplyToActiveScene();
            }

            // 4. Reset Default & 5. Kembali
            float bottomBtnY = py + panelH - 72f;
            if (DrawMenuButton(new Rect(rowX, bottomBtnY, 260f, 46f), "RESET DEFAULT", 4))
            {
                ResonanceEchoSettings.ResetToDefaults();
            }

            if (DrawMenuButton(new Rect(rowX + rowW - 260f, bottomBtnY, 260f, 46f), "KEMBALI", 5))
            {
                ResonanceEchoSettings.Save();
                _currentPage = MenuPage.Root;
                _selectedIndex = 1;
            }
        }

        private void DrawGuidePage()
        {
            float panelW = 1040f;
            float panelH = 540f;
            float px = (VirtualWidth - panelW) * 0.5f;
            float py = 80f;

            DrawFramedPanel(new Rect(px, py, panelW, panelH));
            GUI.Label(new Rect(px, py + 16f, panelW, 42f), "PANDUAN BERMAIN — RESONANCE ECHO", _panelHeaderStyle);

            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            GUI.DrawTexture(new Rect(px + 32f, py + 64f, panelW - 64f, 1.5f), _solidTex);
            GUI.color = Color.white;

            float colW = (panelW - 96f) * 0.5f;
            float leftX = px + 34f;
            float rightX = leftX + colW + 28f;
            float contentY = py + 80f;
            float contentH = panelH - 155f;

            string controlsText =
                "<size=17><b>KONTROL PEMAIN</b></size>\n\n" +
                "• <b>Melangkah</b> : <color=#CCCCCC>WASD / Panah / Analog Kiri</color>\n" +
                "• <b>Putar Kamera</b> : <color=#CCCCCC>Mouse / Analog Kanan (Z & ZR)</color>\n" +
                "• <b>Berlari (Echo Besar)</b> : <color=#CCCCCC>Shift / L3 / L2 / Twin Btn6</color>\n" +
                "• <b>Crouch (Senyap)</b> : <color=#CCCCCC>C / Ctrl / Bulat (B) / Twin Btn7 (Tekan Sekali)</color>\n" +
                "• <b>Lompat (Echo Saat Mendarat)</b> : <color=#CCCCCC>Space / Cross (A) / Twin Btn2</color>\n" +
                "• <b>Lempar Objek</b> : <color=#CCCCCC>Tahan & Lepas Klik Kiri / F / Kotak (X) / R2</color>\n" +
                "• <b>Ambil Barang & Buka Pintu</b> : <color=#CCCCCC>E / Segitiga (Y) / Twin Btn1</color>\n" +
                "• <b>Quick Access Kanan Bawah</b> : <color=#CCCCCC>1 - 4 / Scroll / D-Pad / L1-R1</color>\n" +
                "• <b>Ping Manual</b> : <color=#CCCCCC>Klik Kanan / Q / R3</color> | <b>Pause</b> : <color=#CCCCCC>Esc / P / Start</color>";

            string mechanicsText =
                "<size=17><b>MEKANIK & TUJUAN GAME</b></size>\n\n" +
                "• <b>Tujuan Utama</b> : Cari <color=#FFE620><b>Kunci Kuning</b></color> di arena lalu buka <color=#33FF55><b>Pintu Hijau</b></color> untuk keluar.\n" +
                "• <b>Barang Terbatas & Bisa Diambil</b> : Awalnya kamu membawa <b>5 barang lempar</b>. Barang yang sudah dilempar & barang di arena memiliki indikator dan bisa diambil lagi.\n" +
                "• <b>Crouch (Merunduk)</b> : Echo lebih kecil dari berjalan dan <b>TIDAK terdengar</b> oleh Monster.\n" +
                "• <b>Berlari / Lempar / Lompat</b> : Menghasilkan echo lebih besar. Barang lempar memancarkan echo saat tertabrak dan mengecil tiap pantulan.\n" +
                "• <b>Bar Suara & Monster</b> :\n" +
                "   - Monster tidak terlihat kecuali terkena <b>echo dari kita</b> (menyala merah), namun <b>echo langkah berjalannya</b> selalu terlihat merah.\n" +
                "   - Saat bar menjadi <color=#FF4444><b>MERAH</b></color>, monster mengejar sumber suara; saat kembali <color=#FFFFFF><b>PUTIH</b></color>, monster berhenti.";

            GUI.Label(new Rect(leftX, contentY, colW, contentH), controlsText, _guideBodyStyle);
            GUI.Label(new Rect(rightX, contentY, colW, contentH), mechanicsText, _guideBodyStyle);

            if (DrawMenuButton(new Rect((VirtualWidth - 260f) * 0.5f, py + panelH - 64f, 260f, 46f), "KEMBALI", 0))
            {
                _currentPage = MenuPage.Root;
                _selectedIndex = 2;
            }
        }

        private void DrawFramedPanel(Rect rect)
        {
            GUI.color = new Color(0.03f, 0.03f, 0.03f, 0.94f);
            GUI.DrawTexture(rect, _solidTex);

            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 2f), _solidTex);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), _solidTex);
            GUI.DrawTexture(new Rect(rect.x, rect.y, 2f, rect.height), _solidTex);
            GUI.DrawTexture(new Rect(rect.xMax - 2f, rect.y, 2f, rect.height), _solidTex);
            GUI.color = Color.white;
        }

        private void DrawRowHighlight(Rect rect, bool selected)
        {
            if (!selected) return;
            GUI.color = new Color(1f, 1f, 1f, 0.12f);
            GUI.DrawTexture(rect, _solidTex);
            GUI.color = Color.white;
        }

        private void DrawSliderRow(
            float x, float y, float width,
            string title, float value, float min, float max,
            System.Func<float, string> formatValue,
            System.Action<float> onChanged,
            int rowIndex)
        {
            bool selected = _selectedIndex == rowIndex;
            DrawRowHighlight(new Rect(x - 10f, y - 4f, width + 20f, 42f), selected);

            GUI.Label(new Rect(x, y, 250f, 34f), title, selected ? _labelBoldStyle : _labelStyle);

            float sliderX = x + 260f;
            float sliderW = width - 350f;
            float newVal = GUI.HorizontalSlider(new Rect(sliderX, y + 10f, sliderW, 20f), value, min, max);
            if (!Mathf.Approximately(newVal, value))
            {
                onChanged(newVal);
            }

            GUIStyle valStyle = new GUIStyle(_labelBoldStyle) { alignment = TextAnchor.MiddleRight };
            GUI.Label(new Rect(x + width - 80f, y, 80f, 34f), formatValue(newVal), valStyle);
        }

        private bool DrawMenuButton(Rect rect, string text, int index)
        {
            bool hovered = rect.Contains(Event.current.mousePosition);
            if (hovered && Event.current.type == EventType.MouseMove)
            {
                _selectedIndex = index;
            }

            bool highlighted = _selectedIndex == index || hovered;

            GUI.color = highlighted ? Color.white : new Color(0.08f, 0.08f, 0.08f, 0.92f);
            GUI.DrawTexture(rect, _solidTex);

            if (!highlighted)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.55f);
                GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 1.5f), _solidTex);
                GUI.DrawTexture(new Rect(rect.x, rect.yMax - 1.5f, rect.width, 1.5f), _solidTex);
                GUI.DrawTexture(new Rect(rect.x, rect.y, 1.5f, rect.height), _solidTex);
                GUI.DrawTexture(new Rect(rect.xMax - 1.5f, rect.y, 1.5f, rect.height), _solidTex);
            }

            GUI.color = Color.white;
            bool clicked = GUI.Button(rect, text, highlighted ? _buttonSelectedStyle : _buttonStyle);
            if (clicked)
            {
                _selectedIndex = index;
            }
            return clicked;
        }

        private bool DrawSmallButton(Rect rect, string text, bool highlighted)
        {
            bool hovered = rect.Contains(Event.current.mousePosition);
            bool active = highlighted || hovered;
            GUI.color = active ? Color.white : new Color(0.15f, 0.15f, 0.15f, 1f);
            GUI.DrawTexture(rect, _solidTex);
            GUI.color = Color.white;
            return GUI.Button(rect, text, active ? _buttonSelectedStyle : _buttonStyle);
        }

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
