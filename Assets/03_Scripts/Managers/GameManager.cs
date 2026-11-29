using UnityEngine;
using System;
using System.Collections;
using System.Threading.Tasks;
using Fusion;
using UnityEngine.SceneManagement;

public enum GameState
{
    Lobby, // 로비 UI 상태, 네트워크 접속 이전 상태
    Loading, // Fusion에 연결되기 위한 상태 (로딩 중 UI가 띄워지는 단계)
    Ready, // 방 입장 완료, 플레이어들이 게임 시작을 기다리는 상태
    InGame, // 실제 게임 진행 중
    Result // 게임 결과 화면

    //TODO : 기획에 따라 추가하기
}

/// <summary>
/// 게임 상태와 게임 시작 조건을 관리하고 네트워크 이벤트를 상태로 반영합니다.
/// </summary>
public class GameManager : PawntomSingleton<GameManager>
{
    private bool _isReturningToLobby;
    private bool _isConnected;

    // 정식 맵 결과(EscapeSuccess(snapshot)/MissionFailed) 뒤 게임플레이 입력을 계속 막는다. 세션이 끝나면 푼다.
    private bool _blockGameplayForResult;
    public string ConnectionMessage { get; private set; }
    public bool CanConnect => !_isReturningToLobby && CurrentState == GameState.Lobby;

    public void DismissConnectionMessage() => ConnectionMessage = null;

    public GameState CurrentState { get; private set; } = GameState.Lobby; //초기 상태 : Lobby 상태

    /// <summary>
    /// 탈출구가 열렸는지 여부
    /// 
    /// **NetworkBehaviour가 아니기에 [Networked]로 동기화되지는 않음
    /// </summary>
    public bool IsEscapeUnlocked { get; private set; } = false;

    /// <summary>
    /// 게임 상태가 변경될 때 호출되는 이벤트. 이전 상태와 새로운 상태를 함께 전달함.
    /// </summary>
    public static event Action<GameState, GameState> OnStateChanged;

    private void ChangeState(GameState newState)
    {
        Debug.Log($"GameState -> {newState}");

        if (CurrentState == newState) return;

        GameState previousState = CurrentState;
        CurrentState = newState;
        Debug.Log($"[GameManager] 게임 상태가 변경되었습니다: {previousState} -> {newState}");

        // 상태 바뀌었다는 신호
        OnStateChanged?.Invoke(previousState, CurrentState);
    }

    /// <summary>
    /// 네트워크에 접속하기 전 로비 상태로 진입합니다.
    /// </summary>
    public void EnterLobby()
    {
        ChangeState(GameState.Lobby);
    }

    /// <summary>
    /// 네트워크 접속 또는 씬 로딩 상태로 진입합니다.
    /// </summary>
    public void EnterLoading()
    {
        ChangeState(GameState.Loading);
    }

    /// <summary>
    /// 방 입장이 완료되고 게임 시작을 기다리는 상태로 진입합니다.
    /// </summary>
    public void EnterReady()
    {
        ChangeState(GameState.Ready);
    }

    /// <summary>
    /// 실제 게임 플레이 상태로 진입합니다.
    /// </summary>
    public void EnterInGame()
    {
        ChangeState(GameState.InGame);
    }

    /// <summary>
    /// 게임 결과 상태로 진입합니다.
    /// </summary>
    public void EnterResult()
    {
        ChangeState(GameState.Result);
    }

    /// <summary>프레임 상한. 모니터 주사율이 높아도 이 이상은 그리지 않는다.</summary>
    private const int TargetFrameRate = 120;

    protected override void Awake()
    {
        base.Awake();
        if (Instance != this) return;

        // vSync 가 꺼져 있어 프레임 제한이 없으면 GPU 가 한계까지 돌아 발열·프레임 흔들림이 커진다.
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFrameRate;

        NetworkManager.ConnectionStarted += HandleConnectionStarted;
        NetworkManager.ConnectionSucceeded += HandleConnectionSucceeded;
        NetworkManager.SessionEnding += HandleSessionEnding;
        NetworkManager.SessionEnded += HandleSessionEnded;
        NetworkManager.SceneLoadStarted += EnterLoading;
        NetworkManager.SceneLoadCompleted += HandleSceneLoadCompleted;
    }

    private void OnDestroy()
    {
        NetworkManager.ConnectionStarted -= HandleConnectionStarted;
        NetworkManager.ConnectionSucceeded -= HandleConnectionSucceeded;
        NetworkManager.SessionEnding -= HandleSessionEnding;
        NetworkManager.SessionEnded -= HandleSessionEnded;
        NetworkManager.SceneLoadStarted -= EnterLoading;
        NetworkManager.SceneLoadCompleted -= HandleSceneLoadCompleted;
    }

    private void HandleSceneLoadCompleted(string sceneName)
    {
        if (_isReturningToLobby) return;

        if (sceneName == SceneNames.Map || sceneName == SceneNames.DemoTutorialMap)
        {
            // 늦게 들어온 참가자: 씬 로드 완료 콜백보다 RuleManager 의 클리어 반영(EscapeSuccess)이 먼저 올 수 있다.
            // 씬 로드 시작 때 Loading 으로 바뀌므로, 여기서 Result 라면 같은 로드 중에 확정된 결과다 — 덮어쓰지 않는다.
            if (CurrentState == GameState.Result)
            {
                // 씬 로드 완료 처리(OnMapSceneLoaded)가 방금 게임플레이 입력을 켰다 — 결과 뒤에는 다시 막는다.
                if (_blockGameplayForResult && InputManager.Instance != null) InputManager.Instance.DisableGameplayInput();
                return;
            }
            EnterInGame();
        }
        else if (sceneName == SceneNames.Lobby && _isConnected)
        {
            EnterReady();
        }
    }

    private void HandleConnectionSucceeded()
    {
        if (_isReturningToLobby) return;
        _isConnected = true;
        if (CurrentState != GameState.InGame) EnterReady();
    }

    private void HandleConnectionStarted()
    {
        ConnectionMessage = null;
        _isConnected = false;
        EnterLoading();
    }

    private void HandleSessionEnding(string message)
    {
        _isReturningToLobby = true;
        _isConnected = false;
        _blockGameplayForResult = false;
        ConnectionMessage = message;
        IsEscapeUnlocked = false;
        InputManager.Instance.DisableGameplayInput();
        GameplayInputBlocker.SetBlocked(true);
        EnterLoading();
    }

    private void HandleSessionEnded()
    {
        StartCoroutine(ReturnToLobby());
    }

    private IEnumerator ReturnToLobby()
    {
        int lobbyIndex = SceneUtilityHelper.GetBuildIndex(SceneNames.Lobby);
        AsyncOperation load = null;
        try
        {
            if (lobbyIndex < 0)
                throw new InvalidOperationException("Lobby 씬이 Build Settings에 없습니다.");

            // 로비에서 끊겨도 재로드하여 이전 방의 슬롯과 UI 참조를 초기화합니다.
            load = SceneManager.LoadSceneAsync(lobbyIndex, LoadSceneMode.Single);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            ConnectionMessage = "로비를 불러오지 못했습니다. 게임을 다시 실행해 주세요.";
        }

        if (load == null) yield break;
        yield return load;

        // 파괴되는 게임 UI의 OnDisable이 입력/커서를 변경한 뒤 초기화합니다.
        GameplayInputBlocker.ResetForLobby();
        _isReturningToLobby = false;
        EnterLobby();
    }

    /// <summary>
    /// 게임 시작 조건을 확인하고 게임 씬 로드를 요청합니다.
    /// </summary>
    public void StartGame()
    {
        if (CurrentState != GameState.Ready)
        {
            Debug.LogWarning($"[GameManager] Ready 상태에서만 게임을 시작할 수 있습니다. " + $"현재 상태: {CurrentState}");
            return;
        }

        if (!NetworkManager.Instance.CanLoadGameScene)
        {
            Debug.LogWarning("[GameManager] 실행 중인 세션의 Host만 게임을 시작할 수 있습니다.");
            return;
        }

        // TODO:
        // LobbyManager가 구현되면 모든 플레이어의 Ready 여부를 검사 UI 처리

        if (LobbyManager.Instance == null || !LobbyManager.Instance.CanStartGame())
        {
            Debug.LogWarning("아직 준비하지 않은 플레이어가 있습니다.");
            return;
        }

        Debug.Log("[GameManager] 게임 시작을 요청합니다.");

        NetworkManager.Instance.LoadGameScene();
    }


    /// <summary>
    /// 로비의 튜토리얼 버튼. 혼자 Host로 접속한 뒤 튜토리얼 씬으로 이동합니다.
    /// 튜토리얼이 끝나면 <see cref="ReturnToMainMenuAsync"/>로 로비에 돌아옵니다.
    /// </summary>
    public async Task StartTutorialAsync()
    {
        if (!CanConnect) return;

        try
        {
            // 다른 사람의 방과 이름이 겹치지 않도록 매번 새 이름을 쓴다.
            string sessionName = "Tutorial_" + Guid.NewGuid().ToString("N").Substring(0, 8);

            bool connected = await NetworkManager.Instance.StartNetworkGame(GameMode.Host, sessionName);

            // 실패하면 StartNetworkGame이 세션 정리와 로비 복귀 안내를 이미 처리했다.
            if (!connected) return;

            NetworkManager.Instance.LoadTutorialScene();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    /// <summary>
    /// 세션을 끝내고 메인(로비) 화면으로 돌아갑니다. 안내 문구는 띄우지 않습니다.
    /// </summary>
    public Task ReturnToMainMenuAsync()
    {
        if (NetworkManager.Instance.Runner == null)
        {
            // 세션 없이 씬만 열어 둔 미리보기. 정리할 세션이 없으니 로비 씬만 불러온다.
            SceneManager.LoadScene(SceneNames.Lobby);
            return Task.CompletedTask;
        }

        return NetworkManager.Instance.LeaveSessionAsync(string.Empty);
    }

    /// <summary>
    /// 탈출 성공 처리
    ///
    /// 조건:
    /// - 본부 안에 살아있는 플레이어가 최소 1명 이상 있음
    /// - 팀원 중 한 명 이상이 전설의 캣닢을 소지 중
    /// - 출발 버튼 상호작용 성공
    /// </summary>
    public void EscapeSuccess()
    {
        Debug.Log("[GameManager] 레벨 클리어! 탈출 성공");

        // TODO:
        // - 인벤토리 내 생존 전리품 정산
        // - 보너스 계산
        // - 다음 일차 데이터 해금
        // - 상점 씬으로 이동
        // - 결과 UI 출력

        EnterResult();
    }

    /// <summary>
    /// 정식 맵 탈출 성공(RuleManager 가 결과를 이 피어에서 처음 볼 때 1회). 정산은 호스트가 정한 값 그대로다.
    /// 게임플레이 입력을 막고 Result 로 간다. 커서는 결과 UI 가 GameplayInputBlocker 로 연다.
    /// </summary>
    public void EscapeSuccess(in Pawntom.Network.StageResultSnapshot result)
    {
        Debug.Log($"[GameManager] 탈출 성공 — 최종 {result.FinalTotal} (기본 {result.BaseTotal}, 보너스 {result.BonusApplied}, 생존 {result.AlivePlayers}/{result.SpawnedPlayers})");
        EnterStageResult();
    }

    /// <summary>
    /// 정식 맵 작전 실패(전원 사망. RuleManager 가 결과를 이 피어에서 처음 볼 때 1회). 정산은 0이다.
    /// 게임플레이 입력을 막고 Result 로 간다. 커서는 결과 UI 가 GameplayInputBlocker 로 연다.
    /// </summary>
    public void MissionFailed(in Pawntom.Network.StageResultSnapshot result)
    {
        Debug.Log($"[GameManager] 작전 실패 — 전원 사망 ({result.AlivePlayers}/{result.SpawnedPlayers})");
        EnterStageResult();
    }

    private void EnterStageResult()
    {
        // 세션 종료가 이미 시작됐으면 Loading → Lobby 흐름을 Result 로 덮지 않는다.
        if (_isReturningToLobby) return;

        _blockGameplayForResult = true;
        if (InputManager.Instance != null) InputManager.Instance.DisableGameplayInput();
        EnterResult();
    }
}
