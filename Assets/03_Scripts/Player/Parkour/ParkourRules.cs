using UnityEngine;

/// <summary>
/// 씬 단위 파쿠르 on/off 스위치. 씬에 하나 두고 인스펙터의 <see cref="parkourEnabled"/> 로 켜고 끈다.
/// 씬에 이 컴포넌트가 없으면 파쿠르는 켜진 상태다(기본값).
/// 씬 오브젝트라 모든 피어에서 같은 값으로 시작한다. 현재 용도: Tutorial_Scene 에서만 끈다.
/// </summary>
public class ParkourRules : MonoBehaviour
{
    [Tooltip("이 씬에서 파쿠르(벽 오르기·철봉 매달리기)를 허용할지")]
    [SerializeField] private bool parkourEnabled = true;

    /// <summary>현재 파쿠르 허용 여부. <see cref="PlayerParkour"/> 가 매 틱 확인한다.</summary>
    public static bool IsEnabled { get; private set; } = true;

    private void OnEnable() => IsEnabled = parkourEnabled;

    private void OnDisable() => IsEnabled = true;

    private void OnValidate()
    {
        if (Application.isPlaying && isActiveAndEnabled)
        {
            IsEnabled = parkourEnabled;
        }
    }

    // Domain Reload 를 끈 에디터에서도 플레이 시작 시 기본값으로 되돌린다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic() => IsEnabled = true;
}
