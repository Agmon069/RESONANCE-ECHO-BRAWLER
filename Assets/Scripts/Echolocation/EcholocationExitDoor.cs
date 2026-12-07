using UnityEngine;

namespace EcholocationGame
{
    public class EcholocationExitDoor : MonoBehaviour
    {
        public static EcholocationExitDoor Instance { get; private set; }

        [Header("Door Settings")]
        public Color doorOutlineColor = new Color(0.15f, 1.0f, 0.32f, 1.0f);
        public float interactDistance = 3.2f;
        public Transform doorLeaf;
        public bool requiresKey = true;

        public bool isUnlocked { get; private set; }
        public bool isGoalReached { get; private set; }

        private float _openAnimProgress = 0f;
        private Collider _doorCollider;
        private GameObject _lockIndicatorObj;

        private void Awake()
        {
            Instance = this;
            if (doorLeaf != null)
            {
                _doorCollider = doorLeaf.GetComponent<Collider>();
                Transform lockTf = doorLeaf.Find("Door_LockIndicator");
                if (lockTf != null) _lockIndicatorObj = lockTf.gameObject;
            }
            else
            {
                _doorCollider = GetComponentInChildren<Collider>();
            }
            ApplyLevelDoorRule();
        }

        public void ApplyLevelDoorRule()
        {
            requiresKey = ResonanceEchoSettings.LevelRequiresKey;
            if (_lockIndicatorObj != null)
            {
                _lockIndicatorObj.SetActive(requiresKey);
            }
        }

        private void OnEnable()
        {
            Instance = this;
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            // Pintu tidak terlihat dalam gelap; hanya menyala hijau saat terkena gelombang echo (atau setelah berhasil dibuka)
            float visibility = isUnlocked ? 0.85f : 0f;
            EcholocationSurface[] surfaces = GetComponentsInChildren<EcholocationSurface>();
            foreach (EcholocationSurface s in surfaces)
            {
                if (s == null) continue;
                s.edgeColor = doorOutlineColor;
                s.alwaysVisibleEdge = visibility;
                s.edgeWidth = isUnlocked ? 2.6f : 2.1f;
                s.ApplySetup();
            }

            if (isUnlocked && doorLeaf != null && _openAnimProgress < 1f)
            {
                _openAnimProgress = Mathf.MoveTowards(_openAnimProgress, 1f, Time.deltaTime * 1.8f);
                // Pintu bergeser ke atas/samping terbuka
                doorLeaf.localPosition = Vector3.Lerp(new Vector3(0f, 0f, 0f), new Vector3(2.2f, 0f, 0f), _openAnimProgress);
            }
        }

        public bool TryUnlockAndOpen(EcholocationPlayerController player)
        {
            if (isUnlocked) return true;
            if (requiresKey && (player == null || !player.HasKey))
            {
                if (EcholocationManager.Instance != null)
                {
                    EcholocationManager.Instance.PlayDoorLockedSound(transform.position);
                }
                return false;
            }

            if (requiresKey && player != null)
            {
                player.ConsumeKey();
            }
            isUnlocked = true;
            isGoalReached = true;

            if (_doorCollider != null)
            {
                _doorCollider.enabled = false;
            }

            if (EcholocationManager.Instance != null)
            {
                EcholocationManager.Instance.PlayDoorOpenSound(transform.position);
                EcholocationManager.Instance.EmitPulse(
                    transform.position,
                    26f,
                    18f,
                    3.2f,
                    0.35f,
                    1.0f,
                    doorOutlineColor,
                    false,
                    true);
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return true;
        }
    }
}
