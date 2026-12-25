using UnityEngine;

/// <summary>
/// 금고가 열리는 연출: 몸체는 남고 앞문만 경첩을 축으로 젖혀진다.
/// <para>
/// 개봉 판정과 보상 생성은 <see cref="VaultChest"/> 가 한다. 이 뷰는 복제된 <see cref="VaultChest.IsOpened"/> 만 보고
/// 모든 피어에서 각자 재생한다. 늦게 들어온 참가자는 이미 열린 모습으로 시작한다.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Vault/Vault Door View")]
public sealed class VaultDoorView : MonoBehaviour
{
    [SerializeField] private VaultChest vault;

    [Tooltip("앞문. 피벗은 경첩 축")]
    [SerializeField] private Transform door;

    [Tooltip("돌림 손잡이. 문이 젖혀지기 전에 먼저 돈다. 없으면 비워 둔다")]
    [SerializeField] private Transform wheel;

    [Tooltip("다 열렸을 때 문의 회전(도). 부호가 여는 방향이다")]
    [SerializeField] private float openAngle = 112f;

    [Tooltip("금고 안 조명. 문이 젖혀지는 만큼 밝아지고, 닫혀 있을 때는 끈다(벽 밖으로 새지 않게). 없으면 비워 둔다")]
    [SerializeField] private Light insideLight;

    [SerializeField, Min(0f)] private float wheelSeconds = 0.6f;
    [SerializeField, Min(0.05f)] private float swingSeconds = 1.3f;

    private Quaternion _doorClosed;
    private Quaternion _wheelClosed;
    private float _lightIntensity;
    private float _elapsed;
    private bool _hasState;
    private bool _opened;

    private void Awake()
    {
        if (door != null)
        {
            _doorClosed = door.localRotation;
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
            door.localRotation = _doorClosed * Quaternion.AngleAxis(openAngle * eased, Vector3.up);
        }
    }
}
