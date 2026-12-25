using UnityEngine;

/// <summary>
/// MinimapCameraFollow
///
/// 담당:
/// - 미니맵 카메라가 로컬 플레이어의 위치를 따라가게 함
/// - 카메라는 항상 위에서 아래를 내려다봄
/// - 북쪽 고정 방식이므로 카메라 회전은 고정
///
/// 사용 위치:
/// - Map_Scene의 MinimapCamera 오브젝트
/// </summary>
public class MinimapCameraFollow : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Transform target;

    [Header("Camera Settings")]
    [SerializeField] private float height = 30f;

    // 미니맵 가운데에서 가장자리까지 보이는 거리(m). 튜토리얼·맵 씬이 같은 축척이 되도록 여기서만 정한다.
    private const float ViewRadius = 8f;

    private void Awake()
    {
        Camera cam = GetComponent<Camera>();

        if (cam != null)
        {
            cam.orthographic = true;
            cam.orthographicSize = ViewRadius;
        }
    }

    /// <summary>
    /// 미니맵 카메라가 따라갈 대상을 설정
    /// 로컬 플레이어가 Spawn된 후 호출
    /// </summary>
    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
    }

    private void LateUpdate()
    {
        if (target == null)
            return;

        transform.position = new Vector3(
            target.position.x,
            target.position.y + height,
            target.position.z
        );

        transform.rotation = Quaternion.Euler(90f, 0f, 0f);
    }
}
