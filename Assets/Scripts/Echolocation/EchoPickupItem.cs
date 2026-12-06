using System.Collections.Generic;
using UnityEngine;

namespace EcholocationGame
{
    public enum EchoItemType
    {
        BalokKecil = 0,
        BolaKecil = 1,
        SegitigaKecil = 2,
        Kunci = 3
    }

    public class EchoPickupItem : MonoBehaviour
    {
        public static readonly List<EchoPickupItem> ActivePickups = new List<EchoPickupItem>();

        [Header("Pickup Item Info")]
        public EchoItemType itemType = EchoItemType.BalokKecil;
        public bool isThrownObject = false;
        public float pickupReadyDelay = 0.45f;
        public bool floatAndRotate = true;

        private Rigidbody _rb;
        private EcholocationSurface _surface;
        private Transform _indicatorTransform;
        private EcholocationSurface _indicatorSurface;
        private Renderer _indicatorRenderer;
        private float _spawnTime;
        private float _baseY;
        private bool _collected;

        public bool IsCollected => _collected;

        public bool IsReadyToPickup
        {
            get
            {
                if (_collected) return false;
                if (!isThrownObject) return true;
                if (Time.time - _spawnTime < pickupReadyDelay) return false;
                return _rb == null || _rb.linearVelocity.magnitude < 1.35f;
            }
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _surface = GetComponent<EcholocationSurface>();
            _spawnTime = Time.time;
            _baseY = transform.position.y;
        }

        private void OnEnable()
        {
            if (!ActivePickups.Contains(this))
            {
                ActivePickups.Add(this);
            }
        }

        private void OnDisable()
        {
            ActivePickups.Remove(this);
        }

        private void Start()
        {
            if (itemType != EchoItemType.Kunci)
            {
                floatAndRotate = false;
                if (!isThrownObject)
                {
                    SnapToGroundSurface();
                }
            }

            _baseY = transform.position.y;
            EnsurePickupIndicator();
        }

        private void SnapToGroundSurface()
        {
            Collider col = GetComponent<Collider>();
            float halfHeight = col != null ? Mathf.Max(0.05f, col.bounds.extents.y) : (itemType == EchoItemType.SegitigaKecil ? 0.138f : 0.12f);

            Vector3 origin = transform.position + Vector3.up * 0.6f;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 4.0f, ~0, QueryTriggerInteraction.Ignore);
            if (hits != null && hits.Length > 0)
            {
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider hitCol = hits[i].collider;
                    if (hitCol == null || hitCol.transform.IsChildOf(transform)) continue;
                    Vector3 p = transform.position;
                    p.y = hits[i].point.y + halfHeight;
                    transform.position = p;
                    return;
                }
            }

            // Fallback rata dengan lantai utama (y = 0)
            Vector3 fallbackPos = transform.position;
            fallbackPos.y = halfHeight;
            transform.position = fallbackPos;
        }

        public void EnsurePickupIndicator()
        {
            if (_indicatorTransform != null) return;

            Transform existing = transform.Find("Pickup_Indicator");
            if (existing != null)
            {
                _indicatorTransform = existing;
                _indicatorSurface = existing.GetComponent<EcholocationSurface>();
                _indicatorRenderer = existing.GetComponent<Renderer>();
                return;
            }

            // Buat indikator kecil berbentuk limas/diamond di atas barang agar terlihat jelas bisa diambil
            GameObject ind = new GameObject("Pickup_Indicator");
            ind.transform.SetParent(transform, false);

            // Hitung offset lokal agar tetap berada di atas meski parent memiliki scale kecil (misal 0.24)
            float invScale = transform.localScale.y > 0.01f ? 1f / transform.localScale.y : 1f;
            float hoverHeight = itemType == EchoItemType.Kunci ? 0.45f : 0.30f;
            ind.transform.localPosition = new Vector3(0f, hoverHeight * invScale, 0f);
            float indWorldSize = itemType == EchoItemType.Kunci ? 0.16f : 0.11f;
            ind.transform.localScale = Vector3.one * (indWorldSize * invScale);

            MeshFilter mf = ind.AddComponent<MeshFilter>();
            mf.sharedMesh = EcholocationMeshBuilder.GetOrCreatePyramidMesh();
            _indicatorRenderer = ind.AddComponent<MeshRenderer>();

            Color indColor = itemType == EchoItemType.Kunci
                ? new Color(1f, 0.90f, 0.10f, 1f)
                : new Color(0.50f, 0.95f, 1.0f, 1f);

            _indicatorSurface = ind.AddComponent<EcholocationSurface>();
            _indicatorSurface.shapeMode = EchoShapeMode.TriangleOrRamp;
            _indicatorSurface.primitiveKind = EchoPrimitiveKind.TrianglePyramid;
            _indicatorSurface.edgeColor = indColor;
            _indicatorSurface.alwaysVisibleEdge = itemType == EchoItemType.Kunci ? 0.55f : 0f;
            _indicatorSurface.edgeWidth = 2.0f;
            _indicatorSurface.ApplySetup();

            _indicatorTransform = ind.transform;
        }

        private void Update()
        {
            if (_collected) return;

            if (floatAndRotate && !isThrownObject && itemType == EchoItemType.Kunci)
            {
                Vector3 pos = transform.position;
                pos.y = _baseY + Mathf.Sin(Time.time * 2.4f + transform.position.x) * 0.06f;
                transform.position = pos;
                transform.Rotate(Vector3.up, 55f * Time.deltaTime, Space.World);
            }

            if (_indicatorTransform == null)
            {
                EnsurePickupIndicator();
            }

            bool showInd = IsReadyToPickup;
            if (_indicatorRenderer != null && _indicatorRenderer.enabled != showInd)
            {
                _indicatorRenderer.enabled = showInd;
            }

            if (showInd && _indicatorTransform != null)
            {
                // Selalu tegak menghadap atas meskipun objek lemparan terguling di lantai
                _indicatorTransform.rotation = Quaternion.Euler(180f, Time.time * 110f, 0f);
                float hoverOffset = itemType == EchoItemType.Kunci
                    ? 0.50f + Mathf.Sin(Time.time * 4f) * 0.04f
                    : 0.20f;
                _indicatorTransform.position = transform.position + Vector3.up * hoverOffset;

                if (_indicatorSurface != null)
                {
                    if (itemType == EchoItemType.Kunci)
                    {
                        float pulse = 0.45f + 0.45f * Mathf.Sin(Time.time * 4.5f);
                        _indicatorSurface.alwaysVisibleEdge = pulse;
                    }
                    else
                    {
                        // Barang yang bisa dilempar hanya terlihat saat terkena echo
                        _indicatorSurface.alwaysVisibleEdge = 0f;
                    }
                    _indicatorSurface.ApplySetup();
                }
            }

            // Kunci Kuning memiliki outline kuning lembut; barang lempar tetap tersembunyi (0) kecuali terkena echo
            if (itemType == EchoItemType.Kunci)
            {
                float keyPulse = 0.40f + 0.30f * Mathf.Sin(Time.time * 3.2f);
                EcholocationSurface[] surfaces = GetComponentsInChildren<EcholocationSurface>();
                foreach (EcholocationSurface s in surfaces)
                {
                    if (s == null || s == _indicatorSurface) continue;
                    s.edgeColor = new Color(1f, 0.90f, 0.10f, 1f);
                    s.alwaysVisibleEdge = keyPulse;
                    s.ApplySetup();
                }
            }
            else if (_surface != null)
            {
                _surface.edgeColor = new Color(0.75f, 0.96f, 1f, 1f);
                _surface.alwaysVisibleEdge = 0f;
                _surface.ApplySetup();
            }
        }

        public string GetDisplayLabel()
        {
            return itemType switch
            {
                EchoItemType.BolaKecil => "Bola Kecil",
                EchoItemType.SegitigaKecil => "Segitiga Kecil",
                EchoItemType.Kunci => "Kunci Kuning",
                _ => "Balok Kecil"
            };
        }

        public EchoItemType Collect()
        {
            _collected = true;
            ActivePickups.Remove(this);
            Destroy(gameObject);
            return itemType;
        }
    }
}
