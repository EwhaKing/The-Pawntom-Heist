using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 천장 덕트의 출입구(그릴). 탈 수 있는 캐릭터(<see cref="CanPlayerRide"/>)가 아래에서 겨누고 상호작용하면 덕트 안으로, 덕트 안에서 상호작용하면 아래로 내려온다.
/// <para>
/// 씬에 고정된 위치 정보일 뿐이다. 네트워크 오브젝트가 아니고 상태도 없다. 출입 판정과 이동은
/// <see cref="PlayerController"/> 가 네트워크 입력의 Interact 로 틱 안에서 하고, 대상은 각 피어가 자기 시뮬레이션 위치로
/// 직접 고른다(클라이언트가 그릴 번호를 보내지 않는다).
/// </para>
/// 오브젝트의 앞(Z)은 덕트가 뻗은 방향으로 둔다. 도착 자리가 막혔을 때 그 앞뒤부터 찾는다.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Gameplay/Vent Grille")]
public sealed class VentGrille : MonoBehaviour
{
    // 임시(2026-12-23 사용자 요청): 모든 캐릭터가 천장 덕트를 탄다.
    // 기획(GAME_DESIGN §3.2)대로 카오스 삼색 전용으로 되돌리려면 이 값만 false 로 바꾼다.
    private const bool EveryCatCanRide = true;

    private static readonly VentAccessRule RideRule = new VentAccessRule((int)CatType.CalicoCat, EveryCatCanRide);

    [Tooltip("이 그릴이 달린 덕트. 비우면 부모에서 찾는다")]
    [SerializeField] private VentDuct _duct;

    [Tooltip("그릴 바로 아래 방 바닥의 서는 점(바닥 표면 높이)")]
    [SerializeField] private Transform _floorPoint;

    [Tooltip("그릴 바로 위 덕트 안쪽 바닥의 서는 점(덕트 바닥 표면 높이)")]
    [SerializeField] private Transform _ductPoint;

    [Header("안내")]
    [SerializeField] private string _enterName = "환풍구 타기";
    [SerializeField] private string _exitName = "환풍구에서 내려가기";
    [SerializeField] private string _blockedMessage = "카오스 삼색만 지나갈 수 있는 좁은 환풍구입니다";

    private static readonly List<VentGrille> ActiveGrilles = new List<VentGrille>(8);

    /// <summary>이 플레이어가 천장 덕트를 탈 수 있는가(모든 피어에서 같은 네트워크 값으로 판정).</summary>
    public static bool CanPlayerRide(PlayerData player)
    {
        bool hasData = player != null && player.Object != null && player.Object.IsValid;
        return hasData && RideRule.CanPass((int)player.SelectedCatType);
    }

    /// <summary>쓸 수 있는 그릴이 씬에 하나라도 있는가.</summary>
    public static bool Any
    {
        get { return ActiveGrilles.Count > 0; }
    }

    /// <summary>내 플레이어가 탈 수 없는 캐릭터로 겨누고 있는 그릴. 없으면 null.</summary>
    public static VentGrille LocalBlocked { get; private set; }

    /// <summary><see cref="LocalBlocked"/> 가 바뀌었다(표시용, 이 피어에서만).</summary>
    public static event System.Action LocalBlockedChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveGrilles.Clear();
        LocalBlocked = null;
        LocalBlockedChanged = null;
    }

    public VentDuct Duct
    {
        get { return _duct; }
    }

    public Vector3 FloorPoint
    {
        get { return _floorPoint.position; }
    }

    public Vector3 DuctPoint
    {
        get { return _ductPoint.position; }
    }

    /// <summary>아래에서 겨누는 점.</summary>
    public Vector3 AimPoint
    {
        get { return transform.position; }
    }

    public float Yaw
    {
        get { return LevelLayoutIds.Yaw(transform); }
    }

    public string BlockedMessage
    {
        get { return _blockedMessage; }
    }

    public string PromptName(VentUse use)
    {
        return use == VentUse.Exit ? _exitName : _enterName;
    }

    private void Awake()
    {
        if (_duct == null)
        {
            _duct = GetComponentInParent<VentDuct>();
        }
    }

    private void OnEnable()
    {
        if (_floorPoint == null || _ductPoint == null)
        {
            Debug.LogError("[VentGrille] Floor Point 와 Duct Point 를 모두 지정해야 쓸 수 있습니다: " + name, this);
            return;
        }

        if (!ActiveGrilles.Contains(this))
        {
            ActiveGrilles.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveGrilles.Remove(this);

        if (LocalBlocked == this)
        {
            SetLocalBlocked(null);
        }
    }

    /// <summary>이 자세로 쓸 수 있는 가장 알맞은 그릴. 벽에 가렸는지는 부르는 쪽이 확인한다.</summary>
    public static VentGrille Find(Vector3 feet, Vector3 eye, Vector3 look, bool loose, out VentUse use)
    {
        VentGrille best = null;
        float bestScore = float.MaxValue;
        use = VentUse.None;

        StageVector feetPoint = LevelLayoutData.ToStage(feet);
        StageVector eyePoint = LevelLayoutData.ToStage(eye);
        StageVector lookDirection = LevelLayoutData.ToStage(look);

        for (int i = 0; i < ActiveGrilles.Count; i++)
        {
            VentGrille grille = ActiveGrilles[i];

            // 덕트 안(내려가기)이 먼저다. 덕트와 방 바닥은 높이가 달라 한 자세에서 둘 다 되는 일은 없다.
            if (VentTravelRule.TryScoreExit(feetPoint, LevelLayoutData.ToStage(grille.DuctPoint), loose, out float exitScore))
            {
                if (use != VentUse.Exit || exitScore < bestScore)
                {
                    best = grille;
                    bestScore = exitScore;
                    use = VentUse.Exit;
                }

                continue;
            }

            if (use != VentUse.Exit &&
                VentTravelRule.TryScoreEnter(feetPoint, eyePoint, lookDirection, LevelLayoutData.ToStage(grille.FloorPoint),
                    LevelLayoutData.ToStage(grille.AimPoint), loose, out float enterScore) &&
                enterScore < bestScore)
            {
                best = grille;
                bestScore = enterScore;
                use = VentUse.Enter;
            }
        }

        return best;
    }

    /// <summary>내 플레이어의 막힘 안내를 켜거나(그릴) 끈다(null). 같은 값이면 아무 일도 하지 않는다.</summary>
    public static void SetLocalBlocked(VentGrille grille)
    {
        if (ReferenceEquals(LocalBlocked, grille))
        {
            return;
        }

        LocalBlocked = grille;
        LocalBlockedChanged?.Invoke();
    }

    private void OnDrawGizmos()
    {
        if (_floorPoint == null || _ductPoint == null)
        {
            return;
        }

        Gizmos.color = new Color(0.95f, 0.6f, 0.2f, 0.9f);
        Gizmos.DrawLine(_floorPoint.position, _ductPoint.position);
        Gizmos.DrawWireSphere(_floorPoint.position, 0.15f);
        Gizmos.DrawWireSphere(_ductPoint.position, 0.15f);
        Gizmos.DrawRay(_ductPoint.position, transform.forward);
    }
}
