using UnityEngine;

/// <summary>
/// 옆벽 달리기 연출: 벽 반대쪽으로 화면(카메라)과 몸(모델)을 옆으로 기울인다. 발이 벽 쪽, 머리가 바깥쪽이 된다.
/// 보이는 것만 바꾼다 — 충돌·이동(CharacterController)은 그대로다. 모든 피어에서 <see cref="PlayerParkour.WallRunSide"/> 를 보고 돈다.
/// </summary>
[RequireComponent(typeof(PlayerParkour))]
public class WallRunTiltView : MonoBehaviour
{
    [Tooltip("기울일 카메라 축(CameraPivot). PlayerController 가 Camera 의 상하 회전을 쓰므로 그 부모를 돌린다")]
    [SerializeField] private Transform cameraPivot;

    [Tooltip("기울일 몸 모델(CheeseCatModel)")]
    [SerializeField] private Transform bodyModel;

    [Tooltip("화면 기울기(도)")]
    [SerializeField, Range(0f, 45f)] private float cameraTiltDegrees = 12f;

    [Tooltip("몸 기울기(도)")]
    [SerializeField, Range(0f, 60f)] private float bodyTiltDegrees = 25f;

    [Tooltip("기울기가 따라가는 빠르기(초당 비율). 클수록 빨리 기울고 빨리 돌아온다")]
    [SerializeField, Min(0.1f)] private float tiltSharpness = 10f;

    private PlayerParkour _parkour;
    private Quaternion _cameraBase;
    private Quaternion _bodyBase;
    private float _tilt; // -1 ~ 1. +1 = 오른쪽 벽(왼쪽으로 기울어짐)

    private void Awake()
    {
        _parkour = GetComponent<PlayerParkour>();

        if (cameraPivot != null)
        {
            _cameraBase = cameraPivot.localRotation;
        }

        if (bodyModel != null)
        {
            _bodyBase = bodyModel.localRotation;
        }
    }

    // Animator 가 몸을 갱신한 뒤에 덮어쓴다.
    private void LateUpdate()
    {
        float target = _parkour.Object != null && _parkour.Object.IsValid ? _parkour.WallRunSide : 0f;
        _tilt = Mathf.Lerp(_tilt, target, 1f - Mathf.Exp(-tiltSharpness * Time.deltaTime));

        // 플레이어 앞쪽 축을 기준으로 굴린다. +각도면 위쪽이 왼쪽으로 기운다.
        if (cameraPivot != null)
        {
            cameraPivot.localRotation = Quaternion.AngleAxis(_tilt * cameraTiltDegrees, Vector3.forward) * _cameraBase;
        }

        if (bodyModel != null)
        {
            bodyModel.localRotation = Quaternion.AngleAxis(_tilt * bodyTiltDegrees, Vector3.forward) * _bodyBase;
        }
    }
}
