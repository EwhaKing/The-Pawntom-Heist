using TMPro;
using UnityEngine;

/// <summary>
/// 환풍구 막힘 안내. 카오스 삼색이 아닌 내 플레이어가 바닥 환풍구 앞에서 막히거나(<see cref="VentPassage"/>)
/// 천장 그릴을 겨누면(<see cref="VentGrille"/>) 그쪽의 안내 문구를 띄우고, 벗어나면 사라진다. 로컬 정적 이벤트만 구독한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class VentBlockedHintView : MonoBehaviour
{
    private CanvasGroup _group;
    private TextMeshProUGUI _text;
    private string _lastMessage;
    private float _targetAlpha;

    public void Build(RuntimeUIFactory factory, Transform parent)
    {
        RectTransform root = factory.CreateRect("VentBlockedHint", parent);
        RuntimeUIFactory.Place(root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), StageHudTheme.HintPosition, new Vector2(1200f, 60f));
        _group = root.gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        _text = StageHudText.Create(factory, "Message", root, StageHudTheme.HintFontSize, StageHudTheme.NoticeColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Stretch(_text.rectTransform);

        // 만들어진 시점에 이미 막혀 있으면 바로 보인다.
        Refresh();
    }

    private void OnEnable()
    {
        VentPassage.LocalPlayerBlocked += HandlePassageChanged;
        VentPassage.LocalPlayerBlockCleared += HandlePassageChanged;
        VentGrille.LocalBlockedChanged += Refresh;
    }

    private void OnDisable()
    {
        VentPassage.LocalPlayerBlocked -= HandlePassageChanged;
        VentPassage.LocalPlayerBlockCleared -= HandlePassageChanged;
        VentGrille.LocalBlockedChanged -= Refresh;
    }

    private void HandlePassageChanged(VentPassage passage)
    {
        Refresh();
    }

    // 이벤트가 온 쪽이 아니라 지금 막혀 있는 쪽을 본다(한 환풍구의 해제가 다른 환풍구의 안내를 지우지 않게).
    private void Refresh()
    {
        string message = VentGrille.LocalBlocked != null ? VentGrille.LocalBlocked.BlockedMessage
            : VentPassage.LocalBlockedPassage != null ? VentPassage.LocalBlockedPassage.BlockedMessage
            : null;

        if (string.IsNullOrEmpty(message))
        {
            _targetAlpha = 0f; // 글자는 흐려지는 동안 남겨 둔다
            return;
        }

        if (message != _lastMessage)
        {
            _lastMessage = message;
            _text.text = message;
        }

        _targetAlpha = 1f;
    }

    private void Update()
    {
        _group.alpha = Mathf.MoveTowards(_group.alpha, _targetAlpha, Time.unscaledDeltaTime / StageHudTheme.HintFadeSeconds);
    }
}
