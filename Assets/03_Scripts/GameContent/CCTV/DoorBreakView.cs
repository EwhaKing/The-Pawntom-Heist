using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 브루투스가 들이받는 문의 모습. 맞을 때마다 불룩해지고, 다 맞으면 조각나 바닥에 쌓인다(GAME_DESIGN §3.4 Destroyed).
/// <para>
/// 상태는 <see cref="ControllableWall"/> 의 복제값(맞은 횟수·부서짐)뿐이고, 이 컴포넌트는 피어마다 그 값을 보고 따로 그린다.
/// 조각은 충돌이 없어 지나다니는 데 걸리지 않는다. 늦게 들어온 사람에게는 이미 쌓여 있는 모습으로 보인다.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Level/Door Break View")]
public sealed class DoorBreakView : MonoBehaviour
{
    // 브루투스의 어깨 높이(m). 여기를 중심으로 밀려 나온다.
    private const float ImpactHeight = 1.45f;

    // 조각이 날아가 멈추는 거리(m). 앞이 막혀 있으면 그 안에서 멈춘다.
    private const float NearLanding = 0.7f;
    private const float FarLanding = 3.4f;

    // 부서진 자리 한가운데에 비워 두는 길의 절반(m)과, 그 길에 떨어져도 되는 작은 조각의 크기(m).
    private const float ClearLane = 0.85f;
    private const float SmallPiece = 0.36f;

    // 멈춘 조각과 벽·전시물 사이의 여유(m).
    private const float LandingMargin = 0.35f;

    [Tooltip("이 문의 조각난 문짝")]
    [SerializeField] private DoorWreck wreckPrefab;

    [Tooltip("맞을 때 이는 먼지")]
    [SerializeField] private ParticleSystem hitDust;

    [Tooltip("부서질 때 이는 먼지와 파편")]
    [SerializeField] private ParticleSystem breakDust;

    [Tooltip("철문인가(소리를 고른다)")]
    [SerializeField] private bool steel;

    public bool IsSteel => steel;

    /// <summary>마지막으로 들이받힌 문의 한가운데(소리가 나는 자리).</summary>
    public Vector3 Center { get; private set; }

    private DoorWreck _wreck;
    private Flight[] _flights;
    private int _hits;
    private int _durability = 3;
    private bool _broken;
    private float _age;
    private float _restSeconds;

    /// <summary>들이받힌 순간(문, 지금까지 맞은 횟수). 소리와 화면 흔들림이 듣는다.</summary>
    public static event System.Action<DoorBreakView, int> Struck;

    /// <summary>부서진 순간.</summary>
    public static event System.Action<DoorBreakView> Shattered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Struck = null;
        Shattered = null;
    }

    private struct Flight
    {
        public Vector3 Home;
        public float DistanceFromImpact;
        public Vector3 Tilt;
        public Vector3 Landing;
        public Quaternion Rest;
        public float UpSpeed;
        public float FallSeconds;
        public Vector3 SpinAxis;
        public float SpinDegrees;
    }

    private void Awake()
    {
        enabled = false; // 움직이는 동안만 Update 를 돈다.
    }

    /// <summary>
    /// 문 상태를 그린다. 문짝을 이 컴포넌트가 대신 그리고 있으면 true(원래 문짝은 숨긴다).
    /// </summary>
    /// <param name="center">문 바닥 한가운데.</param>
    /// <param name="away">들이받는 쪽에서 문을 지나는 방향(수평).</param>
    /// <param name="halfWidth">문 폭의 절반(m).</param>
    /// <param name="tint">온전한 문짝에 입혀 둔 상태색.</param>
    /// <param name="animate">false 면 연출 없이 결과만 보여 준다(늦은 참가).</param>
    public bool Show(int hits, int durability, bool broken, Vector3 center, Vector3 away, float halfWidth, Color tint, bool animate)
    {
        if (hits <= 0 && !broken)
        {
            Clear();
            return false;
        }

        if (wreckPrefab == null)
        {
            return broken;
        }

        if (hits == _hits && broken == _broken && _wreck != null)
        {
            return true;
        }

        if (_wreck == null)
        {
            _wreck = Instantiate(wreckPrefab, center, Quaternion.LookRotation(away, Vector3.up));
            _wreck.name = "DoorWreck_" + name;
            _wreck.Tint(tint);
        }

        bool newHit = hits > _hits;
        bool newBreak = broken && !_broken;
        _durability = durability;
        _hits = hits;
        _broken = broken;
        _age = 0f;

        if (newBreak || _flights == null)
        {
            // 부딪힌 쪽은 매번 다를 수 있다. 부서질 때의 방향으로 조각을 던진다.
            _wreck.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
            Prepare(halfWidth);
        }

        if (newBreak)
        {
            Crumple();
        }

        if (!animate)
        {
            _age = 100f;
            Pose();
            enabled = false;
            return true;
        }

        Vector3 impact = center + Vector3.up * ImpactHeight;
        Center = impact;

        if (newBreak)
        {
            Burst(breakDust, impact, away);
            Shattered?.Invoke(this);
        }
        else if (newHit)
        {
            Burst(hitDust, impact, away);
            Struck?.Invoke(this, hits);
        }

        Pose();
        enabled = true;
        return true;
    }

    private void Update()
    {
        _age += Time.deltaTime;
        Pose();

        if (_age > (_broken ? _restSeconds : 1f))
        {
            enabled = false;
        }
    }

    // 조각마다 어디에 어떻게 멈출지 정한다. 문 이름으로 난수를 정해 모든 피어에서 같은 자리에 쌓인다.
    private void Prepare(float halfWidth)
    {
        DoorWreck.Piece[] pieces = _wreck.Pieces;
        System.Random random = new System.Random(StableHash(name));
        Transform root = _wreck.transform;
        float free = FreeDistance(root, halfWidth);
        _flights = new Flight[pieces.Length];
        _restSeconds = 0f;

        for (int i = 0; i < pieces.Length; i++)
        {
            DoorWreck.Piece piece = pieces[i];
            Vector3 home = piece.Transform.localPosition;
            float reach = Mathf.Max(piece.Size.x, piece.Size.y) * 0.5f;

            // 작은 조각이 멀리 날아간다.
            float ease = Mathf.Clamp01(1f - reach / 1.1f);
            float forward = Mathf.Lerp(NearLanding, Mathf.Lerp(NearLanding + 0.7f, FarLanding, ease), Range(random, 0f, 1f));
            float limit = Mathf.Max(0.2f, halfWidth + 0.3f - reach * 0.6f);
            float side = home.x * Range(random, 0.8f, 1.35f) + Range(random, -0.4f, 0.4f);

            // 큰 조각은 양옆으로 갈라져 지나갈 길이 난다. 한가운데 쌓이면 지나는 사람의 다리가 파묻힌다.
            if (reach > SmallPiece)
            {
                float lane = Mathf.Min(limit, ClearLane + reach * 0.75f);
                side = Mathf.Sign(home.x == 0f ? 1f : home.x) * Mathf.Max(Mathf.Abs(side), lane + Range(random, 0f, 0.35f));
            }

            side = Mathf.Clamp(side, -limit, limit);
            forward = Mathf.Min(forward, Mathf.Max(0.15f, free - reach - LandingMargin));
            Vector3 landing = FindClearSpot(root, new Vector3(side, 0f, forward), reach);
            landing.y = piece.Size.z * 0.5f + 0.012f + i * 0.0045f; // 겹친 조각끼리 같은 높이에 놓이면 면이 깜빡인다

            Flight flight = new Flight
            {
                Home = home,
                DistanceFromImpact = Vector2.Distance(new Vector2(home.x, home.y), new Vector2(0f, ImpactHeight)),
                Tilt = new Vector3(Range(random, -1f, 1f), Range(random, -0.6f, 0.6f), Range(random, -1f, 1f)),
                Landing = landing,
                UpSpeed = Range(random, 0.6f, 2.4f),
                SpinAxis = new Vector3(Range(random, -1f, 1f), Range(random, -0.4f, 0.4f), Range(random, -1f, 1f)).normalized,
                SpinDegrees = Range(random, -260f, 260f) * (0.4f + ease),
            };

            float lay = random.Next(2) == 0 ? 90f : -90f;
            flight.Rest = Quaternion.Euler(Range(random, -3f, 3f), Range(random, 0f, 360f), Range(random, -3f, 3f)) *
                          Quaternion.Euler(lay, 0f, 0f);
            flight.FallSeconds = DoorWreckMotion.FallSeconds(home.y, flight.UpSpeed, landing.y);
            _restSeconds = Mathf.Max(_restSeconds, DoorWreckMotion.RestSeconds(flight.FallSeconds));
            _flights[i] = flight;
        }
    }

    private void Pose()
    {
        DoorWreck.Piece[] pieces = _wreck.Pieces;
        float shake = DoorWreckMotion.Shake(_age);

        for (int i = 0; i < pieces.Length; i++)
        {
            Flight flight = _flights[i];
            Transform piece = pieces[i].Transform;

            if (!_broken || pieces[i].Hangs)
            {
                int hits = _broken ? _durability - 1 : _hits;
                float bulge = DoorWreckMotion.Bulge(flight.DistanceFromImpact, hits, _durability);
                float angle = (_broken ? 11f : 26f * bulge) * (1f + 0.6f * shake);
                piece.localPosition = flight.Home + Vector3.forward * (bulge * (1f + 0.8f * shake) + 0.02f * shake);
                piece.localRotation = Quaternion.Euler(flight.Tilt * angle);
                continue;
            }

            float travel = DoorWreckMotion.Travel(flight.FallSeconds, _age);
            float turned = DoorWreckMotion.Turned(flight.FallSeconds, _age);
            Vector3 position = Vector3.Lerp(flight.Home, flight.Landing, travel);
            position.y = DoorWreckMotion.Height(flight.Home.y, flight.UpSpeed, flight.Landing.y, _age);
            piece.localPosition = position;
            piece.localRotation = Quaternion.AngleAxis(flight.SpinDegrees * (1f - turned) * Mathf.Min(1f, _age * 6f), flight.SpinAxis) *
                                  Quaternion.Slerp(Quaternion.identity, flight.Rest, turned);
        }
    }

    private void Crumple()
    {
        DoorWreck.Piece[] pieces = _wreck.Pieces;

        for (int i = 0; i < pieces.Length; i++)
        {
            MeshFilter filter = pieces[i].Crumpled != null ? pieces[i].Transform.GetComponent<MeshFilter>() : null;

            if (filter != null)
            {
                filter.sharedMesh = pieces[i].Crumpled;
            }
        }
    }

    // 문 너머가 어디까지 비어 있는가. 벽 앞에서 부서져도 조각이 벽을 뚫지 않게 한다.
    private static float FreeDistance(Transform root, float halfWidth)
    {
        float free = FarLanding + 1f;

        for (int i = -1; i <= 1; i++)
        {
            Vector3 origin = root.TransformPoint(new Vector3(i * halfWidth * 0.6f, 0.5f, 0.3f));

            if (Physics.Raycast(origin, root.forward, out RaycastHit hit, free, ~0, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<CharacterController>() == null &&
                hit.collider.GetComponentInParent<Pawntom.Enemy.Authoring.EnemyAgent>() == null)
            {
                free = Mathf.Min(free, hit.distance + 0.3f);
            }
        }

        return free;
    }

    // 정한 자리에 전시대나 의자가 있으면 문 쪽으로 당겨 놓는다.
    private static Vector3 FindClearSpot(Transform root, Vector3 local, float reach)
    {
        Vector3 half = new Vector3(reach * 0.8f, 0.12f, reach * 0.8f);

        for (int i = 0; i < 5; i++)
        {
            Vector3 point = root.TransformPoint(local) + Vector3.up * 0.25f;

            if (!Physics.CheckBox(point, half, root.rotation, ~0, QueryTriggerInteraction.Ignore))
            {
                return local;
            }

            local.z = Mathf.Max(0.15f, local.z * 0.65f);
            local.x *= 0.85f;
        }

        return local;
    }

    private void Burst(ParticleSystem prefab, Vector3 position, Vector3 away)
    {
        if (prefab != null)
        {
            // 재생이 끝나면 스스로 사라진다(프리팹의 Stop Action = Destroy).
            Instantiate(prefab, position, Quaternion.LookRotation(away, Vector3.up)).Play();
        }
    }

    private void Clear()
    {
        if (_wreck != null)
        {
            Destroy(_wreck.gameObject);
        }

        _wreck = null;
        _flights = null;
        _hits = 0;
        _broken = false;
        enabled = false;
    }

    private void OnDestroy()
    {
        Clear();
    }

    private static float Range(System.Random random, float min, float max)
    {
        return min + (float)random.NextDouble() * (max - min);
    }

    // string.GetHashCode 는 실행마다 달라질 수 있어 피어끼리 조각 자리가 어긋난다.
    private static int StableHash(string text)
    {
        unchecked
        {
            int hash = 23;

            for (int i = 0; i < text.Length; i++)
            {
                hash = hash * 31 + text[i];
            }

            return hash;
        }
    }
}
