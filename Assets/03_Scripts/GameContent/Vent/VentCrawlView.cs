using UnityEngine;

/// <summary>
/// 덕트 안에서 기는 모습(보이는 것만): 카메라 축을 낮추고 몸 모델을 덕트 높이에 맞게 줄인다. 충돌체는 <see cref="VentTraveler"/> 가 바꾼다.
/// <see cref="PlayerController"/> 가 하나씩 갖고 Render 에서 부른다. 모든 피어가 복제된 이동 단계만 보고 같은 모습을 낸다. GC 할당이 없다.
/// </summary>
public sealed class VentCrawlView
{
    private const float EyeAboveDuctFloor = 0.55f; // 덕트 바닥에서 눈까지(m). 안쪽 높이 1.05m 의 가운데쯤
    private const float ModelScale = 0.58f;        // 키 약 1.5m 인 모델이 덕트 천장을 뚫지 않는 크기
    private const float BlendSeconds = 0.35f;

    private readonly Transform _cameraPivot;
    private readonly Transform _model;
    private readonly float _standingPivotY;
    private readonly float _crawlPivotY;
    private readonly Vector3 _standingModelScale;
    private float _blend;

    /// <param name="cameraPivot">카메라의 부모. 카메라 자신은 피격 흔들림이 쓰므로 부모를 옮긴다. 없으면 null.</param>
    /// <param name="model">발이 원점인 몸 모델. 없으면 null.</param>
    /// <param name="eyeAboveFloor">서 있을 때 바닥에서 눈까지의 높이(m).</param>
    public VentCrawlView(Transform cameraPivot, Transform model, float eyeAboveFloor)
    {
        _cameraPivot = cameraPivot;
        _model = model;

        if (cameraPivot != null)
        {
            float parentScale = cameraPivot.parent != null ? Mathf.Max(0.0001f, cameraPivot.parent.lossyScale.y) : 1f;
            _standingPivotY = cameraPivot.localPosition.y;
            _crawlPivotY = _standingPivotY - Mathf.Max(0f, eyeAboveFloor - EyeAboveDuctFloor) / parentScale;
        }

        if (model != null)
        {
            _standingModelScale = model.localScale;
        }
    }

    public void Tick(bool crawling, float deltaTime)
    {
        float target = crawling ? 1f : 0f;

        if (_blend == target)
        {
            return;
        }

        _blend = Mathf.MoveTowards(_blend, target, deltaTime / BlendSeconds);
        float t = Mathf.SmoothStep(0f, 1f, _blend);

        if (_cameraPivot != null)
        {
            Vector3 position = _cameraPivot.localPosition;
            position.y = Mathf.Lerp(_standingPivotY, _crawlPivotY, t);
            _cameraPivot.localPosition = position;
        }

        if (_model != null)
        {
            _model.localScale = _standingModelScale * Mathf.Lerp(1f, ModelScale, t);
        }
    }
}
