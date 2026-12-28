using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Pawntom.TutorialBridge
{
    /// <summary>
    /// 캣닢을 손에 넣은 순간의 "비상" 연출. 금고가 부서지며 사라지고 맵에 경보가 울린다.
    /// <para>
    /// 금고(<see cref="TutorialVault"/>)의 <c>onOpened</c> 이벤트에 <see cref="Trigger"/> 를 연결해 쓴다.
    /// 금고 코드/튜토리얼 진행 신호는 건드리지 않는다.
    /// </para>
    /// <para>
    /// 경보의 모습과 사이렌은 본편과 같은 <see cref="MapAlarm"/> 이 낸다. 화면에는 아무것도 덮지 않고 맵의 조명이 붉어진다.
    /// 금고가 깨지는 소리도 본편과 같은 녹음을 쓴다(<see cref="GameSfx"/>).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pawntom/Tutorial/Tutorial Catnip Alarm")]
    public sealed class TutorialCatnipAlarm : MonoBehaviour
    {
        [Header("부술 금고")]
        [Tooltip("경보와 함께 부서져 사라질 금고 루트(TutorialVault_Main)")]
        [SerializeField] private GameObject vaultRoot;
        [SerializeField, Min(0f)] private float shakeSeconds = 0.45f;
        [SerializeField, Min(0f)] private float shakeAmount = 0.05f;
        [SerializeField, Range(0, 40)] private int debrisCount = 22;

        [Header("맵 경보")]
        [Tooltip("조명과 경보등, 사이렌을 맡는 씬의 맵 경보. 비워 두면 씬에서 찾는다")]
        [SerializeField] private MapAlarm mapAlarm;

        private bool _triggered;
        private bool _stopped;
        private Renderer[] _vaultRenderers;
        private Collider[] _vaultColliders;
        private Vector3 _vaultHome;
        // BreakVault 가 원래 위치를 기록했는가. 기록 전(경보를 켠 적 없음)에 되살리면 금고가 원점(0,0,0)으로 날아갔다.
        private bool _hasVaultHome;

        public bool IsRunning
        {
            get { return _triggered && !_stopped; }
        }

        /// <summary>금고 onOpened 에 연결한다. 한 번만 동작한다.</summary>
        public void Trigger()
        {
            if (_triggered)
            {
                return;
            }

            _triggered = true;

            if (mapAlarm == null)
            {
                mapAlarm = FindFirstObjectByType<MapAlarm>();
            }

            if (mapAlarm != null)
            {
                mapAlarm.Begin(vaultRoot != null ? vaultRoot.transform.position : transform.position);
            }
            else
            {
                Debug.LogWarning("[TutorialCatnipAlarm] 씬에 MapAlarm 이 없어 경보 조명과 사이렌이 나오지 않습니다.", this);
            }

            if (vaultRoot != null)
            {
                StartCoroutine(BreakVault());
            }
        }

        /// <summary>경보를 끈다(조명과 소리가 서서히 돌아온다).</summary>
        public void Stop()
        {
            _stopped = true;

            if (mapAlarm != null)
            {
                mapAlarm.End();
            }
        }

        private void OnEnable()
        {
            TutorialDirector.LocalPlayerDied += HandlePlayerDied;
            TutorialDirector.StageResumed += HandleStageResumed;
        }

        private void OnDisable()
        {
            TutorialDirector.LocalPlayerDied -= HandlePlayerDied;
            TutorialDirector.StageResumed -= HandleStageResumed;

            EndMapAlarm();
        }

        // 사망 재시도로 단계가 다시 시작되면, 이 연출이 부순 금고를 되살리고 경보를 다시 쓸 수 있게 되돌린다.
        // 부서진 금고는 비활성이라 단계 체크포인트(TutorialStageCheckpoint)의 금고 복구 대상에 안 잡힌다.
        private void HandleStageResumed()
        {
            // 경보를 켠 적이 없어도 금고가 숨겨진 채라면(경보 중 죽어 상태가 어긋난 경우) 되살린다.
            if (_triggered || (vaultRoot != null && !vaultRoot.activeSelf))
            {
                ResetForRetry();
                Debug.Log("[TutorialCatnipAlarm] 단계 재시도: 금고를 되살리고 경보를 초기화했습니다.");
            }
        }

        /// <summary>부서진 금고를 되살리고 경보를 처음 상태로 되돌린다. 금고는 닫힌 상태로 돌아온다.</summary>
        public void ResetForRetry()
        {
            _triggered = false;
            _stopped = false;
            StopAllCoroutines();
            EndMapAlarm();

            if (vaultRoot == null)
            {
                return;
            }

            if (_hasVaultHome)
            {
                vaultRoot.transform.position = _vaultHome;
            }

            vaultRoot.SetActive(true);

            if (_vaultRenderers != null)
            {
                foreach (Renderer r in _vaultRenderers)
                {
                    if (r != null)
                    {
                        r.enabled = true;
                    }
                }
            }

            if (_vaultColliders != null)
            {
                foreach (Collider c in _vaultColliders)
                {
                    if (c != null)
                    {
                        c.enabled = true;
                    }
                }
            }

            TutorialVault vault = vaultRoot.GetComponent<TutorialVault>();
            if (vault != null)
            {
                vault.ResetForRetry();
            }
        }

        // 죽으면 경보를 끈다. 새로 깨어난 뒤에도 사이렌과 붉은 조명이 남지 않게 한다.
        private void HandlePlayerDied()
        {
            if (IsRunning)
            {
                Stop();
            }
        }

        private void EndMapAlarm()
        {
            if (mapAlarm != null)
            {
                mapAlarm.EndNow();
            }
        }

        // ───────── 금고 파괴 ─────────

        private IEnumerator BreakVault()
        {
            Transform root = vaultRoot.transform;
            Vector3 home = root.position;
            _vaultHome = home;
            _hasVaultHome = true;
            Renderer[] renderers = vaultRoot.GetComponentsInChildren<Renderer>();
            _vaultRenderers = renderers;
            _vaultColliders = vaultRoot.GetComponentsInChildren<Collider>();
            Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(home, Vector3.one);
            Material debrisMaterial = renderers.Length > 0 ? renderers[0].sharedMaterial : null;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            // 부서지기 직전 흔들림
            for (float e = 0f; e < shakeSeconds; e += Time.deltaTime)
            {
                float k = 1f - e / shakeSeconds * 0.4f;
                root.position = home + Random.insideUnitSphere * (shakeAmount * k);
                yield return null;
            }

            root.position = home;

            foreach (Collider col in vaultRoot.GetComponentsInChildren<Collider>())
            {
                col.enabled = false;
            }

            foreach (Renderer r in renderers)
            {
                r.enabled = false;
            }

            SpawnFlash(bounds.center);
            GameSfx.PlayAt(SfxId.DoorBreakSteel, bounds.center);
            SpawnDebris(bounds, debrisMaterial);
            StartleLocalPlayer();
            // 부수지만 지우지 않는다 - 죽어서 이 미션으로 돌아오면 되살려야 한다.
            vaultRoot.SetActive(false);
        }

        // 금고가 깨지는 순간 깜냥이가 깜짝 놀라 펄쩍 뛰고, 화면이 한 번 크게 흔들린다.
        private static void StartleLocalPlayer()
        {
            TutorialDirector director = TutorialDirector.Active;
            Transform player = director != null ? director.LocalPlayerTransform : null;

            if (player != null)
            {
                PlayerController controller = player.GetComponent<PlayerController>();

                if (controller != null)
                {
                    controller.RequestStartleHop();
                }
            }

            if (PlayerHitFeedback.Instance != null)
            {
                PlayerHitFeedback.Instance.ShakeOnce(2.6f);
            }
        }

        private static void SpawnFlash(Vector3 position)
        {
            GameObject go = new GameObject("CatnipBreakFlash");
            go.transform.position = position;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.75f, 0.5f);
            light.range = 9f;
            light.intensity = 14f;
            light.shadows = LightShadows.None;
            go.AddComponent<FlashFade>();
        }

        private void SpawnDebris(Bounds bounds, Material material)
        {
            for (int i = 0; i < debrisCount; i++)
            {
                GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name = "VaultDebris";
                Destroy(piece.GetComponent<Collider>());

                float size = Random.Range(0.08f, 0.28f);
                piece.transform.localScale = new Vector3(size, size * Random.Range(0.4f, 1f), size * Random.Range(0.6f, 1.2f));
                piece.transform.position = bounds.center + new Vector3(
                    Random.Range(-bounds.extents.x, bounds.extents.x),
                    Random.Range(-bounds.extents.y * 0.6f, bounds.extents.y),
                    Random.Range(-bounds.extents.z, bounds.extents.z));
                piece.transform.rotation = Random.rotation;

                MeshRenderer mr = piece.GetComponent<MeshRenderer>();
                if (material != null)
                {
                    mr.sharedMaterial = material;
                }

                mr.shadowCastingMode = ShadowCastingMode.Off;

                Vector3 outward = (piece.transform.position - bounds.center).normalized;
                Vector3 velocity = outward * Random.Range(1.5f, 4.5f) + Vector3.up * Random.Range(1.5f, 4.5f);
                piece.AddComponent<DebrisPiece>().Launch(velocity, Random.onUnitSphere * Random.Range(120f, 420f));
            }
        }

        /// <summary>부서진 파편. 물리 없이 포물선으로 날아가 바닥에서 멈췄다가 서서히 작아져 사라진다.</summary>
        private sealed class DebrisPiece : MonoBehaviour
        {
            private const float FloorY = 0.06f;
            private Vector3 _velocity;
            private Vector3 _spin;
            private float _age;
            private Vector3 _startScale;

            public void Launch(Vector3 velocity, Vector3 spin)
            {
                _velocity = velocity;
                _spin = spin;
                _startScale = transform.localScale;
            }

            private void Update()
            {
                _age += Time.deltaTime;

                if (transform.position.y > FloorY || _velocity.y > 0f)
                {
                    _velocity += Physics.gravity * Time.deltaTime;
                    transform.position += _velocity * Time.deltaTime;
                    transform.Rotate(_spin * Time.deltaTime, Space.World);

                    if (transform.position.y <= FloorY && _velocity.y < 0f)
                    {
                        Vector3 p = transform.position;
                        p.y = FloorY;
                        transform.position = p;
                        _velocity = new Vector3(_velocity.x * 0.35f, 0f, _velocity.z * 0.35f);
                        _spin *= 0.2f;
                    }
                }

                if (_age > 3.2f)
                {
                    float k = Mathf.Clamp01(1f - (_age - 3.2f) / 1.2f);
                    transform.localScale = _startScale * k;
                    if (k <= 0f)
                    {
                        Destroy(gameObject);
                    }
                }
            }
        }

        /// <summary>부서지는 순간의 섬광. 0.5초 동안 꺼진다.</summary>
        private sealed class FlashFade : MonoBehaviour
        {
            private Light _light;
            private float _start;
            private float _initial;

            private void Awake()
            {
                _light = GetComponent<Light>();
                _initial = _light.intensity;
                _start = Time.time;
            }

            private void Update()
            {
                float k = 1f - (Time.time - _start) / 0.5f;
                if (k <= 0f)
                {
                    Destroy(gameObject);
                    return;
                }

                _light.intensity = _initial * k * k;
            }
        }
    }
}
