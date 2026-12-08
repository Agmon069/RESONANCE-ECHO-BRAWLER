using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace EcholocationGame
{
    [RequireComponent(typeof(CharacterController))]
    public class EcholocationPlayerController : MonoBehaviour
#if ENABLE_INPUT_SYSTEM
        , InputSystem_Actions.IPlayerActions
#endif
    {
        public enum ThrowableShape
        {
            BalokKecil = 0,
            BolaKecil = 1,
            SegitigaKecil = 2
        }

        [Header("Resonance Echo - Input System Connection")]
        [Tooltip("Terhubung otomatis dengan script Rightjoystick.cs dan InputSystem_Actions.cs")]
        public Rightjoystick rightJoystick;

        [Header("Movement Settings")]
        public float crouchSpeed = 2.4f;
        public float walkSpeed = 4.5f;
        public float sprintSpeed = 7.8f;
        public float jumpHeight = 1.45f;
        public float gravity = -19.6f;

        [Header("Crouch Settings (Merunduk / Senyap)")]
        public float standingHeight = 1.8f;
        public float crouchHeight = 1.05f;
        public float standingCameraY = 0.72f;
        public float crouchCameraY = 0.0f;
        public float crouchTransitionSpeed = 10f;

        [Header("Camera Look Settings (Mouse & Gamepad)")]
        public Transform playerCamera;
        public float mouseSensitivity = 0.16f;
        [Tooltip("Kecepatan putar kamera saat menggunakan Analog Kanan Gamepad / Twin USB Joystick (derajat/detik)")]
        public float gamepadLookSensitivity = 130f;
        public float gamepadDeadzone = 0.15f;
        public bool invertGamepadY = false;
        public float maxLookPitch = 85f;

        [Header("Footstep Echolocation Settings")]
        public float crouchStepDistance = 1.45f;
        public float walkStepDistance = 1.75f;
        public float sprintStepDistance = 2.0f;

        [Header("Throw Object Settings & Inventory (Terbatas di Awal = 5)")]
        public ThrowableShape currentThrowShape = ThrowableShape.BalokKecil;
        public int startingBalokCount = 2;
        public int startingBolaCount = 2;
        public int startingSegitigaCount = 1;
        public float pickupRange = 2.8f;
        [Tooltip("Ukuran objek yang dilempar (lebih kecil dari objek di map yang berukuran 1.5 - 4.0)")]
        public float thrownObjectScale = 0.24f;
        public float minThrowForce = 12f;
        public float maxThrowForce = 24f;
        public float maxChargeTime = 0.85f;
        public float throwCooldown = 0.22f;

        private CharacterController _controller;
        private Vector3 _velocity;
        private float _cameraPitch;
        private float _stepCycleDistance;
        private float _idleTime = 1f;

        // Jump & landing state (echolocation lompat hanya muncul saat menyentuh tanah)
        private bool _wasGrounded = true;
        private float _airborneTimer = 0f;
        private float _maxDownwardSpeedInAir = 0f;

        // Crouch & gait state
        private bool _isCrouchToggled;
        private bool _isCrouching;
        private bool _isSprinting;
        private bool _actionCrouchToggleQueued;
        private float _lastCrouchToggleTime = -10f;

        // Throw state
        private bool _isChargingThrow;
        private float _chargeStartTime;
        private float _lastThrowTime = -10f;
        private PhysicsMaterial _throwablePhysicsMat;

        // Viewmodel (bottom-right hand & held object)
        private Transform _handViewModelRoot;
        private Transform _heldPreviewObject;
        private Vector3 _handBaseLocalPos = new Vector3(0.35f, -0.27f, 0.56f);
        private float _throwAnimTimer;

        // UI & Indicator Bar smoothing
        private float _displayedIndicatorValue = 0f;

        // Quick Access Inventory (Slot 0: Balok, 1: Bola, 2: Segitiga, 3: Kunci Kuning)
        private readonly int[] _itemCounts = new int[4];
        private int _selectedQuickSlot = 0;
        private int _previousQuickSlot = 0;
        private float _quickSlotSlideProgress = 1f;
        private Texture2D _quickCircleBgTex;
        private Texture2D _quickCircleRingTex;
        private Texture2D[] _itemIconTextures;
        private EchoPickupItem _hoveredPickup;
        private EcholocationExitDoor _nearbyDoor;
        private Color _crosshairDotColor = Color.white;
        private bool _hasCrosshairTarget;
        private Texture2D _crosshairDotTex;
        private string _toastMessage = string.Empty;
        private float _toastExpireTime = -10f;

        // Victory overlay selection state (Controller / Keyboard / Mouse)
        private int _victorySelectedIndex = 0;
        private float _victoryNavCooldown = 0f;
        private bool _wasGoalReached = false;
        private float _victoryShownTime = -10f;
        private Vector2 _lastVictoryMousePos = new Vector2(-9999f, -9999f);

        public bool HasKey => _itemCounts[(int)EchoItemType.Kunci] > 0;

        public void ConsumeKey()
        {
            _itemCounts[(int)EchoItemType.Kunci] = 0;
            RebuildHeldPreviewObject();
        }

#if ENABLE_INPUT_SYSTEM
        private InputSystem_Actions _inputActions;
#endif
        // State dari InputSystem_Actions & Rightjoystick
        private Vector2 _actionMoveInput;
        private Vector2 _actionLookInput;
        private bool _actionLookIsMouse;
        private Vector2 _rightJoystickInput;
        private bool _actionSprintHeld;
        private bool _actionJumpQueued;
        private bool _actionThrowPressedThisFrame;
        private bool _actionThrowHeld;
        private bool _actionThrowReleasedThisFrame;
        private bool _actionInteractQueued;
        private bool _actionPingQueued;
        private float _lastShapeSwitchTime = -10f;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();

            // Safety defaults jika komponen diserialisasi sebelum field baru ditambahkan
            if (crouchSpeed <= 0.05f) crouchSpeed = 2.4f;
            if (walkSpeed <= 0.05f) walkSpeed = 4.5f;
            if (sprintSpeed <= 0.05f) sprintSpeed = 7.8f;
            if (standingHeight <= 0.1f) standingHeight = 1.8f;
            if (crouchHeight <= 0.1f) crouchHeight = 1.05f;
            if (crouchTransitionSpeed <= 0.1f) crouchTransitionSpeed = 10f;
            if (crouchStepDistance <= 0.05f) crouchStepDistance = 1.45f;
            if (gamepadLookSensitivity <= 0.1f) gamepadLookSensitivity = 130f;
            if (gamepadDeadzone <= 0.01f) gamepadDeadzone = 0.15f;
            if (pickupRange <= 0.5f) pickupRange = 2.8f;
            if (startingBalokCount + startingBolaCount + startingSegitigaCount <= 0)
            {
                startingBalokCount = 2;
                startingBolaCount = 2;
                startingSegitigaCount = 1;
            }

            // Inisialisasi barang lempar terbatas di awal (default total = 5)
            _itemCounts[(int)EchoItemType.BalokKecil] = startingBalokCount;
            _itemCounts[(int)EchoItemType.BolaKecil] = startingBolaCount;
            _itemCounts[(int)EchoItemType.SegitigaKecil] = startingSegitigaCount;
            _itemCounts[(int)EchoItemType.Kunci] = 0;
            _selectedQuickSlot = 0;

            if (playerCamera == null)
            {
                Camera cam = GetComponentInChildren<Camera>();
                if (cam == null && Camera.main != null)
                {
                    cam = Camera.main;
                    cam.transform.SetParent(transform, false);
                    cam.transform.localPosition = new Vector3(0f, 0.72f, 0f);
                    cam.transform.localRotation = Quaternion.identity;
                }
                if (cam != null)
                {
                    playerCamera = cam.transform;
                }
            }

            // Hubungkan dengan script Rightjoystick.cs dari package dosen
            if (rightJoystick == null)
            {
                rightJoystick = GetComponent<Rightjoystick>();
                if (rightJoystick == null)
                {
                    rightJoystick = gameObject.AddComponent<Rightjoystick>();
                }
            }
            rightJoystick.echoPlayer = this;
            rightJoystick.deadzone = gamepadDeadzone;

#if ENABLE_INPUT_SYSTEM
            // Hubungkan dengan script InputSystem_Actions.cs dari package dosen
            _inputActions = new InputSystem_Actions();
            _inputActions.Player.AddCallbacks(this);
#endif

            // Pantulan tinggi agar objek yang dilempar bisa memantul berkali-kali dan echolocationnya makin mengecil
            _throwablePhysicsMat = new PhysicsMaterial("ThrowableBounce")
            {
                bounciness = 0.74f,
                dynamicFriction = 0.25f,
                staticFriction = 0.25f,
                bounceCombine = PhysicsMaterialCombine.Maximum,
                frictionCombine = PhysicsMaterialCombine.Minimum
            };

            BuildHandViewModel();
        }

        private void OnEnable()
        {
#if ENABLE_INPUT_SYSTEM
            _inputActions?.Player.Enable();
#endif
        }

        private void OnDisable()
        {
#if ENABLE_INPUT_SYSTEM
            _inputActions?.Player.Disable();
#endif
        }

        private void OnDestroy()
        {
            if (_crosshairDotTex != null)
            {
                Destroy(_crosshairDotTex);
                _crosshairDotTex = null;
            }
            if (_quickCircleBgTex != null)
            {
                Destroy(_quickCircleBgTex);
                _quickCircleBgTex = null;
            }
            if (_quickCircleRingTex != null)
            {
                Destroy(_quickCircleRingTex);
                _quickCircleRingTex = null;
            }
            if (_itemIconTextures != null)
            {
                for (int i = 0; i < _itemIconTextures.Length; i++)
                {
                    if (_itemIconTextures[i] != null)
                    {
                        Destroy(_itemIconTextures[i]);
                        _itemIconTextures[i] = null;
                    }
                }
            }
#if ENABLE_INPUT_SYSTEM
            if (_inputActions != null)
            {
                _inputActions.Player.RemoveCallbacks(this);
                _inputActions.Dispose();
                _inputActions = null;
            }
#endif
        }

        private void Start()
        {
            LockCursor(true);
            SnapToGroundAtSpawn();
            ResonanceEchoSettings.ApplyToActiveScene();

            // Pancarkan 1 langkah awal kecil saat mulai
            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.EmitFootstepPulse(GetFootPosition(), false);
            }
        }

        private void SnapToGroundAtSpawn()
        {
            if (_controller == null) return;
            _controller.Move(Vector3.down * 0.35f);
            ResetGroundingState();
        }

        public void ResetGroundingState()
        {
            _velocity = new Vector3(0f, -2f, 0f);
            _wasGrounded = true;
            _airborneTimer = 0f;
            _maxDownwardSpeedInAir = 0f;
            _stepCycleDistance = 0f;
        }

        private void Update()
        {
            bool goalReached = EcholocationExitDoor.Instance != null && EcholocationExitDoor.Instance.isGoalReached;
            if (!goalReached)
            {
                _wasGoalReached = false;
            }
            else if (!ResonanceEchoMenuUI.IsGamePaused)
            {
                if (!_wasGoalReached)
                {
                    _wasGoalReached = true;
                    _victorySelectedIndex = 0;
                    _victoryNavCooldown = 0.25f;
                    _victoryShownTime = Time.unscaledTime;
                }
                HandleVictoryOverlayInput();
            }

            if (ResonanceEchoMenuUI.IsGamePaused || goalReached)
            {
                _actionJumpQueued = false;
                _actionCrouchToggleQueued = false;
                _actionThrowPressedThisFrame = false;
                _actionThrowHeld = false;
                _actionThrowReleasedThisFrame = false;
                _actionInteractQueued = false;
                _actionPingQueued = false;
                _isChargingThrow = false;
                return;
            }

            HandleCursorAndHudInput();
            HandleCameraLook();
            HandleMovementAndFootsteps();
            UpdateNearbyInteractables();
            HandleThrowAndPingInput();
            UpdateHandViewModelAnimation();

            if (EcholocationManager.Instance != null)
            {
                _displayedIndicatorValue = Mathf.Lerp(
                    _displayedIndicatorValue,
                    EcholocationManager.Instance.indicatorValue,
                    Time.deltaTime * 18f);
            }

            // Reset one-frame action flags
            _actionJumpQueued = false;
            _actionCrouchToggleQueued = false;
            _actionThrowPressedThisFrame = false;
            _actionThrowReleasedThisFrame = false;
            _actionInteractQueued = false;
            _actionPingQueued = false;
        }

        /// <summary>
        /// Dipanggil oleh Rightjoystick.cs setiap frame untuk mengirimkan input analog kanan (Z & ZR / RightStick).
        /// </summary>
        public void SetRightJoystickInput(Vector2 lookVector)
        {
            _rightJoystickInput = lookVector;
        }

        #region InputSystem_Actions.IPlayerActions & PlayerInput Callbacks

#if ENABLE_INPUT_SYSTEM
        public void OnMove(InputAction.CallbackContext context)
        {
            if (context.control?.device is Keyboard) return;
            _actionMoveInput = context.canceled ? Vector2.zero : context.ReadValue<Vector2>();
        }

        public void OnLook(InputAction.CallbackContext context)
        {
            if (context.canceled)
            {
                _actionLookInput = Vector2.zero;
                return;
            }

            _actionLookInput = context.ReadValue<Vector2>();
            _actionLookIsMouse = context.control?.device is Pointer;
        }

        public void OnAttack(InputAction.CallbackContext context)
        {
            if (context.control?.device is Keyboard || context.control?.device is Gamepad || context.control?.device is Joystick) return;
            if (context.started)
            {
                _actionThrowPressedThisFrame = true;
                _actionThrowHeld = true;
            }
            else if (context.performed && !_actionThrowHeld)
            {
                _actionThrowPressedThisFrame = true;
                _actionThrowHeld = true;
            }
            else if (context.canceled)
            {
                _actionThrowHeld = false;
                _actionThrowReleasedThisFrame = true;
            }
        }

        public void OnInteract(InputAction.CallbackContext context)
        {
            if (context.control?.device is Keyboard || context.control?.device is Gamepad || context.control?.device is Joystick) return;
            if (context.performed)
            {
                _actionInteractQueued = true;
            }
        }

        public void OnCrouch(InputAction.CallbackContext context)
        {
            if (context.control?.device is Keyboard || context.control?.device is Gamepad || context.control?.device is Joystick) return;
            if (context.performed)
            {
                _actionCrouchToggleQueued = true;
            }
        }

        public void OnJump(InputAction.CallbackContext context)
        {
            if (context.control?.device is Keyboard || context.control?.device is Gamepad || context.control?.device is Joystick) return;
            if (context.started || context.performed)
            {
                _actionJumpQueued = true;
            }
        }

        public void OnPrevious(InputAction.CallbackContext context)
        {
            if (context.performed && Time.time - _lastShapeSwitchTime > 0.15f)
            {
                _lastShapeSwitchTime = Time.time;
                CycleThrowableShape(-1);
            }
        }

        public void OnNext(InputAction.CallbackContext context)
        {
            if (context.performed && Time.time - _lastShapeSwitchTime > 0.15f)
            {
                _lastShapeSwitchTime = Time.time;
                CycleThrowableShape(1);
            }
        }

        public void OnSprint(InputAction.CallbackContext context)
        {
            if (context.control?.device is Keyboard || context.control?.device is Gamepad || context.control?.device is Joystick) return;
            _actionSprintHeld = !context.canceled && context.ReadValueAsButton();
        }

        // Alias callback agar juga kompatibel jika dihubungkan lewat komponen PlayerInput seperti di PlayerMovement.cs / Rightjoystick.cs
        public void OnAksi(InputAction.CallbackContext context) => OnJump(context);
        public void OnTembak(InputAction.CallbackContext context) => OnAttack(context);

        public void OnZAxis(InputAction.CallbackContext context)
        {
            if (rightJoystick != null) rightJoystick.OnZAxis(context);
        }

        public void OnZRAxis(InputAction.CallbackContext context)
        {
            if (rightJoystick != null) rightJoystick.OnZRAxis(context);
        }

        public void OnZrAxis(InputAction.CallbackContext context)
        {
            if (rightJoystick != null) rightJoystick.OnZRAxis(context);
        }
#endif

        #endregion

        private void CycleThrowableShape(int direction)
        {
            int slotCount = ResonanceEchoSettings.LevelRequiresKey ? 4 : 3;
            int step = direction > 0 ? 1 : (slotCount - 1);
            int next = (_selectedQuickSlot + step) % slotCount;
            SelectQuickSlot(next);
        }

        private void SelectQuickSlot(int slotIndex)
        {
            int maxSlot = ResonanceEchoSettings.LevelRequiresKey ? 3 : 2;
            slotIndex = Mathf.Clamp(slotIndex, 0, maxSlot);
            if (_selectedQuickSlot == slotIndex) return;
            _previousQuickSlot = _selectedQuickSlot;
            _selectedQuickSlot = slotIndex;
            _quickSlotSlideProgress = 0f;
            if (slotIndex < 3)
            {
                currentThrowShape = (ThrowableShape)slotIndex;
            }
            RebuildHeldPreviewObject();
        }

        private void HandleCursorAndHudInput()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) SelectQuickSlot(0);
                if (kb.digit2Key.wasPressedThisFrame) SelectQuickSlot(1);
                if (kb.digit3Key.wasPressedThisFrame) SelectQuickSlot(2);
                if (kb.digit4Key.wasPressedThisFrame && ResonanceEchoSettings.LevelRequiresKey) SelectQuickSlot(3);
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.1f && Time.time - _lastShapeSwitchTime > 0.12f)
                {
                    _lastShapeSwitchTime = Time.time;
                    CycleThrowableShape(scroll > 0 ? 1 : -1);
                }
            }

            var gp = Gamepad.current;
            if (gp != null && Time.time - _lastShapeSwitchTime > 0.15f)
            {
                if (gp.dpad.left.wasPressedThisFrame || gp.leftShoulder.wasPressedThisFrame)
                {
                    _lastShapeSwitchTime = Time.time;
                    CycleThrowableShape(-1);
                }
                else if (gp.dpad.right.wasPressedThisFrame || gp.rightShoulder.wasPressedThisFrame)
                {
                    _lastShapeSwitchTime = Time.time;
                    CycleThrowableShape(1);
                }
            }
#endif
        }

        private void HandleCameraLook()
        {
            if (playerCamera == null) return;

            float yaw = 0f;
            float pitch = 0f;

#if ENABLE_INPUT_SYSTEM
            // 1. Input Mouse (ketika kursor terkunci)
            if (Cursor.lockState == CursorLockMode.Locked && Mouse.current != null)
            {
                Vector2 mouseDelta = Mouse.current.delta.ReadValue();
                yaw += mouseDelta.x * mouseSensitivity;
                pitch += mouseDelta.y * mouseSensitivity;
            }

            // 2. Input Analog Kanan dari Rightjoystick.cs (Twin USB Gamepad Z/ZR & Gamepad RightStick)
            //    serta OnLook dari InputSystem_Actions.cs
            Vector2 stickLook = _rightJoystickInput;
            if (rightJoystick != null)
            {
                Vector2 rj = rightJoystick.GetRightStickLook(gamepadDeadzone);
                if (rj.sqrMagnitude > stickLook.sqrMagnitude)
                {
                    stickLook = rj;
                }
            }

            if (!_actionLookIsMouse && _actionLookInput.magnitude >= gamepadDeadzone)
            {
                if (_actionLookInput.sqrMagnitude > stickLook.sqrMagnitude)
                {
                    stickLook = _actionLookInput;
                }
            }

            if (stickLook.sqrMagnitude > 0.0001f)
            {
                float ySign = invertGamepadY ? -1f : 1f;
                yaw += stickLook.x * gamepadLookSensitivity * Time.deltaTime;
                pitch += (stickLook.y * ySign) * gamepadLookSensitivity * Time.deltaTime;
            }
#endif

            _cameraPitch = Mathf.Clamp(_cameraPitch - pitch, -maxLookPitch, maxLookPitch);
            playerCamera.localRotation = Quaternion.Euler(_cameraPitch, 0f, 0f);
            transform.Rotate(Vector3.up * yaw);
        }

        private void HandleMovementAndFootsteps()
        {
            bool isGrounded = _controller.isGrounded;

            if (!isGrounded)
            {
                _airborneTimer += Time.deltaTime;
                if (_velocity.y < 0f)
                {
                    _maxDownwardSpeedInAir = Mathf.Max(_maxDownwardSpeedInAir, -_velocity.y);
                }
            }

            // Saat lompat: echolocation BARU muncul ketika player kembali menyentuh tanah (mendarat)
            if (isGrounded && !_wasGrounded && _airborneTimer > 0.22f && _maxDownwardSpeedInAir > 3.8f)
            {
                if (EcholocationManager.Instance != null)
                {
                    EcholocationManager.Instance.EmitJumpLandingPulse(GetFootPosition(), Mathf.Max(4.5f, _maxDownwardSpeedInAir));
                }
                _airborneTimer = 0f;
                _maxDownwardSpeedInAir = 0f;
                _stepCycleDistance = 0f;
            }
            else if (isGrounded)
            {
                _airborneTimer = 0f;
                _maxDownwardSpeedInAir = 0f;
            }
            _wasGrounded = isGrounded;

            if (isGrounded && _velocity.y < 0f)
            {
                _velocity.y = -2f;
            }

            // Ambil input gerak & aksi dari ResonanceEchoInputBindings (mendukung rebind Keyboard & Controller)
            Vector2 moveInput = _actionMoveInput;
            bool sprintInput = _actionSprintHeld;
            bool jumpPressed = _actionJumpQueued;
            bool crouchTogglePressed = _actionCrouchToggleQueued;

#if ENABLE_INPUT_SYSTEM
            Vector2 reboundKbMove = Vector2.zero;
            if (ResonanceEchoInputBindings.IsActionPressed(EchoBindAction.MoveForward)) reboundKbMove.y += 1f;
            if (ResonanceEchoInputBindings.IsActionPressed(EchoBindAction.MoveBackward)) reboundKbMove.y -= 1f;
            if (ResonanceEchoInputBindings.IsActionPressed(EchoBindAction.MoveRight)) reboundKbMove.x += 1f;
            if (ResonanceEchoInputBindings.IsActionPressed(EchoBindAction.MoveLeft)) reboundKbMove.x -= 1f;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.upArrowKey.isPressed) reboundKbMove.y += 1f;
                if (kb.downArrowKey.isPressed) reboundKbMove.y -= 1f;
                if (kb.rightArrowKey.isPressed) reboundKbMove.x += 1f;
                if (kb.leftArrowKey.isPressed) reboundKbMove.x -= 1f;
                if (string.Equals(ResonanceEchoInputBindings.GetKeyboardBinding(EchoBindAction.Crouch), "c", System.StringComparison.OrdinalIgnoreCase))
                {
                    crouchTogglePressed |= kb.leftCtrlKey.wasPressedThisFrame;
                }
            }
            if (reboundKbMove.sqrMagnitude > moveInput.sqrMagnitude) moveInput = reboundKbMove;

            sprintInput |= ResonanceEchoInputBindings.IsActionPressed(EchoBindAction.Sprint);
            jumpPressed |= ResonanceEchoInputBindings.WasActionPressedThisFrame(EchoBindAction.Jump);
            crouchTogglePressed |= ResonanceEchoInputBindings.WasActionPressedThisFrame(EchoBindAction.Crouch);

            var gp = Gamepad.current;
            if (gp != null)
            {
                Vector2 gpMove = gp.leftStick.ReadValue();
                if (gpMove.magnitude >= gamepadDeadzone && gpMove.sqrMagnitude > moveInput.sqrMagnitude)
                {
                    moveInput = gpMove;
                }
            }

            var js = Joystick.current;
            if (js != null)
            {
                Vector2 jsMove = js.stick.ReadValue();
                if (jsMove.magnitude >= gamepadDeadzone && jsMove.sqrMagnitude > moveInput.sqrMagnitude)
                {
                    moveInput = jsMove;
                }
            }
#endif

            if (crouchTogglePressed && Time.unscaledTime - _lastCrouchToggleTime > 0.08f)
            {
                _lastCrouchToggleTime = Time.unscaledTime;
                if (_isCrouchToggled)
                {
                    if (CanStandUp()) _isCrouchToggled = false;
                }
                else
                {
                    _isCrouchToggled = true;
                }
            }

            if (sprintInput && _isCrouchToggled && CanStandUp())
            {
                _isCrouchToggled = false;
            }

            if (jumpPressed && _isCrouchToggled && CanStandUp())
            {
                _isCrouchToggled = false;
            }

            bool wantsCrouch = _isCrouchToggled;
            if (!wantsCrouch && _isCrouching && !CanStandUp())
            {
                wantsCrouch = true;
            }

            _isCrouching = wantsCrouch;
            _isSprinting = !_isCrouching && sprintInput;

            UpdateCrouchBodyAndCamera(Time.deltaTime);

            if (moveInput.magnitude < gamepadDeadzone)
            {
                moveInput = Vector2.zero;
            }
            else if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            float targetSpeed = _isCrouching ? crouchSpeed : (_isSprinting ? sprintSpeed : walkSpeed);
            Vector3 moveWorld = (transform.right * moveInput.x + transform.forward * moveInput.y) * targetSpeed;

            // Saat mulai melompat (lepas landas), TIDAK memancarkan echolocation (baru muncul saat menyentuh tanah)
            if (jumpPressed && isGrounded && !_isCrouching)
            {
                _velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _airborneTimer = 0.01f;
                _maxDownwardSpeedInAir = 0f;
            }

            _velocity.y += gravity * Time.deltaTime;

            Vector3 beforePos = transform.position;
            _controller.Move((moveWorld + _velocity) * Time.deltaTime);
            Vector3 afterPos = transform.position;

            Vector2 horizDelta = new Vector2(afterPos.x - beforePos.x, afterPos.z - beforePos.z);
            float stepDelta = horizDelta.magnitude;

            if (_controller.isGrounded && moveInput.sqrMagnitude > 0.01f && stepDelta > 0.0005f)
            {
                if (_idleTime > 0.45f)
                {
                    _stepCycleDistance = 0f;
                    if (EcholocationManager.Instance != null)
                    {
                        EcholocationManager.Instance.EmitFootstepPulse(GetFootPosition(), _isSprinting, _isCrouching);
                    }
                }
                else
                {
                    _stepCycleDistance += stepDelta;
                    float threshold = _isCrouching
                        ? crouchStepDistance
                        : (_isSprinting ? sprintStepDistance : walkStepDistance);

                    if (_stepCycleDistance >= threshold)
                    {
                        _stepCycleDistance -= threshold;
                        if (EcholocationManager.Instance != null)
                        {
                            EcholocationManager.Instance.EmitFootstepPulse(GetFootPosition(), _isSprinting, _isCrouching);
                        }
                    }
                }
                _idleTime = 0f;
            }
            else
            {
                _idleTime += Time.deltaTime;
            }
        }

        private void UpdateNearbyInteractables()
        {
            _hoveredPickup = null;
            _nearbyDoor = null;
            _crosshairDotColor = Color.white;
            _hasCrosshairTarget = false;

            if (playerCamera == null) return;

            float bestScore = float.MaxValue;
            Vector3 camPos = playerCamera.position;
            Vector3 camFwd = playerCamera.forward;

            for (int i = EchoPickupItem.ActivePickups.Count - 1; i >= 0; i--)
            {
                EchoPickupItem item = EchoPickupItem.ActivePickups[i];
                if (item == null || !item.IsReadyToPickup) continue;

                Vector3 toItem = item.transform.position - transform.position;
                float dist = toItem.magnitude;
                if (dist > pickupRange) continue;

                // Prioritaskan barang yang dilihat kamera & paling dekat
                Vector3 dirFromCam = (item.transform.position - camPos).normalized;
                float aimPenalty = (1f - Vector3.Dot(camFwd, dirFromCam)) * 1.4f;
                float score = dist + aimPenalty;
                if (score < bestScore)
                {
                    bestScore = score;
                    _hoveredPickup = item;
                }
            }

            if (EcholocationExitDoor.Instance != null && !EcholocationExitDoor.Instance.isUnlocked)
            {
                float distToDoor = Vector3.Distance(transform.position, EcholocationExitDoor.Instance.transform.position);
                if (distToDoor <= EcholocationExitDoor.Instance.interactDistance)
                {
                    _nearbyDoor = EcholocationExitDoor.Instance;
                }
            }

            // Crosshair titik indikator: berubah warna saat kursor mendekati/mengarah ke barang lempar, kunci kuning, atau pintu hijau
            RaycastHit[] hits = Physics.SphereCastAll(camPos, 0.25f, camFwd, 4.2f, ~0, QueryTriggerInteraction.Collide);
            if (hits != null && hits.Length > 0)
            {
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider hitCol = hits[i].collider;
                    if (hitCol == null || hitCol.transform.IsChildOf(transform)) continue;

                    EchoPickupItem hitItem = hitCol.GetComponentInParent<EchoPickupItem>();
                    if (hitItem != null && hitItem.IsReadyToPickup)
                    {
                        _hasCrosshairTarget = true;
                        _crosshairDotColor = GetCrosshairColorForItem(hitItem.itemType);
                        break;
                    }

                    EcholocationExitDoor hitDoor = hitCol.GetComponentInParent<EcholocationExitDoor>();
                    if (hitDoor != null && !hitDoor.isUnlocked)
                    {
                        _hasCrosshairTarget = true;
                        _crosshairDotColor = new Color(0.18f, 1.0f, 0.35f, 1f);
                        break;
                    }

                    if (!hitCol.isTrigger)
                    {
                        break;
                    }
                }
            }

            if (!_hasCrosshairTarget)
            {
                if (_hoveredPickup != null && _hoveredPickup.IsReadyToPickup)
                {
                    Vector3 toCamItem = (_hoveredPickup.transform.position - camPos).normalized;
                    if (Vector3.Dot(camFwd, toCamItem) >= 0.80f && HasClearLineOfSight(camPos, _hoveredPickup.transform.position, _hoveredPickup.transform))
                    {
                        _hasCrosshairTarget = true;
                        _crosshairDotColor = GetCrosshairColorForItem(_hoveredPickup.itemType);
                    }
                }
                else if (_nearbyDoor != null && !_nearbyDoor.isUnlocked)
                {
                    Vector3 doorCenter = _nearbyDoor.transform.position + Vector3.up * 1.4f;
                    Vector3 toCamDoor = (doorCenter - camPos).normalized;
                    if (Vector3.Dot(camFwd, toCamDoor) >= 0.72f && HasClearLineOfSight(camPos, doorCenter, _nearbyDoor.transform))
                    {
                        _hasCrosshairTarget = true;
                        _crosshairDotColor = new Color(0.18f, 1.0f, 0.35f, 1f);
                    }
                }
            }
        }

        private static Color GetCrosshairColorForItem(EchoItemType itemType)
        {
            return itemType == EchoItemType.Kunci
                ? new Color(1.0f, 0.90f, 0.12f, 1f)
                : new Color(0.35f, 0.92f, 1.0f, 1f);
        }

        private bool HasClearLineOfSight(Vector3 fromPos, Vector3 targetPos, Transform targetRoot)
        {
            if (Physics.Linecast(fromPos, targetPos, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.transform.IsChildOf(targetRoot) || hit.transform.IsChildOf(transform);
            }
            return true;
        }

        private Texture2D GetCrosshairDotTexture()
        {
            if (_crosshairDotTex != null) return _crosshairDotTex;

            const int size = 64;
            _crosshairDotTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float center = (size - 1) * 0.5f;
            float outerR = size * 0.41f;
            float innerR = size * 0.28f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float outerA = Mathf.Clamp01(outerR - dist + 0.85f);
                    float innerA = Mathf.Clamp01(dist - innerR + 0.85f);
                    float alpha = Mathf.Min(outerA, innerA);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            _crosshairDotTex.SetPixels(pixels);
            _crosshairDotTex.Apply();
            return _crosshairDotTex;
        }

        private void ShowToast(string message, float duration = 2.0f)
        {
            _toastMessage = message;
            _toastExpireTime = Time.time + duration;
        }

        private bool TrySwitchToAvailableThrowableSlot()
        {
            if (_selectedQuickSlot < 3 && _itemCounts[_selectedQuickSlot] > 0)
            {
                return true;
            }

            for (int i = 0; i < 3; i++)
            {
                if (_itemCounts[i] > 0)
                {
                    SelectQuickSlot(i);
                    return true;
                }
            }
            return false;
        }

        private void HandleThrowAndPingInput()
        {
            bool throwDown = _actionThrowPressedThisFrame;
            bool throwHeld = _actionThrowHeld;
            bool throwUp = _actionThrowReleasedThisFrame;
            bool interactDown = _actionInteractQueued;
            bool manualPingDown = _actionPingQueued;

#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame)
                {
                    LockCursor(true);
                    return;
                }

                throwDown |= mouse.leftButton.wasPressedThisFrame;
                throwHeld |= mouse.leftButton.isPressed;
                throwUp |= mouse.leftButton.wasReleasedThisFrame;
                manualPingDown |= mouse.rightButton.wasPressedThisFrame;
            }

            throwDown |= ResonanceEchoInputBindings.WasActionPressedThisFrame(EchoBindAction.Throw);
            throwHeld |= ResonanceEchoInputBindings.IsActionPressed(EchoBindAction.Throw);
            throwUp |= ResonanceEchoInputBindings.WasActionReleasedThisFrame(EchoBindAction.Throw);
            interactDown |= ResonanceEchoInputBindings.WasActionPressedThisFrame(EchoBindAction.Interact);
            manualPingDown |= ResonanceEchoInputBindings.WasActionPressedThisFrame(EchoBindAction.Clap);
#endif

            // Ambil barang / Kunci Kuning / Buka Pintu Hijau
            if (interactDown)
            {
                if (_hoveredPickup != null && _hoveredPickup.IsReadyToPickup)
                {
                    EchoItemType pickedType = _hoveredPickup.Collect();
                    int slotIdx = (int)pickedType;
                    _itemCounts[slotIdx]++;

                    if (pickedType == EchoItemType.Kunci)
                    {
                        ShowToast("Kunci Kuning Diambil! Menuju Pintu Hijau!", 2.6f);
                        SelectQuickSlot(3);
                    }
                    else
                    {
                        ShowToast($"Mengambil {GetSlotDisplayName(slotIdx)} (+1)", 1.5f);
                        if (_selectedQuickSlot >= 3 || _itemCounts[_selectedQuickSlot] <= 0)
                        {
                            SelectQuickSlot(slotIdx);
                        }
                        else
                        {
                            RebuildHeldPreviewObject();
                        }
                    }
                    _hoveredPickup = null;
                }
                else if (_nearbyDoor != null)
                {
                    if (_nearbyDoor.TryUnlockAndOpen(this))
                    {
                        ShowToast("Pintu Keluar Terbuka!", 3.0f);
                    }
                    else
                    {
                        ShowToast("Pintu Terkunci! Cari Kunci Kuning terlebih dahulu!", 2.2f);
                    }
                }
            }

            // Jika sedang memilih slot Kunci di dekat Pintu dan menekan aksi, bisa langsung buka pintu juga
            if (throwDown && _selectedQuickSlot == 3 && _nearbyDoor != null)
            {
                if (_nearbyDoor.TryUnlockAndOpen(this))
                {
                    ShowToast("Pintu Keluar Terbuka!", 3.0f);
                }
                else
                {
                    ShowToast("Pintu Terkunci! Cari Kunci Kuning!", 2.2f);
                }
                return;
            }

            if (throwDown && Time.time - _lastThrowTime >= throwCooldown)
            {
                if (TrySwitchToAvailableThrowableSlot())
                {
                    _isChargingThrow = true;
                    _chargeStartTime = Time.time;
                }
                else
                {
                    ShowToast("Barang lempar habis! Ambil barang yang tergeletak di arena.", 2.0f);
                }
            }

            if (_isChargingThrow && (!throwHeld || throwUp))
            {
                if (TrySwitchToAvailableThrowableSlot())
                {
                    float chargeRatio = Mathf.Clamp01((Time.time - _chargeStartTime) / maxChargeTime);
                    float throwForce = Mathf.Lerp(minThrowForce, maxThrowForce, chargeRatio);
                    ThrowSmallObject(throwForce);
                }
                _isChargingThrow = false;
                _lastThrowTime = Time.time;
            }

            if (manualPingDown && EcholocationManager.Instance != null)
            {
                Vector3 clapPos = playerCamera != null
                    ? playerCamera.position + playerCamera.forward * 0.35f - Vector3.up * 0.15f
                    : transform.position + Vector3.up * 1.15f;
                EcholocationManager.Instance.EmitClapPingPulse(clapPos);
            }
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

        private static bool WasJoystickButtonReleasedThisFrame(Joystick js, string buttonName)
        {
            return js != null && js.TryGetChildControl<ButtonControl>(buttonName) is ButtonControl btn && btn.wasReleasedThisFrame;
        }
#endif

        private void ThrowSmallObject(float force)
        {
            if (playerCamera == null) return;
            int slotIdx = (int)currentThrowShape;
            if (slotIdx < 0 || slotIdx > 2 || _itemCounts[slotIdx] <= 0) return;

            _itemCounts[slotIdx] = Mathf.Max(0, _itemCounts[slotIdx] - 1);

            Vector3 spawnPos = playerCamera.position + playerCamera.forward * 0.65f + playerCamera.right * 0.22f - playerCamera.up * 0.12f;
            Vector3 throwDir = (playerCamera.forward + Vector3.up * 0.08f).normalized;

            Vector3 scale = Vector3.one * thrownObjectScale;
            Quaternion rot = Random.rotation;

            GameObject thrownObj;
            switch (currentThrowShape)
            {
                case ThrowableShape.BolaKecil:
                    thrownObj = EcholocationMeshBuilder.CreateSphere("Thrown_SmallSphere", spawnPos, scale, null, 0f);
                    break;
                case ThrowableShape.SegitigaKecil:
                    thrownObj = EcholocationMeshBuilder.CreatePyramid("Thrown_SmallTriangle", spawnPos, scale * 1.15f, rot, null, true, 0f);
                    break;
                default:
                    thrownObj = EcholocationMeshBuilder.CreateBox("Thrown_SmallBox", spawnPos, scale, rot, null, 0f);
                    break;
            }

            Collider col = thrownObj.GetComponent<Collider>();
            if (col != null)
            {
                col.sharedMaterial = _throwablePhysicsMat;
                if (_controller != null)
                {
                    Physics.IgnoreCollision(col, _controller, true);
                }
            }

            Rigidbody rb = thrownObj.AddComponent<Rigidbody>();
            rb.mass = 0.3f;
            rb.linearDamping = 0.05f;
            rb.angularDamping = 0.05f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = throwDir * force;
            rb.angularVelocity = Random.insideUnitSphere * 8f;

            ThrowableEchoObject echoComp = thrownObj.AddComponent<ThrowableEchoObject>();
            echoComp.ConfigureAsThrownPickup((EchoItemType)slotIdx);

            // HANYA suara lemparan, TIDAK ADA echolocation saat dilempar (echolocation baru muncul saat objek tertabrak!)
            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.PlayThrowWhoosh(spawnPos);
            }

            _throwAnimTimer = 0.22f;

            // Jika stok bentuk ini habis, pindah otomatis ke barang lempar lain yang masih ada, atau kosongkan tangan
            if (_itemCounts[slotIdx] <= 0)
            {
                TrySwitchToAvailableThrowableSlot();
            }
            RebuildHeldPreviewObject();
        }

        private void BuildHandViewModel()
        {
            if (playerCamera == null) return;

            Transform existing = playerCamera.Find("HandViewModel");
            if (existing != null)
            {
                DestroyImmediate(existing.gameObject);
            }

            GameObject root = new GameObject("HandViewModel");
            root.transform.SetParent(playerCamera, false);
            root.transform.localPosition = _handBaseLocalPos;
            root.transform.localRotation = Quaternion.Euler(12f, -18f, 8f);
            _handViewModelRoot = root.transform;

            GameObject arm = EcholocationMeshBuilder.CreateBox(
                "ViewModel_Arm",
                Vector3.zero,
                new Vector3(0.11f, 0.10f, 0.32f),
                Quaternion.identity,
                _handViewModelRoot,
                0.92f);
            arm.transform.localPosition = new Vector3(0.05f, -0.06f, -0.12f);
            arm.transform.localRotation = Quaternion.Euler(14f, -8f, -12f);
            RemoveCollider(arm);

            GameObject grip = EcholocationMeshBuilder.CreateBox(
                "ViewModel_Grip",
                Vector3.zero,
                new Vector3(0.08f, 0.08f, 0.16f),
                Quaternion.identity,
                _handViewModelRoot,
                0.92f);
            grip.transform.localPosition = new Vector3(0.0f, -0.01f, 0.02f);
            grip.transform.localRotation = Quaternion.Euler(-10f, 12f, 0f);
            RemoveCollider(grip);

            RebuildHeldPreviewObject();
        }

        private void SetThrowableShape(ThrowableShape shape)
        {
            if (currentThrowShape == shape) return;
            currentThrowShape = shape;
            RebuildHeldPreviewObject();
        }

        private void RebuildHeldPreviewObject()
        {
            if (_handViewModelRoot == null) return;

            if (_heldPreviewObject != null)
            {
                Destroy(_heldPreviewObject.gameObject);
                _heldPreviewObject = null;
            }

            if (_selectedQuickSlot == 3)
            {
                if (!HasKey) return;
                GameObject keyPreview = EcholocationMeshBuilder.CreateYellowKeyVisual("ViewModel_HeldKey", Vector3.zero, _handViewModelRoot, false);
                keyPreview.transform.localPosition = new Vector3(-0.02f, 0.055f, 0.12f);
                keyPreview.transform.localRotation = Quaternion.Euler(10f, 75f, 20f);
                keyPreview.transform.localScale = Vector3.one * 0.28f;
                _heldPreviewObject = keyPreview.transform;
                return;
            }

            if (_itemCounts[_selectedQuickSlot] <= 0)
            {
                return;
            }

            Vector3 previewScale = Vector3.one * 0.095f;
            GameObject preview;
            switch (currentThrowShape)
            {
                case ThrowableShape.BolaKecil:
                    preview = EcholocationMeshBuilder.CreateSphere("ViewModel_HeldSphere", Vector3.zero, previewScale, _handViewModelRoot, 0.95f);
                    break;
                case ThrowableShape.SegitigaKecil:
                    preview = EcholocationMeshBuilder.CreatePyramid("ViewModel_HeldTriangle", Vector3.zero, previewScale * 1.1f, Quaternion.identity, _handViewModelRoot, true, 0.95f);
                    break;
                default:
                    preview = EcholocationMeshBuilder.CreateBox("ViewModel_HeldBox", Vector3.zero, previewScale, Quaternion.identity, _handViewModelRoot, 0.95f);
                    break;
            }

            preview.transform.localPosition = new Vector3(-0.02f, 0.055f, 0.11f);
            preview.transform.localRotation = Quaternion.Euler(18f, 32f, 10f);
            RemoveCollider(preview);
            _heldPreviewObject = preview.transform;
        }

        private static string GetSlotDisplayName(int slotIdx)
        {
            return slotIdx switch
            {
                1 => "Bola Kecil",
                2 => "Segitiga Kecil",
                3 => "Kunci Kuning",
                _ => "Balok Kecil"
            };
        }

        private void UpdateHandViewModelAnimation()
        {
            if (_handViewModelRoot == null) return;

            float bobX = Mathf.Sin(_stepCycleDistance * Mathf.PI * 1.8f) * 0.014f;
            float bobY = Mathf.Abs(Mathf.Cos(_stepCycleDistance * Mathf.PI * 1.8f)) * 0.012f;

            Vector3 chargeOffset = Vector3.zero;
            if (_isChargingThrow)
            {
                float ratio = Mathf.Clamp01((Time.time - _chargeStartTime) / maxChargeTime);
                chargeOffset = new Vector3(0.03f * ratio, -0.02f * ratio, -0.08f * ratio);
            }

            Vector3 throwPush = Vector3.zero;
            if (_throwAnimTimer > 0f)
            {
                _throwAnimTimer -= Time.deltaTime;
                float t = Mathf.Clamp01(_throwAnimTimer / 0.22f);
                throwPush = new Vector3(-0.03f, 0.02f, 0.12f) * Mathf.Sin(t * Mathf.PI);
            }

            _handViewModelRoot.localPosition = Vector3.Lerp(
                _handViewModelRoot.localPosition,
                _handBaseLocalPos + new Vector3(bobX, bobY, 0f) + chargeOffset + throwPush,
                Time.deltaTime * 16f);

            if (_heldPreviewObject != null)
            {
                _heldPreviewObject.Rotate(Vector3.up, 35f * Time.deltaTime, Space.Self);
            }
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }
        }

        private Vector3 GetFootPosition()
        {
            return new Vector3(transform.position.x, transform.position.y + _controller.center.y - (_controller.height * 0.5f) + 0.05f, transform.position.z);
        }

        private void UpdateCrouchBodyAndCamera(float dt)
        {
            float targetHeight = _isCrouching ? crouchHeight : standingHeight;
            float newHeight = Mathf.Lerp(_controller.height, targetHeight, dt * crouchTransitionSpeed);
            _controller.height = newHeight;

            // Pertahankan posisi kaki di bawah tetap konstan saat tinggi kapsul berubah
            float targetCenterY = -(standingHeight - newHeight) * 0.5f;
            _controller.center = new Vector3(0f, targetCenterY, 0f);

            if (playerCamera != null)
            {
                float targetCamY = _isCrouching ? crouchCameraY : standingCameraY;
                Vector3 camPos = playerCamera.localPosition;
                camPos.y = Mathf.Lerp(camPos.y, targetCamY, dt * crouchTransitionSpeed);
                playerCamera.localPosition = camPos;
            }
        }

        private bool CanStandUp()
        {
            float checkRadius = Mathf.Max(0.2f, _controller.radius * 0.85f);
            Vector3 headCenter = transform.position + Vector3.up * (standingHeight * 0.5f - checkRadius);
            Collider[] hits = Physics.OverlapSphere(headCenter, checkRadius, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in hits)
            {
                if (hit == null || hit == _controller) continue;
                if (hit.transform.IsChildOf(transform)) continue;
                if (hit.GetComponent<ThrowableEchoObject>() != null) continue;
                return false;
            }
            return true;
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnGUI()
        {
            if (ResonanceEchoMenuUI.IsGamePaused) return;

            if (EcholocationExitDoor.Instance != null && EcholocationExitDoor.Instance.isGoalReached)
            {
                DrawVictoryOverlay();
                return;
            }

            DrawEcholocationIndicatorBar();
            DrawQuickAccessBar();
            DrawInteractionAndToastPrompts();

            // Red flash overlay when caught by the Monster
            float timeSinceCatch = Time.time - EcholocationEnemy.LastCatchTime;
            if (timeSinceCatch < 1.8f)
            {
                float alpha = (1f - timeSinceCatch / 1.8f) * 0.55f;
                GUI.color = new Color(0.9f, 0.05f, 0.05f, alpha);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);

                GUIStyle alertStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 24,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
                GUI.color = Color.white;
                GUI.Label(new Rect(0, Screen.height * 0.35f, Screen.width, 60f), "TERTANGKAP MONSTER! POSISI DIRESET", alertStyle);
            }

            // Crosshair lingkaran kosong di tengah layar (putih default; berubah warna saat mendekati barang lempar, kunci, atau pintu)
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            float dotSize = _hasCrosshairTarget ? 18f : 14f;
            GUI.color = _crosshairDotColor;
            GUI.DrawTexture(new Rect(cx - dotSize * 0.5f, cy - dotSize * 0.5f, dotSize, dotSize), GetCrosshairDotTexture());

            // Throw charge bar
            if (_isChargingThrow)
            {
                float ratio = Mathf.Clamp01((Time.time - _chargeStartTime) / maxChargeTime);
                float barW = 120f;
                float barH = 8f;
                GUI.color = new Color(1f, 1f, 1f, 0.25f);
                GUI.DrawTexture(new Rect(cx - barW * 0.5f, cy + 18f, barW, barH), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(cx - barW * 0.5f, cy + 18f, barW * ratio, barH), Texture2D.whiteTexture);
            }
        }

        private void DrawInteractionAndToastPrompts()
        {
            float cx = Screen.width * 0.5f;

            if (Time.time < _toastExpireTime && !string.IsNullOrEmpty(_toastMessage))
            {
                GUIStyle tStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(1f, 0.95f, 0.7f, 1f) }
                };
                GUI.color = Color.white;
                GUI.Label(new Rect(cx - 240f, Screen.height - 140f, 480f, 30f), _toastMessage, tStyle);
            }
        }

        private void DrawQuickAccessBar()
        {
            if (_quickSlotSlideProgress < 1f)
            {
                _quickSlotSlideProgress = Mathf.Min(1f, _quickSlotSlideProgress + Time.deltaTime / 0.24f);
            }

            float circleSize = Mathf.Clamp(Screen.height * 0.29f, 180f, 320f);
            float circleX = Screen.width - circleSize - 32f;
            float circleY = Screen.height - circleSize - 38f;

            // Status kunci kecil di atas lingkaran jika pemain sudah memegang Kunci Kuning namun sedang memilih item lempar
            if (HasKey && _selectedQuickSlot != 3)
            {
                GUIStyle keyHintStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = Mathf.Clamp(Mathf.RoundToInt(circleSize * 0.055f), 12, 16),
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(1f, 0.90f, 0.12f, 0.95f) }
                };
                GUI.color = Color.white;
                GUI.Label(new Rect(circleX - 10f, circleY - 26f, circleSize + 20f, 22f), "KUNCI KUNING: ADA", keyHintStyle);
            }

            // 1. Latar lingkaran gelap
            GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.90f);
            GUI.DrawTexture(new Rect(circleX, circleY, circleSize, circleSize), GetQuickCircleBgTexture());

            // 2. Konten ikon benda di dalam lingkaran dengan transisi geser ke kiri saat ganti benda
            float innerInset = circleSize * 0.10f;
            float innerSize = circleSize - innerInset * 2f;
            GUI.BeginGroup(new Rect(circleX + innerInset, circleY + innerInset, innerSize, innerSize));

            if (_quickSlotSlideProgress < 1f)
            {
                float ease = 1f - Mathf.Pow(1f - _quickSlotSlideProgress, 3f);
                float slideSpan = innerSize * 0.88f;
                DrawQuickCircleSlotContent(_previousQuickSlot, innerSize, circleSize, Mathf.Lerp(0f, -slideSpan, ease), 1f - ease);
                DrawQuickCircleSlotContent(_selectedQuickSlot, innerSize, circleSize, Mathf.Lerp(slideSpan, 0f, ease), ease);
            }
            else
            {
                DrawQuickCircleSlotContent(_selectedQuickSlot, innerSize, circleSize, 0f, 1f);
            }

            GUI.EndGroup();

            // 3. Garis tepi lingkaran luar
            bool isKeySlot = _selectedQuickSlot == 3;
            bool hasSelected = _itemCounts[_selectedQuickSlot] > 0;
            Color ringColor = isKeySlot
                ? (hasSelected ? new Color(1f, 0.90f, 0.15f, 1f) : new Color(0.65f, 0.58f, 0.20f, 0.45f))
                : (hasSelected ? new Color(0.70f, 0.95f, 1f, 0.95f) : new Color(1f, 1f, 1f, 0.32f));
            GUI.color = ringColor;
            GUI.DrawTexture(new Rect(circleX, circleY, circleSize, circleSize), GetQuickCircleRingTexture());

            // 4. Nama benda tepat di bawah lingkaran
            int nameFontSize = Mathf.Clamp(Mathf.RoundToInt(circleSize * 0.065f), 13, 20);
            GUIStyle nameStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = nameFontSize,
                fontStyle = FontStyle.Bold,
                normal = { textColor = hasSelected ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.85f) }
            };
            GUI.color = Color.white;
            GUI.Label(new Rect(circleX - 20f, circleY + circleSize + 4f, circleSize + 40f, 28f), GetSlotDisplayName(_selectedQuickSlot), nameStyle);
        }

        private void DrawQuickCircleSlotContent(int slotIndex, float innerSize, float circleSize, float offsetX, float alpha)
        {
            if (alpha <= 0.01f) return;

            bool isKeySlot = slotIndex == 3;
            bool hasItem = _itemCounts[slotIndex] > 0;

            Color tint = isKeySlot
                ? (hasItem ? new Color(1f, 0.90f, 0.12f, alpha) : new Color(0.45f, 0.40f, 0.16f, 0.50f * alpha))
                : (hasItem ? new Color(0.86f, 0.98f, 1f, alpha) : new Color(0.42f, 0.42f, 0.42f, 0.50f * alpha));

            float iconSize = innerSize * 0.64f;
            float cx = innerSize * 0.5f + offsetX;
            float cy = innerSize * 0.43f;
            GUI.color = tint;
            GUI.DrawTexture(new Rect(cx - iconSize * 0.5f, cy - iconSize * 0.5f, iconSize, iconSize), GetItemIconTexture(slotIndex));

            string countText = isKeySlot ? (hasItem ? "ADA" : "0/1") : $"x{_itemCounts[slotIndex]}";
            Color countColor = hasItem
                ? (isKeySlot ? new Color(1f, 0.90f, 0.12f, alpha) : new Color(1f, 1f, 1f, alpha))
                : new Color(0.52f, 0.52f, 0.52f, alpha);

            int countFontSize = Mathf.Clamp(Mathf.RoundToInt(circleSize * 0.085f), 14, 26);
            GUIStyle countStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = countFontSize,
                fontStyle = FontStyle.Bold,
                normal = { textColor = countColor }
            };
            GUI.color = Color.white;
            GUI.Label(new Rect(offsetX, innerSize - countFontSize - 10f, innerSize, countFontSize + 8f), countText, countStyle);
        }

        private Texture2D GetQuickCircleBgTexture()
        {
            if (_quickCircleBgTex != null) return _quickCircleBgTex;

            const int size = 256;
            _quickCircleBgTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float center = (size - 1) * 0.5f;
            float radius = size * 0.475f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - dist + 0.9f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            _quickCircleBgTex.SetPixels(pixels);
            _quickCircleBgTex.Apply();
            return _quickCircleBgTex;
        }

        private Texture2D GetQuickCircleRingTexture()
        {
            if (_quickCircleRingTex != null) return _quickCircleRingTex;

            const int size = 256;
            _quickCircleRingTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float center = (size - 1) * 0.5f;
            float outerR = size * 0.475f;
            float innerR = outerR - 4.8f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float outerA = Mathf.Clamp01(outerR - dist + 0.7f);
                    float innerA = Mathf.Clamp01(dist - innerR + 0.7f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Min(outerA, innerA));
                }
            }

            _quickCircleRingTex.SetPixels(pixels);
            _quickCircleRingTex.Apply();
            return _quickCircleRingTex;
        }

        private Texture2D GetItemIconTexture(int slotIndex)
        {
            if (_itemIconTextures == null)
            {
                _itemIconTextures = new Texture2D[4];
            }

            int idx = Mathf.Clamp(slotIndex, 0, 3);
            if (_itemIconTextures[idx] != null) return _itemIconTextures[idx];

            const int size = 96;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color[] px = new Color[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(1f, 1f, 1f, 0f);

            switch (idx)
            {
                case 0: // Balok Kecil (Kubus isometrik)
                {
                    Vector2 c = new Vector2(48f, 48f);
                    Vector2 top = new Vector2(48f, 75f);
                    Vector2 topR = new Vector2(72f, 61.5f);
                    Vector2 botR = new Vector2(72f, 34.5f);
                    Vector2 bot = new Vector2(48f, 21f);
                    Vector2 botL = new Vector2(24f, 34.5f);
                    Vector2 topL = new Vector2(24f, 61.5f);

                    RasterizeSegment(px, size, top, topR, 2.6f);
                    RasterizeSegment(px, size, topR, botR, 2.6f);
                    RasterizeSegment(px, size, botR, bot, 2.6f);
                    RasterizeSegment(px, size, bot, botL, 2.6f);
                    RasterizeSegment(px, size, botL, topL, 2.6f);
                    RasterizeSegment(px, size, topL, top, 2.6f);
                    RasterizeSegment(px, size, c, topL, 2.4f);
                    RasterizeSegment(px, size, c, topR, 2.4f);
                    RasterizeSegment(px, size, c, bot, 2.4f);
                    break;
                }
                case 1: // Bola Kecil (Lingkaran + garis lintang/bujur 3D)
                {
                    Vector2 center = new Vector2(48f, 48f);
                    RasterizeRing(px, size, center, 26f, 3.0f);
                    for (int i = 0; i < 24; i++)
                    {
                        float a0 = i / 24f * Mathf.PI * 2f;
                        float a1 = (i + 1) / 24f * Mathf.PI * 2f;
                        Vector2 e0 = new Vector2(48f + Mathf.Cos(a0) * 26f, 48f + Mathf.Sin(a0) * 9.5f);
                        Vector2 e1 = new Vector2(48f + Mathf.Cos(a1) * 26f, 48f + Mathf.Sin(a1) * 9.5f);
                        RasterizeSegment(px, size, e0, e1, 1.8f);

                        Vector2 m0 = new Vector2(48f + Mathf.Cos(a0) * 11f, 48f + Mathf.Sin(a0) * 26f);
                        Vector2 m1 = new Vector2(48f + Mathf.Cos(a1) * 11f, 48f + Mathf.Sin(a1) * 26f);
                        RasterizeSegment(px, size, m0, m1, 1.8f);
                    }
                    break;
                }
                case 2: // Segitiga Kecil (Limas 3D)
                {
                    Vector2 apex = new Vector2(48f, 75f);
                    Vector2 baseL = new Vector2(22f, 29f);
                    Vector2 baseF = new Vector2(49f, 20f);
                    Vector2 baseR = new Vector2(74f, 31f);

                    RasterizeSegment(px, size, apex, baseL, 2.7f);
                    RasterizeSegment(px, size, apex, baseF, 2.5f);
                    RasterizeSegment(px, size, apex, baseR, 2.7f);
                    RasterizeSegment(px, size, baseL, baseF, 2.7f);
                    RasterizeSegment(px, size, baseF, baseR, 2.7f);
                    RasterizeSegment(px, size, baseL, baseR, 1.6f);
                    break;
                }
                case 3: // Kunci Kuning
                {
                    RasterizeRing(px, size, new Vector2(30f, 49f), 11.5f, 3.6f);
                    RasterizeSegment(px, size, new Vector2(41f, 49f), new Vector2(76f, 49f), 3.6f);
                    RasterizeSegment(px, size, new Vector2(61f, 49f), new Vector2(61f, 35f), 3.4f);
                    RasterizeSegment(px, size, new Vector2(72f, 49f), new Vector2(72f, 32f), 3.4f);
                    break;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            _itemIconTextures[idx] = tex;
            return tex;
        }

        private static void RasterizeSegment(Color[] px, int size, Vector2 a, Vector2 b, float thickness)
        {
            float halfT = thickness * 0.5f;
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - halfT - 2f));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + halfT + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - halfT - 2f));
            int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + halfT + 2f));

            Vector2 ab = b - a;
            float lenSq = Mathf.Max(0.0001f, ab.sqrMagnitude);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                    float dist = Vector2.Distance(p, a + ab * t);
                    float alpha = Mathf.Clamp01(halfT - dist + 0.75f);
                    if (alpha > px[y * size + x].a)
                    {
                        px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                    }
                }
            }
        }

        private static void RasterizeRing(Color[] px, int size, Vector2 center, float radius, float thickness)
        {
            float halfT = thickness * 0.5f;
            int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - radius - halfT - 2f));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(center.x + radius + halfT + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - radius - halfT - 2f));
            int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(center.y + radius + halfT + 2f));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dist = Mathf.Abs(Vector2.Distance(new Vector2(x, y), center) - radius);
                    float alpha = Mathf.Clamp01(halfT - dist + 0.75f);
                    if (alpha > px[y * size + x].a)
                    {
                        px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                    }
                }
            }
        }

        private void HandleVictoryOverlayInput()
        {
            if (_victoryNavCooldown > 0f)
            {
                _victoryNavCooldown -= Time.unscaledDeltaTime;
            }

            bool hasNextLevel = ResonanceEchoSettings.CurrentLevel < ResonanceEchoSettings.MaxLevel;
            int optionCount = hasNextLevel ? 3 : 2;
            _victorySelectedIndex = Mathf.Clamp(_victorySelectedIndex, 0, optionCount - 1);

            int stepDir = 0;
            bool submitPressed = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) stepDir = -1;
                else if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) stepDir = 1;

                submitPressed |= kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
            }

            var gp = Gamepad.current;
            if (gp != null)
            {
                if (gp.dpad.left.wasPressedThisFrame || gp.leftShoulder.wasPressedThisFrame)
                {
                    stepDir = -1;
                }
                else if (gp.dpad.right.wasPressedThisFrame || gp.rightShoulder.wasPressedThisFrame)
                {
                    stepDir = 1;
                }
                else if (_victoryNavCooldown <= 0f)
                {
                    float stickX = gp.leftStick.ReadValue().x;
                    float dpadX = gp.dpad.ReadValue().x;
                    float gx = Mathf.Abs(dpadX) > 0.45f ? dpadX : (Mathf.Abs(stickX) > 0.55f ? stickX : 0f);
                    if (Mathf.Abs(gx) > 0.45f)
                    {
                        stepDir = gx > 0f ? 1 : -1;
                    }
                }

                submitPressed |= gp.buttonSouth.wasPressedThisFrame;
            }

            var js = Joystick.current;
            if (js != null)
            {
                if (_victoryNavCooldown <= 0f)
                {
                    float jx = js.stick.ReadValue().x;
                    DpadControl hat = js.TryGetChildControl<DpadControl>("hatswitch") ?? js.TryGetChildControl<DpadControl>("hat");
                    if (hat != null)
                    {
                        float hx = hat.ReadValue().x;
                        if (Mathf.Abs(hx) > 0.45f) jx = hx;
                    }

                    if (Mathf.Abs(jx) > 0.55f)
                    {
                        stepDir = jx > 0f ? 1 : -1;
                    }
                }

                submitPressed |= WasJoystickButtonPressedThisFrame(js, "button2") || WasJoystickButtonPressedThisFrame(js, "button3");
            }
#endif

            if (stepDir != 0)
            {
                _victorySelectedIndex = (_victorySelectedIndex + (stepDir > 0 ? 1 : optionCount - 1)) % optionCount;
                _victoryNavCooldown = 0.20f;
            }

            if (submitPressed && Time.unscaledTime - _victoryShownTime > 0.28f)
            {
                ExecuteVictoryAction(_victorySelectedIndex, hasNextLevel);
            }
        }

        private static void ExecuteVictoryAction(int selectedIndex, bool hasNextLevel)
        {
            int curLevel = ResonanceEchoSettings.CurrentLevel;
            if (hasNextLevel)
            {
                switch (selectedIndex)
                {
                    case 0:
                        ResonanceEchoSettings.CurrentLevel = curLevel + 1;
                        ResonanceEchoSettings.Save();
                        Time.timeScale = 1f;
                        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                        break;
                    case 1:
                        Time.timeScale = 1f;
                        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                        break;
                    case 2:
                        Time.timeScale = 1f;
                        SceneManager.LoadScene("MainMenu");
                        break;
                }
            }
            else
            {
                switch (selectedIndex)
                {
                    case 0:
                        Time.timeScale = 1f;
                        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                        break;
                    case 1:
                        Time.timeScale = 1f;
                        SceneManager.LoadScene("MainMenu");
                        break;
                }
            }
        }

        private void DrawVictoryOverlay()
        {
            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

            int curLevel = ResonanceEchoSettings.CurrentLevel;
            bool hasNextLevel = curLevel < ResonanceEchoSettings.MaxLevel;

            float w = 560f;
            float h = 276f;
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;

            GUI.color = new Color(0.05f, 0.08f, 0.06f, 0.96f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);

            GUI.color = new Color(0.20f, 1.0f, 0.38f, 0.9f);
            GUI.DrawTexture(new Rect(x, y, w, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x, y + h - 2f, w, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x, y, 2f, h), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x + w - 2f, y, 2f, h), Texture2D.whiteTexture);

            GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 26,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.25f, 1.0f, 0.45f, 1f) }
            };
            GUIStyle subStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                normal = { textColor = new Color(0.9f, 0.9f, 0.9f, 1f) }
            };

            string titleText = hasNextLevel ? $"LEVEL {curLevel} SELESAI!" : "SELAMAT! SEMUA LEVEL SELESAI!";
            string subText = curLevel switch
            {
                1 => "Kamu berhasil menemukan dan membuka Pintu Hijau menggunakan echolocation.",
                2 => "Kamu berhasil menghindari Monster dan membuka Pintu Hijau!",
                _ => "Kamu berhasil menemukan Kunci Kuning dan membuka Pintu Hijau!"
            };

            GUI.color = Color.white;
            GUI.Label(new Rect(x, y + 28f, w, 40f), titleText, titleStyle);
            GUI.Label(new Rect(x + 16f, y + 74f, w - 32f, 34f), subText, subStyle);

            string[] labels = hasNextLevel
                ? new[] { $"LEVEL {curLevel + 1}", "MAIN LAGI", "MAIN MENU" }
                : new[] { "MAIN LAGI", "MAIN MENU" };

            int btnCount = labels.Length;
            float btnW = hasNextLevel ? 158f : 195f;
            float gap = hasNextLevel ? 16f : 54f;
            float startX = x + (w - (btnW * btnCount + gap * (btnCount - 1))) * 0.5f;
            float btnY = y + 150f;
            float btnH = 48f;

            bool mouseMoved = false;
            if (Event.current.type == EventType.Repaint)
            {
                if (_lastVictoryMousePos.x < -5000f)
                {
                    _lastVictoryMousePos = Event.current.mousePosition;
                }
                else if ((Event.current.mousePosition - _lastVictoryMousePos).sqrMagnitude > 2f)
                {
                    _lastVictoryMousePos = Event.current.mousePosition;
                    mouseMoved = true;
                }
            }

            _victorySelectedIndex = Mathf.Clamp(_victorySelectedIndex, 0, btnCount - 1);

            for (int i = 0; i < btnCount; i++)
            {
                Rect btnRect = new Rect(startX + (btnW + gap) * i, btnY, btnW, btnH);
                if (mouseMoved && btnRect.Contains(Event.current.mousePosition))
                {
                    _victorySelectedIndex = i;
                }

                if (DrawVictoryButton(btnRect, labels[i], _victorySelectedIndex == i))
                {
                    ExecuteVictoryAction(i, hasNextLevel);
                    return;
                }
            }

            GUIStyle hintStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12,
                normal = { textColor = new Color(0.62f, 0.86f, 0.68f, 0.9f) }
            };
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 16f, y + 224f, w - 32f, 24f), "D-Pad / Analog Kiri / A-D: Pilih   |   Silang (A) / Enter: Konfirmasi", hintStyle);
        }

        private static bool DrawVictoryButton(Rect rect, string text, bool isSelected)
        {
            Color fillCol = isSelected
                ? new Color(0.11f, 0.34f, 0.19f, 0.98f)
                : new Color(0.13f, 0.15f, 0.14f, 0.94f);
            Color borderCol = isSelected
                ? new Color(0.28f, 1.0f, 0.50f, 1f)
                : new Color(0.45f, 0.52f, 0.48f, 0.45f);
            float borderThickness = isSelected ? 2.5f : 1f;

            GUI.color = fillCol;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);

            GUI.color = borderCol;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, borderThickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - borderThickness, rect.width, borderThickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, borderThickness, rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax - borderThickness, rect.y, borderThickness, rect.height), Texture2D.whiteTexture);

            GUIStyle btnStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = isSelected ? 16 : 15,
                fontStyle = isSelected ? FontStyle.Bold : FontStyle.Normal
            };
            btnStyle.normal.background = null;
            btnStyle.hover.background = null;
            btnStyle.active.background = null;
            Color txtCol = isSelected ? Color.white : new Color(0.84f, 0.88f, 0.85f, 1f);
            btnStyle.normal.textColor = txtCol;
            btnStyle.hover.textColor = Color.white;
            btnStyle.active.textColor = Color.white;

            GUI.color = Color.white;
            return GUI.Button(rect, text, btnStyle);
        }

        private void DrawEcholocationIndicatorBar()
        {
            float maxVal = EcholocationManager.Instance != null ? EcholocationManager.Instance.maxIndicatorValue : 100f;
            float whiteRatio = EcholocationManager.Instance != null ? EcholocationManager.Instance.whiteCalmRatio : 0.15f;
            float redRatio = EcholocationManager.Instance != null ? EcholocationManager.Instance.redAlertRatio : 0.55f;
            float norm = Mathf.Clamp01(_displayedIndicatorValue / Mathf.Max(1f, maxVal));

            float barWidth = 420f;
            float barHeight = 16f;
            float x = (Screen.width - barWidth) * 0.5f;
            float y = 24f;

            // Background frame
            GUI.color = new Color(0.08f, 0.08f, 0.08f, 0.88f);
            GUI.DrawTexture(new Rect(x - 4f, y - 4f, barWidth + 8f, barHeight + 34f), Texture2D.whiteTexture);

            // Outer border
            GUI.color = new Color(1f, 1f, 1f, 0.55f);
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, barWidth + 2f, barHeight + 2f), Texture2D.whiteTexture);

            // Inner dark track
            GUI.color = new Color(0.02f, 0.02f, 0.02f, 1f);
            GUI.DrawTexture(new Rect(x, y, barWidth, barHeight), Texture2D.whiteTexture);

            // Fill color based on echolocation intensity (Putih -> Kuning/Oranye -> Merah)
            Color fillCol;
            string statusText;
            int level = ResonanceEchoSettings.CurrentLevel;
            bool hasEnemy = ResonanceEchoSettings.LevelHasEnemy;

            if (norm < whiteRatio)
            {
                fillCol = new Color(0.92f, 0.92f, 0.92f, 0.95f);
                statusText = hasEnemy
                    ? $"LEVEL {level}: TENANG - PUTIH (Monster Berhenti Mengejar)"
                    : "LEVEL 1 (Tanpa Monster): ECHO KECIL — Cari Pintu Hijau";
            }
            else if (norm < redRatio)
            {
                float t = Mathf.Clamp01((norm - whiteRatio) / Mathf.Max(0.01f, redRatio - whiteRatio));
                fillCol = Color.Lerp(new Color(1f, 0.85f, 0.2f, 1f), new Color(1f, 0.5f, 0.1f, 1f), t);
                statusText = hasEnemy
                    ? $"LEVEL {level}: WASPADA - KUNING (Belum Terdengar Monster)"
                    : "LEVEL 1 (Tanpa Monster): ECHO SEDANG — Klik Kanan: Tepuk Tangan";
            }
            else
            {
                fillCol = new Color(1f, 0.12f, 0.12f, 1f);
                statusText = hasEnemy
                    ? $"LEVEL {level}: BAHAYA - MERAH! (Monster Mengejar Titik Suara!)"
                    : "LEVEL 1 (Tanpa Monster): ECHO BESAR — Menuju Pintu Hijau";
            }

            GUI.color = fillCol;
            GUI.DrawTexture(new Rect(x, y, barWidth * norm, barHeight), Texture2D.whiteTexture);

            GUIStyle labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                normal = { textColor = fillCol }
            };
            GUI.color = Color.white;
            GUI.Label(new Rect(x - 20f, y + barHeight + 2f, barWidth + 40f, 22f), statusText, labelStyle);
        }
    }
}
