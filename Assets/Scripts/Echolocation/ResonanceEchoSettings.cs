using UnityEngine;

namespace EcholocationGame
{
    public static class ResonanceEchoSettings
    {
        private const string KeyMasterVolume = "RE_MasterVolume";
        private const string KeyMouseSensitivity = "RE_MouseSensitivity";
        private const string KeyGamepadSensitivity = "RE_GamepadSensitivity";
        private const string KeyInvertGamepadY = "RE_InvertGamepadY";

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
            Save();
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
