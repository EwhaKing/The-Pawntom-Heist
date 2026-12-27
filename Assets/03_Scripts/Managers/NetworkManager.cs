using UnityEngine;
using UnityEngine.SceneManagement;
using Fusion;
using Fusion.Sockets;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Pawntom.Lobby;

/// <summary>
/// NetworkManager : Fusion 네트워크의 생성, 시작, 종료 및 콜백 수신을 담당합니다.
///
/// 담당:
/// - Fusion NetworkRunner 관리
/// - Host / Client 시작
/// - Network Shutdown
/// - Fusion Callback 수신
/// - Callback을 각 Manager에게 전달
///
/// 담당하지 않음:
/// - Player 생성/삭제      -> SpawnManager
/// - Input 생성            -> InputManager
/// - Lobby 처리            -> LobbyManager
/// - Game State 관리       -> GameManager
/// </summary>
public class NetworkManager : PawntomSingleton<NetworkManager>, INetworkRunnerCallbacks
{
    // 네트워크에서 발생한 사실만 알립니다. 게임 상태 전환은 구독자가 결정합니다.
    public static event Action ConnectionStarted;
    public static event Action ConnectionSucceeded;
    public static event Action<string> SessionEnding;
    public static event Action SessionEnded;
    public static event Action SceneLoadStarted;
    public static event Action<string> SceneLoadCompleted;

    public bool CanLoadGameScene =>
        !_isStopping && _runner != null && _runner.IsRunning && _runner.IsSceneAuthority;

    private NetworkRunner _runner;
    private NetworkSceneManagerDefault _sceneManager;
    private bool _isStarting;
    private bool _isStopping;
    private bool _isQuitting;
    private bool _skipsClosedRoom; // 지금 써 본 이름이 닫힌 방이면 세션을 끝내지 않고 다음 이름으로 넘어간다.
    private Task _stopTask;
    private GameObject _runnerObject;
    private readonly Dictionary<PlayerRef, CatType> _selectedCatTypes = new();
    public NetworkRunner Runner => _runner;

    /// <summary>방에 붙이는 표시. 참가자는 이 값이 같은 방만 찾는다(혼자 쓰는 튜토리얼 방에 들어가지 않는다).</summary>
    private const string RoomGroupKey = "room";

    /// <summary>
    /// Fusion 네트워크 시작
    ///
    /// Host: sessionName으로 방을 만든다. 그 이름의 방이 이미 게임을 시작해 닫혀 있으면 다음 이름으로 만든다(<see cref="RoomNameRule"/>).
    /// Client: sessionName으로 만든 방 가운데 지금 열려 있는 방에 들어간다.
    /// </summary>
    public async Task<bool> StartNetworkGame(GameMode mode, string sessionName = "TestRoom")
    {
        if (_isQuitting || _isStarting || _isStopping)
        {
            Debug.LogWarning("[NetworkManager] 네트워크 연결 또는 종료를 처리 중입니다.");
            return false;
        }

        if (_runner != null && _runner.IsRunning)
        {
            Debug.LogWarning("[NetworkManager] 이미 Fusion 세션에 접속되어 있습니다.");
            return false;
        }

        _isStarting = true;
        NetworkRunner startingRunner = null;

        try
        {
            ConnectionStarted?.Invoke();

            SceneRef lobbyScene = SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex);
            StartGameResult result;
            int roomIndex = 0;

            while (true)
            {
                CreateRunner();
                startingRunner = _runner;
                _skipsClosedRoom = mode == GameMode.Host && RoomNameRule.HasNext(roomIndex);

                result = await startingRunner.StartGame(CreateStartArgs(mode, sessionName, roomIndex, lobbyScene));

                // 종료 콜백이 StartGame의 비동기 결과보다 먼저 도착할 수 있습니다.
                if (_isQuitting || _isStopping || !ReferenceEquals(startingRunner, _runner)) return false;
                if (!IsSkippableClosedRoom(result.ShutdownReason)) break;

                Debug.Log($"[NetworkManager] 닫힌 방을 건너뜁니다: {RoomNameRule.NameAt(sessionName, roomIndex)}");
                DiscardRunner(startingRunner);
                roomIndex++;
            }

            if (!result.Ok)
            {
                Debug.LogError(
                    $"[NetworkManager] 세션 접속 실패: " +
                    $"{result.ShutdownReason}, {result.ErrorMessage}"
                );

                await EndSessionAsync(startingRunner, GetSessionEndMessage(result.ShutdownReason));
                return false;
            }

            Debug.Log($"[NetworkManager] 세션 접속 성공: {startingRunner.SessionInfo?.Name}, Mode: {mode}");

            ConnectionSucceeded?.Invoke();
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            if (!_isQuitting && (ReferenceEquals(startingRunner, null) || ReferenceEquals(startingRunner, _runner)))
                await EndSessionAsync(_runner, "서버 연결 중 오류가 발생했습니다. 다시 시도해 주세요.");
            return false;
        }
        finally
        {
            // 이전 접속 시도의 늦은 완료가 새 접속 시도의 잠금을 풀면 안 됩니다.
            if (ReferenceEquals(startingRunner, _runner))
            {
                _isStarting = false;
                _skipsClosedRoom = false;
            }
        }
    }

    private StartGameArgs CreateStartArgs(GameMode mode, string sessionName, int roomIndex, SceneRef scene)
    {
        return new StartGameArgs
        {
            GameMode = mode,
            // 참가자는 이름을 정하지 않는다. 방장이 몇 번째 이름으로 열었든, 열려 있는 방을 서버가 찾아 준다(닫힌 방은 걸러진다).
            SessionName = mode == GameMode.Client ? null : RoomNameRule.NameAt(sessionName, roomIndex),
            SessionProperties = new Dictionary<string, SessionProperty> { { RoomGroupKey, sessionName } },
            Scene = scene,
            SceneManager = _sceneManager
        };
    }

    /// <summary>방을 만들려던 이름이 닫힌 방(게임 중이거나, 로딩 도중 꺼져 서버에 남은 방)에 막혔고 더 써 볼 이름이 있는가.</summary>
    private bool IsSkippableClosedRoom(ShutdownReason reason)
    {
        return _isStarting && _skipsClosedRoom && reason == ShutdownReason.GameClosed;
    }

    /// <summary>접속에 실패한 Runner만 치웁니다. 세션이 시작된 적이 없으므로 로비 복귀 절차는 거치지 않습니다.</summary>
    private void DiscardRunner(NetworkRunner runner)
    {
        if (runner != null) runner.RemoveCallbacks(this);
        if (_runnerObject != null) Destroy(_runnerObject);
        _runnerObject = null;
        _runner = null;
        _sceneManager = null;
    }

    private void CreateRunner()
    {
        if (_runner != null)
        {
            return;
        }

        // Fusion이 Runner의 GameObject를 파괴해도 영속 Manager는 유지됩니다.
        _runnerObject = new GameObject("SessionRunner");
        _runnerObject.transform.SetParent(transform);
        _runner = _runnerObject.AddComponent<NetworkRunner>();
        _runner.ProvideInput = true;
        _runner.AddCallbacks(this);

        _sceneManager =
            _runnerObject.AddComponent<NetworkSceneManagerDefault>();

        Debug.Log("[NetworkManager] NetworkRunner를 생성했습니다.");
    }

    /// <summary>
    /// Fusion을 통해 모든 플레이어를 게임 씬(map)으로 이동시킵니다.
    /// 실제 게임 시작 조건은 GameManager가 판단합니다.
    /// </summary>
    public void LoadGameScene()
    {
        LoadNetworkScene(SceneNames.Map);
    }

    /// <summary>
    /// 튜토리얼 씬으로 이동시킵니다. 혼자 Host로 접속한 상태에서 부릅니다.
    /// </summary>
    public void LoadTutorialScene()
    {
        LoadNetworkScene(SceneNames.DemoTutorialMap);
    }

    private void LoadNetworkScene(string sceneName)
    {
        if (_isStopping || _runner == null || !_runner.IsRunning)
        {
            Debug.LogError("[NetworkManager] 실행 중인 NetworkRunner가 없습니다.");
            return;
        }

        if (!_runner.IsSceneAuthority)
        {
            Debug.LogWarning("[NetworkManager] Host만 네트워크 씬을 변경할 수 있습니다.");
            return;
        }

        int sceneBuildIndex = SceneUtilityHelper.GetBuildIndex(sceneName);

        if (sceneBuildIndex < 0)
        {
            Debug.LogError($"[NetworkManager] {sceneName} 씬이 Build Settings에 없습니다.");
            return;
        }

        CacheSelectedCatTypes();

        SceneRef gameScene = SceneRef.FromIndex(sceneBuildIndex);

        // 정식 맵은 로드를 요청하는 순간부터 방을 닫는다(로드 중 참가도 막는다). 튜토리얼은 혼자 쓰는 방이라 건드리지 않는다.
        if (sceneName == SceneNames.Map) CloseSessionToNewPlayers(_runner);

        Debug.Log($"[NetworkManager] 씬 로드를 요청합니다. Scene: {sceneName}, BuildIndex: {sceneBuildIndex}");
        _runner.LoadScene(gameScene, LoadSceneMode.Single);
    }

    private void CacheSelectedCatTypes()
    {
        _selectedCatTypes.Clear();

        if (LobbyManager.Instance == null)
        {
            Debug.LogError("[NetworkManager] 고양이 선택 정보를 저장할 LobbyManager가 없습니다.");
            return;
        }

        foreach (PlayerRef player in _runner.ActivePlayers)
        {
            if (LobbyManager.Instance.TryGetSelectedCatType(player, out CatType selectedCatType))
            {
                _selectedCatTypes[player] = selectedCatType;
                continue;
            }

            Debug.LogWarning(
                $"[NetworkManager] 플레이어의 고양이 선택 정보를 찾지 못했습니다. " +
                $"Player={player}"
            );
        }
    }

    public bool TryGetSelectedCatType(
        PlayerRef player,
        out CatType selectedCatType)
    {
        return _selectedCatTypes.TryGetValue(player, out selectedCatType);
    }

    /// <summary>정상적인 방 나가기에도 같은 정리 경로를 사용합니다.</summary>
    public Task LeaveSessionAsync(string message = "방에서 나왔습니다.")
    {
        if (_runner == null && !_isStopping) return Task.CompletedTask;
        return EndSessionAsync(_runner, message);
    }

    /// <summary>
    /// delaySeconds(비배율 시간) 뒤 지금 세션을 정상 종료합니다. 같은 정리 경로(<see cref="LeaveSessionAsync"/>)를 씁니다.
    /// 호스트가 클라이언트에게 종료 통지 RPC를 보낸 뒤 그 RPC가 나갈 시간을 줄 때 씁니다.
    /// 기다리는 동안 세션이 이미 끝났거나 다른 Runner로 바뀌었으면 아무것도 하지 않습니다.
    /// </summary>
    public void LeaveSessionAfterDelay(float delaySeconds, string message)
    {
        NetworkRunner runner = _runner;
        if (runner == null || _isStopping) return;

        if (delaySeconds <= 0f)
        {
            _ = EndSessionAsync(runner, message);
            return;
        }

        StartCoroutine(LeaveSessionAfterDelayRoutine(runner, delaySeconds, message));
    }

    private System.Collections.IEnumerator LeaveSessionAfterDelayRoutine(NetworkRunner runner, float delaySeconds, string message)
    {
        yield return new WaitForSecondsRealtime(delaySeconds);

        // 이전 Runner의 늦은 종료 요청이 새 세션을 끝내지 않습니다(EndSessionAsync가 Runner 일치를 확인).
        _ = EndSessionAsync(runner, message);
    }

    /// <summary>
    /// 게임이 시작되면 새 참가자를 받지 않습니다(중도 참가자는 아바타 없이 남기 때문). 로비 단계는 그대로 열려 있습니다.
    /// 상태 권한(Host)만 세션 속성을 바꿀 수 있습니다.
    /// </summary>
    private void CloseSessionToNewPlayers(NetworkRunner runner)
    {
        if (runner == null || !runner.IsServer) return;

        SessionInfo info = runner.SessionInfo;
        if (info == null || !info.IsValid) return;

        info.IsOpen = false;
        info.IsVisible = false;
        Debug.Log($"[NetworkManager] 게임 시작: 세션을 닫았습니다(새 참가 불가). Session: {info.Name}");
    }

    private Task EndSessionAsync(NetworkRunner runner, string message)
    {
        if (_isQuitting || !ReferenceEquals(runner, _runner)) return Task.CompletedTask;
        if (_isStopping) return _stopTask ?? Task.CompletedTask;

        _isStopping = true;
        _stopTask = CleanupSessionAsync(runner, message);
        return _stopTask;
    }

    private async Task CleanupSessionAsync(NetworkRunner runner, string message)
    {
        // Fusion 콜백 스택 안에서 Shutdown을 재진입하지 않습니다.
        await Task.Yield();
        if (_isQuitting) return;

        try
        {
            SessionEnding?.Invoke(message);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }

        try
        {
            if (runner != null && !runner.IsShutdown)
                await runner.Shutdown(destroyGameObject: false);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            DiscardRunner(runner);
            _selectedCatTypes.Clear();
            _isStarting = false;
            _skipsClosedRoom = false;
            _isStopping = false;
        }

        if (!_isQuitting) SessionEnded?.Invoke();
    }

    private static string GetSessionEndMessage(ShutdownReason reason)
    {
        return reason switch
        {
            ShutdownReason.GameNotFound => "참가할 방이 없습니다. 방이 열려 있는지 확인해 주세요.",
            ShutdownReason.GameIsFull => "방이 가득 찼습니다. 다른 방에 참가해 주세요.",
            ShutdownReason.GameClosed => "방이 종료되었습니다. 다시 방을 만들거나 참가해 주세요.",
            ShutdownReason.GameIdAlreadyExists or ShutdownReason.ServerInRoom => "같은 이름의 방이 이미 있습니다. 방 참가를 이용해 주세요.",
            _ => "서버와의 연결이 종료되었습니다. 네트워크 상태를 확인한 뒤 다시 접속해 주세요."
        };
    }

    private bool IsCurrentSession(NetworkRunner runner)
    {
        return !_isQuitting && !_isStopping && !ReferenceEquals(runner, null) && ReferenceEquals(runner, _runner);
    }

    private void OnApplicationQuit()
    {
        _isQuitting = true;
    }

    #region Fusion Callback

    /// <summary>
    /// Fusion이 내부적으로 플레이어의 입장을 감지해주는 콜백
    /// </summary>
    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
    {
        if (!IsCurrentSession(runner)) return;
        Debug.Log($"[Fusion] Player Joined: {player}");

        if (!SceneUtilityHelper.IsActiveScene(SceneNames.Lobby))
        {
            // 방을 닫았는데도(CloseSessionToNewPlayers) 정식 맵 진행 중에 들어온 참가자는 아바타 없이 남는다 — 연결을 끊어 로비로 돌려보낸다.
            if (runner.IsServer && player != runner.LocalPlayer && SceneUtilityHelper.IsActiveScene(SceneNames.Map))
            {
                Debug.LogWarning($"[NetworkManager] 게임 진행 중 참가한 플레이어의 연결을 끊습니다: {player}");
                runner.Disconnect(player);
            }

            return;
        }

        LobbyManager.Instance?.HandlePlayerJoined(runner, player);
    }

    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
    {
        if (!IsCurrentSession(runner)) return;
        _selectedCatTypes.Remove(player);
        Debug.Log($"[Fusion] Player Left: {player}");

        if (SceneUtilityHelper.IsActiveScene(SceneNames.Lobby))
        {
            if (LobbyManager.Instance == null)
            {
                Debug.LogError(
                    "[NetworkManager] 로비 씬에 LobbyManager가 없습니다."
                );
                return;
            }

            LobbyManager.Instance.HandlePlayerLeft(runner, player);
            return;
        }

        if ((SceneUtilityHelper.IsActiveScene(SceneNames.Map) ||
             SceneUtilityHelper.IsActiveScene(SceneNames.DemoTutorialMap)) && runner.IsServer)
        {
            SpawnManager.Instance.DespawnPlayer(runner, player);
        }
    }

    public void OnInput(NetworkRunner runner, NetworkInput input)
    {
        if (!IsCurrentSession(runner)) return;
        if (InputManager.Instance == null)
        {
            Debug.LogError("[NetworkManager] InputManager가 연결되지 않았습니다.");
            return;
        }

        NetworkInputData data = InputManager.Instance.GetNetworkInput();
        input.Set(data);
    }

    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }

    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) //Runner가 완전히 종료됐다.
    {
        Debug.Log($"[Fusion] Shutdown : {shutdownReason}");
        if (ReferenceEquals(runner, _runner) && IsSkippableClosedRoom(shutdownReason)) return; // StartNetworkGame이 다음 이름으로 이어서 만든다.
        _ = EndSessionAsync(runner, GetSessionEndMessage(shutdownReason));
    }

    public void OnConnectedToServer(NetworkRunner runner)
    {
        Debug.Log("[NetworkManager] Photon 서버에 연결되었습니다.");
    }

    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) //네트워크 연결이 끊어졌다.
    {
        Debug.Log($"[Fusion] Disconnect : {reason}");
        _ = EndSessionAsync(runner, "서버와의 연결이 끊어졌습니다. 네트워크 상태를 확인한 뒤 다시 접속해 주세요.");
    }

    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
    public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
    {
        Debug.LogWarning($"[Fusion] Connect failed : {reason}");
        _ = EndSessionAsync(runner, "서버에 연결하지 못했습니다. 네트워크 상태를 확인한 뒤 다시 시도해 주세요.");
    }
    public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken)
    {
        _ = EndSessionAsync(runner, "방장과의 연결이 종료되어 방을 나갑니다.");
    }

    /// <summary>
    /// Fusion 네트워크 씬 로드가 완료되었을 때 호출됩니다.
    /// </summary>
    public void OnSceneLoadDone(NetworkRunner runner)
    {
        if (!IsCurrentSession(runner)) return;
        Scene activeScene = SceneManager.GetActiveScene();

        Debug.Log($"[NetworkManager] 네트워크 씬 로드가 완료되었습니다. " + $"Scene: {activeScene.name}, BuildIndex: {activeScene.buildIndex}");

        switch (activeScene.name)
        {
            // case SceneNames.Lobby:
            //     OnLobbySceneLoaded(runner);
            //     break;

            case SceneNames.Map:
            case SceneNames.DemoTutorialMap:
                OnMapSceneLoaded(runner);
                break;

            // case SceneNames.Result:
            //     OnResultSceneLoaded(runner);
            //     break;

            default:
                Debug.LogWarning(
                    $"[NetworkManager] 별도 로드 처리가 없는 씬입니다. " +
                    $"Scene: {activeScene.name}"
                );
                break;
        }
        SceneLoadCompleted?.Invoke(activeScene.name);
    }

    public void OnSceneLoadStart(NetworkRunner runner)
    {
        if (!IsCurrentSession(runner)) return;
        SceneLoadStarted?.Invoke();
    }

    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }

    #endregion

    //각 씬 로드 시 행해져야 하는 일들
    private void OnLobbySceneLoaded(NetworkRunner runner)
    {
        InputManager.Instance.DisableGameplayInput();
    }

    private void OnMapSceneLoaded(NetworkRunner runner)
    {
        InputManager.Instance.EnableGameplayInput();

        if (runner.IsServer)
        {
            SpawnManager.Instance.SpawnAllPlayers(runner);

            // 플레이어 다음이어야 한다. 적의 감지 대상은 EnemyTargetRegistrar를 단 플레이어가
            // 스스로 등록하는데, 적이 먼저 태어나 첫 틱을 돌면 대상 목록이 빈 상태로 시작한다.
            SpawnManager.Instance.SpawnAllEnemies(runner);
        }
    }

    private void OnResultSceneLoaded(NetworkRunner runner)
    {
        InputManager.Instance.DisableGameplayInput();
    }
}
