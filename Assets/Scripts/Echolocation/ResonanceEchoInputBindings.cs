using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace EcholocationGame
{
    public enum EchoBindAction
    {
        MoveForward = 0,
        MoveBackward = 1,
        MoveLeft = 2,
        MoveRight = 3,
        Sprint = 4,
        Crouch = 5,
        Jump = 6,
        Throw = 7,
        Interact = 8,
        Clap = 9,
        Pause = 10
    }

    public static class ResonanceEchoInputBindings
    {
        private const string PrefPrefixKb = "RE_Bind_KB_";
        private const string PrefPrefixGp = "RE_Bind_GP_";

        public static readonly EchoBindAction[] AllActions =
        {
            EchoBindAction.MoveForward,
            EchoBindAction.MoveBackward,
            EchoBindAction.MoveLeft,
            EchoBindAction.MoveRight,
            EchoBindAction.Sprint,
            EchoBindAction.Crouch,
            EchoBindAction.Jump,
            EchoBindAction.Throw,
            EchoBindAction.Interact,
            EchoBindAction.Clap,
            EchoBindAction.Pause
        };

        public static bool SupportsGamepadRebind(EchoBindAction action)
        {
            return action != EchoBindAction.MoveForward
                && action != EchoBindAction.MoveBackward
                && action != EchoBindAction.MoveLeft
                && action != EchoBindAction.MoveRight;
        }

        public static string GetActionLabel(EchoBindAction action)
        {
            return action switch
            {
                EchoBindAction.MoveForward => "Maju",
                EchoBindAction.MoveBackward => "Mundur",
                EchoBindAction.MoveLeft => "Geser Kiri",
                EchoBindAction.MoveRight => "Geser Kanan",
                EchoBindAction.Sprint => "Berlari (Sprint)",
                EchoBindAction.Crouch => "Crouch (Sekali Tekan)",
                EchoBindAction.Jump => "Lompat",
                EchoBindAction.Throw => "Lempar Objek",
                EchoBindAction.Interact => "Ambil / Buka Pintu",
                EchoBindAction.Clap => "Tepuk Tangan (Echo)",
                EchoBindAction.Pause => "Pause Menu",
                _ => action.ToString()
            };
        }

        public static string GetDefaultKeyboardKey(EchoBindAction action)
        {
            return action switch
            {
                EchoBindAction.MoveForward => "w",
                EchoBindAction.MoveBackward => "s",
                EchoBindAction.MoveLeft => "a",
                EchoBindAction.MoveRight => "d",
                EchoBindAction.Sprint => "leftShift",
                EchoBindAction.Crouch => "c",
                EchoBindAction.Jump => "space",
                EchoBindAction.Throw => "f",
                EchoBindAction.Interact => "e",
                EchoBindAction.Clap => "q",
                EchoBindAction.Pause => "p",
                _ => string.Empty
            };
        }

        public static string GetDefaultGamepadControl(EchoBindAction action)
        {
            return action switch
            {
                EchoBindAction.Sprint => "leftTrigger",
                EchoBindAction.Crouch => "buttonEast",
                EchoBindAction.Jump => "buttonSouth",
                EchoBindAction.Throw => "buttonWest",
                EchoBindAction.Interact => "buttonNorth",
                EchoBindAction.Clap => "rightStickPress",
                EchoBindAction.Pause => "start",
                _ => string.Empty
            };
        }

        public static string GetKeyboardBinding(EchoBindAction action)
        {
            return PlayerPrefs.GetString(PrefPrefixKb + action, GetDefaultKeyboardKey(action));
        }

        public static string GetGamepadBinding(EchoBindAction action)
        {
            if (!SupportsGamepadRebind(action)) return string.Empty;
            return PlayerPrefs.GetString(PrefPrefixGp + action, GetDefaultGamepadControl(action));
        }

        public static void SetKeyboardBinding(EchoBindAction action, string controlName)
        {
            PlayerPrefs.SetString(PrefPrefixKb + action, controlName ?? string.Empty);
            PlayerPrefs.Save();
        }

        public static void SetGamepadBinding(EchoBindAction action, string controlName)
        {
            if (!SupportsGamepadRebind(action)) return;
            PlayerPrefs.SetString(PrefPrefixGp + action, controlName ?? string.Empty);
            PlayerPrefs.Save();
        }

        public static void ResetAllToDefaults()
        {
            foreach (EchoBindAction action in AllActions)
            {
                PlayerPrefs.DeleteKey(PrefPrefixKb + action);
                PlayerPrefs.DeleteKey(PrefPrefixGp + action);
            }
            PlayerPrefs.Save();
        }

        public static string GetKeyboardDisplayName(EchoBindAction action)
        {
            string raw = GetKeyboardBinding(action);
            return FormatControlDisplayName(raw, false);
        }

        public static string GetGamepadDisplayName(EchoBindAction action)
        {
            if (!SupportsGamepadRebind(action)) return "Analog Kiri";
            string raw = GetGamepadBinding(action);
            return FormatControlDisplayName(raw, true);
        }

        public static string FormatControlDisplayName(string controlName, bool isGamepad)
        {
            if (string.IsNullOrEmpty(controlName)) return "-";

            if (isGamepad)
            {
                return controlName switch
                {
                    "buttonSouth" => "Cross (A)",
                    "buttonEast" => "Bulat (B)",
                    "buttonWest" => "Kotak (X)",
                    "buttonNorth" => "Segitiga (Y)",
                    "leftShoulder" => "L1 / LB",
                    "rightShoulder" => "R1 / RB",
                    "leftTrigger" => "L2 / LT",
                    "rightTrigger" => "R2 / RT",
                    "leftStickPress" => "L3",
                    "rightStickPress" => "R3",
                    "start" => "Start",
                    "select" => "Select / Back",
                    _ => controlName.ToUpperInvariant()
                };
            }

            return controlName switch
            {
                "leftShift" => "L-Shift",
                "rightShift" => "R-Shift",
                "leftCtrl" => "L-Ctrl",
                "rightCtrl" => "R-Ctrl",
                "leftAlt" => "L-Alt",
                "rightAlt" => "R-Alt",
                "space" => "Space",
                "enter" => "Enter",
                "tab" => "Tab",
                "escape" => "Esc",
                "upArrow" => "Panah Atas",
                "downArrow" => "Panah Bawah",
                "leftArrow" => "Panah Kiri",
                "rightArrow" => "Panah Kanan",
                _ => controlName.ToUpperInvariant()
            };
        }

#if ENABLE_INPUT_SYSTEM
        private static string GetSecondaryTwinButton(EchoBindAction action)
        {
            return action switch
            {
                EchoBindAction.Sprint => "button6",
                EchoBindAction.Crouch => "button7",
                EchoBindAction.Jump => "button2",
                EchoBindAction.Throw => "button3",
                EchoBindAction.Interact => "button1",
                EchoBindAction.Clap => "button4",
                EchoBindAction.Pause => "button10",
                _ => null
            };
        }

        private static string GetSecondaryGamepadButton(EchoBindAction action)
        {
            return action switch
            {
                EchoBindAction.Sprint => "leftStickPress",
                EchoBindAction.Throw => "rightTrigger",
                _ => null
            };
        }

        private static bool IsDefaultGamepadBinding(EchoBindAction action, string gpBind)
        {
            return string.Equals(gpBind, GetDefaultGamepadControl(action), StringComparison.OrdinalIgnoreCase);
        }

        private static KeyControl ResolveKeyControl(Keyboard kb, string name)
        {
            if (kb == null || string.IsNullOrEmpty(name)) return null;
            KeyControl direct = kb.TryGetChildControl<KeyControl>(name);
            if (direct != null) return direct;

            for (int i = 0; i < kb.allKeys.Count; i++)
            {
                KeyControl kc = kb.allKeys[i];
                if (kc != null && string.Equals(kc.name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return kc;
                }
            }
            return null;
        }

        private static ButtonControl ResolveGamepadButton(Gamepad gp, string name)
        {
            if (gp == null || string.IsNullOrEmpty(name)) return null;
            if (string.Equals(name, "dpadUp", StringComparison.OrdinalIgnoreCase)) return gp.dpad.up;
            if (string.Equals(name, "dpadDown", StringComparison.OrdinalIgnoreCase)) return gp.dpad.down;
            if (string.Equals(name, "dpadLeft", StringComparison.OrdinalIgnoreCase)) return gp.dpad.left;
            if (string.Equals(name, "dpadRight", StringComparison.OrdinalIgnoreCase)) return gp.dpad.right;
            return gp.TryGetChildControl<ButtonControl>(name);
        }

        private static ButtonControl ResolveJoystickButton(Joystick js, string name)
        {
            if (js == null || string.IsNullOrEmpty(name)) return null;
            return js.TryGetChildControl<ButtonControl>(name);
        }

        public static bool IsActionPressed(EchoBindAction action)
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                KeyControl primary = ResolveKeyControl(kb, GetKeyboardBinding(action));
                if (primary != null && primary.isPressed) return true;
            }

            if (SupportsGamepadRebind(action))
            {
                string gpBind = GetGamepadBinding(action);
                var gp = Gamepad.current;
                if (gp != null)
                {
                    ButtonControl btn = ResolveGamepadButton(gp, gpBind);
                    if (btn != null && btn.isPressed) return true;

                    if (IsDefaultGamepadBinding(action, gpBind))
                    {
                        string secGp = GetSecondaryGamepadButton(action);
                        ButtonControl secBtn = ResolveGamepadButton(gp, secGp);
                        if (secBtn != null && secBtn.isPressed) return true;
                    }
                }

                var js = Joystick.current;
                if (js != null)
                {
                    ButtonControl customJs = ResolveJoystickButton(js, gpBind);
                    if (customJs != null && customJs.isPressed) return true;

                    if (IsDefaultGamepadBinding(action, gpBind))
                    {
                        string twinBtn = GetSecondaryTwinButton(action);
                        ButtonControl twinCtrl = ResolveJoystickButton(js, twinBtn);
                        if (twinCtrl != null && twinCtrl.isPressed) return true;
                    }
                }
            }

            return false;
        }

        public static bool WasActionPressedThisFrame(EchoBindAction action)
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                KeyControl primary = ResolveKeyControl(kb, GetKeyboardBinding(action));
                if (primary != null && primary.wasPressedThisFrame) return true;
            }

            if (SupportsGamepadRebind(action))
            {
                string gpBind = GetGamepadBinding(action);
                var gp = Gamepad.current;
                if (gp != null)
                {
                    ButtonControl btn = ResolveGamepadButton(gp, gpBind);
                    if (btn != null && btn.wasPressedThisFrame) return true;

                    if (IsDefaultGamepadBinding(action, gpBind))
                    {
                        string secGp = GetSecondaryGamepadButton(action);
                        ButtonControl secBtn = ResolveGamepadButton(gp, secGp);
                        if (secBtn != null && secBtn.wasPressedThisFrame) return true;
                    }
                }

                var js = Joystick.current;
                if (js != null)
                {
                    ButtonControl customJs = ResolveJoystickButton(js, gpBind);
                    if (customJs != null && customJs.wasPressedThisFrame) return true;

                    if (IsDefaultGamepadBinding(action, gpBind))
                    {
                        string twinBtn = GetSecondaryTwinButton(action);
                        ButtonControl twinCtrl = ResolveJoystickButton(js, twinBtn);
                        if (twinCtrl != null && twinCtrl.wasPressedThisFrame) return true;
                    }
                }
            }

            return false;
        }

        public static bool WasActionReleasedThisFrame(EchoBindAction action)
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                KeyControl primary = ResolveKeyControl(kb, GetKeyboardBinding(action));
                if (primary != null && primary.wasReleasedThisFrame) return true;
            }

            if (SupportsGamepadRebind(action))
            {
                string gpBind = GetGamepadBinding(action);
                var gp = Gamepad.current;
                if (gp != null)
                {
                    ButtonControl btn = ResolveGamepadButton(gp, gpBind);
                    if (btn != null && btn.wasReleasedThisFrame) return true;

                    if (IsDefaultGamepadBinding(action, gpBind))
                    {
                        string secGp = GetSecondaryGamepadButton(action);
                        ButtonControl secBtn = ResolveGamepadButton(gp, secGp);
                        if (secBtn != null && secBtn.wasReleasedThisFrame) return true;
                    }
                }

                var js = Joystick.current;
                if (js != null)
                {
                    ButtonControl customJs = ResolveJoystickButton(js, gpBind);
                    if (customJs != null && customJs.wasReleasedThisFrame) return true;

                    if (IsDefaultGamepadBinding(action, gpBind))
                    {
                        string twinBtn = GetSecondaryTwinButton(action);
                        ButtonControl twinCtrl = ResolveJoystickButton(js, twinBtn);
                        if (twinCtrl != null && twinCtrl.wasReleasedThisFrame) return true;
                    }
                }
            }

            return false;
        }

        public static bool TryCaptureKeyboardPress(out string capturedKeyName)
        {
            capturedKeyName = null;
            var kb = Keyboard.current;
            if (kb == null) return false;

            for (int i = 0; i < kb.allKeys.Count; i++)
            {
                KeyControl k = kb.allKeys[i];
                if (k == null || !k.wasPressedThisFrame) continue;
                if (k == kb.escapeKey) continue; // Esc dipakai untuk batal
                capturedKeyName = k.name;
                return true;
            }
            return false;
        }

        public static bool TryCaptureGamepadPress(out string capturedControlName)
        {
            capturedControlName = null;

            var gp = Gamepad.current;
            if (gp != null)
            {
                foreach (InputControl ctrl in gp.allControls)
                {
                    if (ctrl is ButtonControl btn && btn.wasPressedThisFrame)
                    {
                        if (btn == gp.dpad.up) { capturedControlName = "dpadUp"; return true; }
                        if (btn == gp.dpad.down) { capturedControlName = "dpadDown"; return true; }
                        if (btn == gp.dpad.left) { capturedControlName = "dpadLeft"; return true; }
                        if (btn == gp.dpad.right) { capturedControlName = "dpadRight"; return true; }
                        capturedControlName = btn.name;
                        return true;
                    }
                }
            }

            var js = Joystick.current;
            if (js != null)
            {
                foreach (InputControl ctrl in js.allControls)
                {
                    if (ctrl is ButtonControl btn && btn.wasPressedThisFrame)
                    {
                        capturedControlName = btn.name;
                        return true;
                    }
                }
            }

            return false;
        }
#endif
    }
}
