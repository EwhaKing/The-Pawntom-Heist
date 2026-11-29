using Pawntom.Network;
using Pawntom.Settings;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Map_Scene 결과 화면(작전 성공/실패 + 정산 + 로비로 버튼). 디자인 미기획이라 Stage HUD 테마의 임시 모양이다.
/// <see cref="RuleManager.StageResultReady"/> 와 생성 시점의 <see cref="RuleManager.TryGetResult"/> 둘 다 받되 한 번만 보인다.
/// 실패는 쓰러짐·관전 연출을 가리지 않게 늦게 띄운다. 보이는 동안 <see cref="GameplayInputBlocker"/> 로 커서를 푼다.
/// 게임 상태는 바꾸지 않고 <see cref="RuleManager.RequestReturnToLobby"/> 만 부른다.
/// </summary>
[DisallowMultipleComponent]
public sealed class StageResultView : MonoBehaviour
{
    private const int RowSlots = StageResultSnapshot.MaxRows;

    private CanvasGroup _group;
    private TextMeshProUGUI _title;
    private TextMeshProUGUI _notice;
    private Image _edge;
    private readonly TextMeshProUGUI[] _rows = new TextMeshProUGUI[RowSlots];
    private TextMeshProUGUI _empty;
    private TextMeshProUGUI _base;
    private TextMeshProUGUI _bonus;
    private TextMeshProUGUI _final;
    private TextMeshProUGUI _survivors;
    private TextMeshProUGUI _clientHint;
    private Button _button;
    private TextMeshProUGUI _buttonLabel;

    private bool _built;
    private bool _received;      // 결과를 한 번이라도 받았다(이벤트·조회 중 먼저 온 것)
    private bool _populated;     // 화면 내용을 채웠다
    private bool _shown;         // 보이는 중(커서 해제 중)
    private bool _returning;
    private StageResultSnapshot _snapshot;
    private float _revealAt;

    // 화면이 뜬 직후의 키 입력은 받지 않는다(달리던 손이 그대로 눌러 호스트가 의도 없이 전원을 로비로 보내지 않게).
    private const float KeyAcceptDelaySeconds = 0.6f;
    private float _keyAcceptAt;

    public bool IsShown
    {
        get { return _shown; }
    }

    public void Build(RuntimeUIFactory factory, Transform parent)
    {
        RectTransform root = factory.CreateRect("StageResult", parent);
        RuntimeUIFactory.Stretch(root);
        _group = root.gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        Image dim = factory.CreateImage("Dim", root, StageHudTheme.ResultDimColor);
        RuntimeUIFactory.Stretch(dim.rectTransform);
        dim.raycastTarget = true; // 뒤쪽(HUD·월드) 클릭을 막는다

        RectTransform panel = factory.CreateRect("Panel", root);
        RuntimeUIFactory.Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, StageHudTheme.ResultPanelSize);

        Image background = factory.CreateImage("Background", panel, StageHudTheme.ResultPanelColor);
        RuntimeUIFactory.Stretch(background.rectTransform);

        _edge = factory.CreateImage("Edge", panel, StageHudTheme.SuccessColor);
        RuntimeUIFactory.Place(_edge.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(StageHudTheme.ResultPanelSize.x, 6f));

        _title = StageHudText.Create(factory, "Title", panel, StageHudTheme.ResultTitleFontSize, StageHudTheme.SuccessColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Place(_title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -36f), new Vector2(680f, 76f));

        _notice = StageHudText.Create(factory, "Notice", panel, StageHudTheme.ResultSummaryFontSize, StageHudTheme.ResultMutedColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Place(_notice.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(680f, 40f));

        for (int i = 0; i < RowSlots; i++)
        {
            _rows[i] = StageHudText.Create(factory, "Row" + i, panel, StageHudTheme.ResultRowFontSize, StageHudTheme.TextColor, TextAlignmentOptions.Center);
            RuntimeUIFactory.Place(_rows[i].rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -176f - i * 48f), new Vector2(680f, 42f));
        }

        _empty = StageHudText.Create(factory, "Empty", panel, StageHudTheme.ResultSummaryFontSize, StageHudTheme.ResultMutedColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Place(_empty.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(680f, 42f));
        _empty.text = StageResultText.EmptyLoot;

        Image divider = factory.CreateImage("Divider", panel, StageHudTheme.ResultDividerColor);
        RuntimeUIFactory.Place(divider.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -384f), new Vector2(620f, 2f));

        _base = StageHudText.Create(factory, "Base", panel, StageHudTheme.ResultSummaryFontSize, StageHudTheme.TextColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Place(_base.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -404f), new Vector2(680f, 38f));

        _bonus = StageHudText.Create(factory, "Bonus", panel, StageHudTheme.ResultSummaryFontSize, StageHudTheme.ResultMutedColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Place(_bonus.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -446f), new Vector2(680f, 38f));

        _final = StageHudText.Create(factory, "Final", panel, StageHudTheme.ResultFinalFontSize, StageHudTheme.NoticeColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Place(_final.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -492f), new Vector2(680f, 64f));

        _survivors = StageHudText.Create(factory, "Survivors", panel, StageHudTheme.ResultSummaryFontSize, StageHudTheme.ResultMutedColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Place(_survivors.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -562f), new Vector2(680f, 38f));

        _button = OptionsWidgets.CreateButton(factory, "ReturnButton", panel, StageResultText.ClientButton, StageHudTheme.ResultButtonFontSize, HandleReturnClicked, out _buttonLabel);
        RuntimeUIFactory.Place((RectTransform)_button.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(320f, 64f));

        _clientHint = StageHudText.Create(factory, "ClientHint", panel, 22f, StageHudTheme.ResultMutedColor, TextAlignmentOptions.Center);
        RuntimeUIFactory.Place(_clientHint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 96f), new Vector2(680f, 30f));
        _clientHint.text = StageResultText.ClientHint;

        _built = true;

        // 이미 결과가 나온 뒤에 만들어진 경우.
        RuleManager rules = RuleManager.Instance;
        StageResultSnapshot existing;

        if (rules != null && rules.TryGetResult(out existing))
        {
            Receive(existing);
        }
    }

    private void OnEnable()
    {
        RuleManager.StageResultReady += Receive;
    }

    private void OnDisable()
    {
        RuleManager.StageResultReady -= Receive;
    }

    private void OnDestroy()
    {
        if (_shown)
        {
            // 씬이 내려가는 중이다. 커서는 다음 씬(로비)이 정하므로 건드리지 않고 소유만 지운다(GameMenuHost 와 같은 방식).
            GameplayInputBlocker.Forget(this);
        }
    }

    private void Receive(StageResultSnapshot snapshot)
    {
        // 이벤트와 조회가 둘 다 와도 한 번만.
        if (_received || !snapshot.IsDecided)
        {
            return;
        }

        _received = true;
        _snapshot = snapshot;
        _revealAt = Time.unscaledTime + StageResultText.RevealDelay(snapshot.IsSuccess);
    }

    private void Update()
    {
        if (!_built || !_received)
        {
            return;
        }

        if (!_shown)
        {
            if (Time.unscaledTime < _revealAt)
            {
                return;
            }

            Show();
        }

        if (_group.alpha < 1f)
        {
            _group.alpha = Mathf.MoveTowards(_group.alpha, 1f, Time.unscaledDeltaTime / StageHudTheme.ResultFadeSeconds);
        }

        // 다른 코드가 커서를 다시 잠갔으면 푼다.
        GameplayInputBlocker.EnsureCursorFree();

        // Space 는 점프·달리기와 겹쳐 받지 않는다. Enter 만, 화면이 뜨고 잠시 뒤부터.
        if (!_returning && Time.unscaledTime >= _keyAcceptAt)
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
            {
                HandleReturnClicked();
            }
        }
    }

    private void Show()
    {
        _shown = true;
        _keyAcceptAt = Time.unscaledTime + KeyAcceptDelaySeconds;

        if (!_populated)
        {
            Populate();
        }

        EnsureEventSystem();
        GameplayInputBlocker.Acquire(this);
        _group.blocksRaycasts = true;
        _group.interactable = true;
    }

    private void Populate()
    {
        _populated = true;
        StageResultSnapshot result = _snapshot;
        bool success = result.IsSuccess;

        Color accent = success ? StageHudTheme.SuccessColor : StageHudTheme.DangerColor;
        _edge.color = accent;
        _title.color = accent;
        _title.text = StageResultText.Title(success);

        int rowCount = success ? result.RowCount : 0;

        for (int i = 0; i < RowSlots; i++)
        {
            bool used = i < rowCount;
            _rows[i].gameObject.SetActive(used);

            if (used)
            {
                _rows[i].text = BuildRowText(result.GetRow(i));
            }
        }

        _empty.gameObject.SetActive(success && rowCount == 0);
        _notice.text = success ? string.Empty : StageResultText.FailureNotice;
        _notice.gameObject.SetActive(!success);
        _notice.color = StageHudTheme.DangerColor;

        _base.gameObject.SetActive(success);
        _bonus.gameObject.SetActive(success);
        _base.text = StageResultText.BaseTotalText(result.BaseTotal);
        _bonus.text = StageResultText.BonusText(result.BonusApplied);
        _bonus.color = result.BonusApplied ? StageHudTheme.SuccessColor : StageHudTheme.ResultMutedColor;

        _final.text = StageResultText.FinalTotalText(success ? result.FinalTotal : 0);
        _survivors.text = StageResultText.SurvivorText(result.AlivePlayers, result.SpawnedPlayers);

        bool host = IsHost();
        _buttonLabel.text = host ? StageResultText.HostButton : StageResultText.ClientButton;
        _clientHint.gameObject.SetActive(!host);
    }

    private static string BuildRowText(StageResultRow row)
    {
        if (row.IsRest)
        {
            return StageResultText.RestRowText(row.Count, row.Value);
        }

        string name = null;
        ItemDatabase database = ItemDatabase.Instance;

        if (database != null)
        {
            ItemData data = database.GetItemData(row.ItemId);

            if (data != null)
            {
                name = data.itemName;
            }
        }

        if (string.IsNullOrEmpty(name))
        {
            name = StageResultText.UnknownItemName(row.ItemId);
        }

        return StageResultText.RowText(name, row.Count, row.Value);
    }

    private static bool IsHost()
    {
        NetworkManager network = NetworkManager.Instance;
        return network != null && network.Runner != null && network.Runner.IsServer;
    }

    private void HandleReturnClicked()
    {
        if (_returning || !_shown)
        {
            return;
        }

        RuleManager rules = RuleManager.Instance;

        if (rules == null)
        {
            return;
        }

        _returning = true;
        _button.interactable = false;
        _buttonLabel.text = StageResultText.ReturningButton;
        rules.RequestReturnToLobby();
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null)
        {
            return;
        }

        GameObject go = new GameObject("EventSystem (StageResultView)");
        go.AddComponent<EventSystem>();
        go.AddComponent<InputSystemUIInputModule>();
    }
}
