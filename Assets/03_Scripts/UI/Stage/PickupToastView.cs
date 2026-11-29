using Pawntom.Network;
using Pawntom.Settings;
using TMPro;
using UnityEngine;

/// <summary>
/// 줍기 거절 토스트(화면 중앙 아래). <see cref="PlayerInteraction.PickupRejected"/> 는 요청한 피어에서만 온다.
/// 같은 사유 연타는 문구를 다시 만들지 않고 유지 시간만 갱신한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PickupToastView : MonoBehaviour
{
    private CanvasGroup _group;
    private TextMeshProUGUI _text;
    private PickupFeedback _lastReason = PickupFeedback.Accepted;
    private float _hideAt;

    public void Build(RuntimeUIFactory factory, Transform parent)
    {
        RectTransform root = factory.CreateRect("PickupToast", parent);
        RuntimeUIFactory.Place(root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), StageHudTheme.PickupToastPosition, new Vector2(1200f, 60f));
        _group = root.gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        _text = StageHudText.Create(factory, "Message", root, StageHudTheme.HintFontSize, StageHudTheme.NoticeColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Stretch(_text.rectTransform);
    }

    private void OnEnable()
    {
        PlayerInteraction.PickupRejected += HandleRejected;
    }

    private void OnDisable()
    {
        PlayerInteraction.PickupRejected -= HandleRejected;
    }

    private void HandleRejected(PickupFeedback reason)
    {
        if (_text == null || !PickupFeedbackRule.IsRejection(reason))
        {
            return;
        }

        if (reason != _lastReason)
        {
            _lastReason = reason;
            _text.text = PickupToastText.For(reason.ToString());
        }

        _hideAt = Time.unscaledTime + PickupToastText.HoldSeconds;
        _group.alpha = 1f;
    }

    private void Update()
    {
        if (_group == null || _group.alpha <= 0f)
        {
            return;
        }

        if (Time.unscaledTime < _hideAt)
        {
            return;
        }

        _group.alpha = Mathf.MoveTowards(_group.alpha, 0f, Time.unscaledDeltaTime / StageHudTheme.HintFadeSeconds);

        if (_group.alpha <= 0f)
        {
            // 같은 사유가 다시 와도 문구를 다시 채우게 한다(숨은 동안 다른 뷰가 건드릴 일은 없지만 상태를 단순하게).
            _lastReason = PickupFeedback.Accepted;
        }
    }
}
