using UnityEngine;

namespace EcholocationGame
{
    public static class ResonanceEchoSettings
    {
        private const string KeyMasterVolume = "RE_MasterVolume";
        private const string KeyMouseSensitivity = "RE_MouseSensitivity";
        private const string KeyGamepadSensitivity = "RE_GamepadSensitivity";
        private const string KeyInvertGamepadY = "RE_InvertGamepadY";
        private const string KeySelectedLevel = "RE_SelectedLevel";
        private const string KeyIsFullscreen = "RE_IsFullscreen";
        private const string KeyWindowResIndex = "RE_WindowResIndex";

        public static readonly (int width, int height)[] WindowResolutions =
        {
            (1024, 576),
            (1280, 720),
            (1366, 768),
            (1600, 900),
            (1920, 1080)
        };

        private static bool _displayAppliedOnce;

        public const int MaxLevel = 3;

        public static bool IsFullscreen
        {
            get => PlayerPrefs.GetInt(KeyIsFullscreen, 1) == 1;
            set => PlayerPrefs.SetInt(KeyIsFullscreen, value ? 1 : 0);
        }

        public static int WindowResolutionIndex
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeyWindowResIndex, 1), 0, WindowResolutions.Length - 1);
            set => PlayerPrefs.SetInt(KeyWindowResIndex, Mathf.Clamp(value, 0, WindowResolutions.Length - 1));
        }

        public static string GetWindowResolutionLabel()
        {
            var res = WindowResolutions[WindowResolutionIndex];
            return $"{res.width} x {res.height}";
        }

        public static void CycleWindowResolution(int dir)
        {
            int count = WindowResolutions.Length;
            int next = (WindowResolutionIndex + (dir >= 0 ? 1 : count - 1)) % count;
            WindowResolutionIndex = next;
            IsFullscreen = false;
            Save();
            ApplyDisplaySettings();
        }

        public static void ApplyDisplaySettings()
        {
            _displayAppliedOnce = true;
            if (IsFullscreen)
            {
                Resolution native = Screen.currentResolution;
                int w = native.width > 0 ? native.width : 1920;
                int h = native.height > 0 ? native.height : 1080;
                Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
            }
            else
            {
                var res = WindowResolutions[WindowResolutionIndex];
                Screen.SetResolution(res.width, res.height, FullScreenMode.Windowed);
            }
        }

        public static void EnsureDisplayAppliedOnStartup()
        {
            if (!_displayAppliedOnce)
            {
                ApplyDisplaySettings();
            }
        }

        public static int CurrentLevel
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeySelectedLevel, 1), 1, MaxLevel);
            set => PlayerPrefs.SetInt(KeySelectedLevel, Mathf.Clamp(value, 1, MaxLevel));
        }

        public static bool LevelHasEnemy => CurrentLevel >= 2;
        public static bool LevelRequiresKey => CurrentLevel >= 3;

        public static string GetLevelLabel(int level)
        {
            return level switch
            {
                1 => "LEVEL 1 — LATIHAN ECHO",
                2 => "LEVEL 2 — BAHAYA MONSTER",
                _ => "LEVEL 3 — KUNCI & PELARIAN"
            };
        }

        public static string GetLevelDescription(int level)
        {
            return level switch
            {
                1 => "Tanpa Monster & Pintu Tanpa Kunci",
                2 => "Ada Monster & Pintu Tanpa Kunci",
                _ => "Ada Monster, Pintu & Kunci Kuning"
            };
        }

        public static float MasterVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMasterVolume, 1.0f));
            set
            {
                float v = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(KeyMasterVolume, v);
                AudioListener.volume = v;
            }
        }

        public static float MouseSensitivity
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(KeyMouseSensitivity, 0.16f), 0.04f, 0.60f);
            set => PlayerPrefs.SetFloat(KeyMouseSensitivity, Mathf.Clamp(value, 0.04f, 0.60f));
        }

        public static float GamepadSensitivity
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(KeyGamepadSensitivity, 130f), 40f, 260f);
            set => PlayerPrefs.SetFloat(KeyGamepadSensitivity, Mathf.Clamp(value, 40f, 260f));
        }

        public static bool InvertGamepadY
        {
            get => PlayerPrefs.GetInt(KeyInvertGamepadY, 0) == 1;
            set => PlayerPrefs.SetInt(KeyInvertGamepadY, value ? 1 : 0);
        }

        public static void Save()
        {
            PlayerPrefs.Save();
        }

        public static void ResetToDefaults()
        {
            MasterVolume = 1.0f;
            MouseSensitivity = 0.16f;
            GamepadSensitivity = 130f;
            InvertGamepadY = false;
            IsFullscreen = true;
            WindowResolutionIndex = 1;
            Save();
            ApplyDisplaySettings();
            ApplyToActiveScene();
        }

        public static void ApplyToActiveScene()
        {
            AudioListener.volume = MasterVolume;

            EcholocationPlayerController player = Object.FindFirstObjectByType<EcholocationPlayerController>();
            if (player != null)
            {
                player.mouseSensitivity = MouseSensitivity;
                player.gamepadLookSensitivity = GamepadSensitivity;
                player.invertGamepadY = InvertGamepadY;
            }
        }
    }
}
