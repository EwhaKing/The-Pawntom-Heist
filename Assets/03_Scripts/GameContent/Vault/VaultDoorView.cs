using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 금고가 열리는 연출: 몸체는 남고 앞문만 경첩을 축으로 바깥쪽으로 젖혀진다.
/// <para>
/// 개봉 판정과 보상 생성은 <see cref="VaultChest"/> 가 한다. 이 뷰는 복제된 <see cref="VaultChest.IsOpened"/> 만 보고
/// 모든 피어에서 각자 재생한다. 늦게 들어온 참가자는 이미 열린 모습으로 시작한다.
/// </para>
/// <para>
/// 문은 단단하다. 도는 동안 그 자리에 선 고양이는 문이 닿기 전에 뒤로 물러나고(<see cref="TryStepBack"/>, 이동은
/// PlayerController 가 한다), 다 열린 뒤에는 플레이어와 적 모두 문을 돌아서 지나간다.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Vault/Vault Door View")]
public sealed class VaultDoorView : MonoBehaviour
{
    private const float StepBackSpeed = 2.4f;   // m/s. 손잡이가 도는 동안 문 반경 밖으로 나갈 수 있는 빠르기
    private const float StepBackRampSeconds = 0.25f;

    // 열리고 있는 문. 평소에는 비어 있어 매 틱 물어봐도 비용이 없다.
    private static readonly List<VaultDoorView> Swinging = new List<VaultDoorView>(2);

    [SerializeField] private VaultChest vault;

    [Tooltip("앞문. 피벗은 경첩 축")]
    [SerializeField] private Transform door;

    [Tooltip("문짝의 충돌체(앞문의 자식). 문이 뻗은 방향과 길이를 여기서 얻는다")]
    [SerializeField] private BoxCollider leaf;

    [Tooltip("다 열린 문을 적이 돌아가게 하는 내비 장애물. 없으면 비워 둔다")]
    [SerializeField] private NavMeshObstacle openLeaf;

    [Tooltip("돌림 손잡이. 문이 젖혀지기 전에 먼저 돈다. 없으면 비워 둔다")]
    [SerializeField] private Transform wheel;

    [Tooltip("문이 젖혀지는 각도(도). 경첩이 어느 쪽에 있든 언제나 금고 바깥쪽으로 열린다")]
    [SerializeField, Range(60f, 170f)] private float openAngle = 112f;

    [Tooltip("금고 안 조명. 문이 젖혀지는 만큼 밝아지고, 닫혀 있을 때는 끈다(벽 밖으로 새지 않게). 없으면 비워 둔다")]
    [SerializeField] private Light insideLight;

    [SerializeField, Min(0f)] private float wheelSeconds = 0.6f;
    [SerializeField, Min(0.05f)] private float swingSeconds = 1.3f;

    private Quaternion _doorClosed;
    private Quaternion _wheelClosed;
    private Vector3 _along;      // 닫힌 문이 경첩에서 뻗은 방향(월드, 수평)
    private Vector3 _front;      // 문이 열리는 쪽(월드, 수평)
    private float _leafLength;
    private float _outward;      // 바깥으로 여는 회전 방향(+1 또는 -1)
    private float _angle;
    private float _lightIntensity;
    private float _elapsed;
    private bool _hasState;
    private bool _opened;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Swinging.Clear();
    }

    /// <summary>
    /// 열리는 금고 문이 지나갈 자리에 선 몸이 이번 틱에 물러날 거리. 물러날 필요가 없으면 false.
    /// </summary>
    /// <param name="velocity">몸의 지금 속도. 문 쪽으로 걸어오고 있으면 그만큼 더 밀어 문을 뚫지 못하게 한다.</param>
    public static bool TryStepBack(Vector3 body, float bodyRadius, Vector3 velocity, float deltaSeconds, out Vector3 step)
    {
        step = Vector3.zero;

        for (int i = 0; i < Swinging.Count; i++)
        {
            VaultDoorView view = Swinging[i];

            if (!SwingDoorRule.TryStepBack(view.Shape(), LevelLayoutData.ToStage(body), bodyRadius,
                    out StageVector way, out float distance))
            {
                continue;
            }

            Vector3 back = LevelLayoutData.ToUnity(way);
            float speed = StepBackSpeed * Mathf.SmoothStep(0f, 1f, view._elapsed / StepBackRampSeconds)
                + Mathf.Max(0f, -Vector3.Dot(velocity, back));
            step = back * Mathf.Min(distance, speed * deltaSeconds);
            return true;
        }

        return false;
    }

    private void Awake()
    {
        if (door != null)
        {
            _doorClosed = door.localRotation;
            MeasureLeaf();
        }

        if (wheel != null)
        {
            _wheelClosed = wheel.localRotation;
        }

        if (insideLight != null)
        {
            _lightIntensity = insideLight.intensity;
            insideLight.enabled = false;
        }

        if (openLeaf != null)
        {
            openLeaf.enabled = false;
        }
    }

    private void OnDisable()
    {
        Swinging.Remove(this);
    }

    // 문이 뻗은 방향과 금고의 정면에서 여는 방향을 정한다. 각도의 부호로 정하면 경첩이 반대쪽인 금고에서 문이 안으로 열린다.
    private void MeasureLeaf()
    {
        _front = Flat(transform.forward);
        Vector3 reach = leaf != null ? door.TransformPoint(FarEdge()) - door.position : -transform.right;
        reach -= _front * Vector3.Dot(reach, _front);
        _along = Flat(reach);
        _leafLength = Mathf.Abs(Vector3.Dot(reach, _along));
        _outward = Vector3.Dot(Vector3.Cross(Vector3.up, _along), _front) >= 0f ? 1f : -1f;
    }

    // 경첩에서 가장 먼 문 끝(앞문 로컬 좌표).
    private Vector3 FarEdge()
    {
        Vector3 center = door.InverseTransformPoint(leaf.transform.TransformPoint(leaf.center));
        float half = Mathf.Abs(door.InverseTransformVector(leaf.transform.TransformVector(Vector3.right * leaf.size.x)).x) * 0.5f;
        return new Vector3(center.x + Mathf.Sign(center.x) * half, 0f, 0f);
    }

    private static Vector3 Flat(Vector3 direction)
    {
        direction.y = 0f;
        return direction.normalized;
    }

    private SwingDoor Shape()
    {
        return new SwingDoor(LevelLayoutData.ToStage(door.position), LevelLayoutData.ToStage(_along),
            LevelLayoutData.ToStage(_front), _leafLength, _angle, openAngle);
    }

    private void Update()
    {
        if (vault == null || vault.Object == null || !vault.Object.IsValid)
        {
            return;
        }

        bool opened = vault.IsOpened;
        float total = wheelSeconds + swingSeconds;

        if (!_hasState)
        {
            _hasState = true;
            _opened = opened;
            _elapsed = opened ? total : 0f;
            Apply();
            return;
        }

        if (opened != _opened)
        {
            // 다시 닫히는 것은 체크포인트 복원뿐이라 연출 없이 바로 닫는다.
            _opened = opened;
            _elapsed = 0f;
            Apply();
        }

        if (_opened && _elapsed < total)
        {
            _elapsed = Mathf.Min(total, _elapsed + Time.deltaTime);
            Apply();
        }
    }

    private void Apply()
    {
        if (wheel != null)
        {
            float turn = wheelSeconds > 0f ? Mathf.Clamp01(_elapsed / wheelSeconds) : (_opened ? 1f : 0f);
            wheel.localRotation = _wheelClosed * Quaternion.AngleAxis(Mathf.SmoothStep(0f, 270f, turn), Vector3.forward);
        }

        float swing = Mathf.Clamp01((_elapsed - wheelSeconds) / swingSeconds);

        if (insideLight != null)
        {
            insideLight.enabled = swing > 0f;
            insideLight.intensity = _lightIntensity * Mathf.SmoothStep(0f, 1f, swing * 2f);
        }

        if (door != null)
        {
            // 무거운 문: 천천히 밀리기 시작해 끝에서 부드럽게 멈춘다.
            float eased = swing * swing * swing * (swing * (swing * 6f - 15f) + 10f);
            _angle = openAngle * eased;
            door.localRotation = _doorClosed * Quaternion.AngleAxis(_angle * _outward, Vector3.up);
        }

        bool settled = !_opened || swing >= 1f;
        Swinging.Remove(this);

        if (!settled && door != null && leaf != null)
        {
            Swinging.Add(this);
        }

        if (openLeaf != null)
        {
            openLeaf.enabled = _opened && swing >= 1f;
        }
    }
}
