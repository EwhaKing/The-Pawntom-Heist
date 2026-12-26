#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Fusion;
using Pawntom.Network;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 명시적으로 실행한 개발 빌드만 사용하는 통합 검증 도구. 일반 실행에는 오브젝트를 만들지 않는다.
/// MCP에서 Begin을 호출해 Editor Host를 제어하고, 별도 빌드는 --pawntom-qa-* 인자로 참가한다.
/// 위치 이동과 미니게임 성공 콜백은 테스트 준비 단계이며 수동 플레이 검증으로 계산하지 않는다.
/// </summary>
public sealed class DevelopmentNetworkProbe : MonoBehaviour
{
    [Serializable] public sealed class Avatar
    {
        public int playerId;
        public int cat;
        public Vector3 position;
        public float stamina;
        public string parkourMode;
    }

    [Serializable] public sealed class Report
    {
        public string peer;
        public string room;
        public int expectedPlayers;
        public string phase;
        public string error;
        public bool mapCaptured;
        public Avatar[] mapPlayers;
        public string outcome;
        public int baseTotal;
        public int finalTotal;
        public int spawned;
        public int alive;
        public bool bonus;
        public string resultRows;
        public bool runnerCleared;
        public List<string> events = new List<string>();
        public string assistance = "Authority Teleport for positioning; normal world-item pickup validation; minigame success callback; no direct result/inventory injection.";
    }

    public Report Current = new Report();
    private string _directory;
    private bool _host;
    private int _cat;
    private bool _previousBackground;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void FromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        string peer = Argument(args, "--pawntom-qa-peer");
        if (string.IsNullOrEmpty(peer)) return;
        int count;
        int cat;
        if (!int.TryParse(Argument(args, "--pawntom-qa-count"), out count) ||
            !int.TryParse(Argument(args, "--pawntom-qa-cat"), out cat))
            throw new ArgumentException("Missing QA count/cat arguments");
        Begin(peer, Argument(args, "--pawntom-qa-room"), count, cat, Argument(args, "--pawntom-qa-output"));
    }

    private static string Argument(string[] args, string key)
    {
        int index = Array.IndexOf(args, key);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    public static DevelopmentNetworkProbe Begin(string peer, string room, int count, int cat, string directory)
    {
        if (count < 1 || count > 4 || cat < 0 || cat > 3 || string.IsNullOrEmpty(room) ||
            string.IsNullOrEmpty(directory) || (peer != "host" && peer != "client1" && peer != "client2" && peer != "client3"))
            throw new ArgumentException("Invalid explicit QA configuration");
        if (FindAnyObjectByType<DevelopmentNetworkProbe>() != null)
            throw new InvalidOperationException("A QA probe is already running");
        var probe = new GameObject("DevelopmentNetworkProbe").AddComponent<DevelopmentNetworkProbe>();
        DontDestroyOnLoad(probe.gameObject);
        probe._directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(probe._directory);
        probe._host = peer == "host";
        probe._cat = cat;
        probe.Current.peer = peer;
        probe.Current.room = room;
        probe.Current.expectedPlayers = count;
        probe._previousBackground = Application.runInBackground;
        Application.runInBackground = true;
        probe.Run();
        return probe;
    }

    private void Save(string phase)
    {
        Current.phase = phase;
        File.WriteAllText(Path.Combine(_directory, Current.peer + ".json"), JsonUtility.ToJson(Current, true));
    }

    private void Note(string value)
    {
        Current.events.Add(value);
        Debug.Log("[NetworkProbe] " + Current.peer + " " + value);
        Save(Current.phase ?? "starting");
    }

    private static async Task Until(Func<bool> condition, string label, int seconds = 90)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + seconds;
        while (!condition())
        {
            if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException(label);
            await Task.Delay(100);
        }
    }

    private bool PeersAt(Func<Report, bool> condition)
    {
        for (int i = 1; i < Current.expectedPlayers; i++)
        {
            string path = Path.Combine(_directory, "client" + i + ".json");
            if (!File.Exists(path)) return false;
            Report report;
            try { report = JsonUtility.FromJson<Report>(File.ReadAllText(path)); }
            catch (IOException) { return false; }
            if (report == null) return false;
            if (report.phase == "failed") throw new Exception("Client failed: " + report.peer + " " + report.error);
            if (!condition(report)) return false;
        }
        return true;
    }

    private async void Run()
    {
        try
        {
            Save("starting");
            await Until(() => SceneManager.GetActiveScene().name == SceneNames.Lobby, "Bootstrap to lobby");
            bool connected = await NetworkManager.Instance.StartNetworkGame(_host ? GameMode.Host : GameMode.Client, Current.room);
            if (!connected) throw new Exception("StartNetworkGame failed: " + GameManager.Instance.ConnectionMessage);
            Note("Connected as " + (_host ? "Host" : "Client"));
            Save("lobby");
            await Until(() => LobbyManager.Instance != null && LobbyManager.Instance.GetLocalPlayerData() != null, "Local lobby registration");
            var localLobby = LobbyManager.Instance.GetLocalPlayerData();
            localLobby.RequestSelectCat((CatType)_cat);
            await Until(() => localLobby.HasSelectedCat && (int)localLobby.SelectedCatType == _cat, "Character selection replication");
            if (!_host)
            {
                localLobby.RequestToggleReady();
                await Until(() => localLobby.IsReady, "Ready replication");
            }
            Save("ready");
            if (_host)
            {
                await Until(() => NetworkManager.Instance.Runner.ActivePlayers.Count() == Current.expectedPlayers &&
                    LobbyManager.Instance.CanStartGame(), "Full team ready");
                Note("All " + Current.expectedPlayers + " selected/ready; session capacity=" + NetworkManager.Instance.Runner.SessionInfo.MaxPlayers);
                GameManager.Instance.StartGame();
            }
            await Until(() => SceneManager.GetActiveScene().name == SceneNames.Map &&
                GameManager.Instance.CurrentState == GameState.InGame && PlayerData.ActivePlayers.Count == Current.expectedPlayers,
                "Map and all avatars");
            Save("mapReady");
            Vector3 home = LocalPlayer().transform.position;
            if (_host)
            {
                await Until(() => PeersAt(r => r.phase == "mapReady"), "Peers entered map");
                foreach (var player in PlayerData.ActivePlayers)
                    player.GetComponent<NetworkCharacterController>().Teleport(player.transform.position + Vector3.forward * 0.4f);
                await Task.Delay(2000);
                File.WriteAllText(Path.Combine(_directory, "capture-map.flag"), "capture");
            }
            await Until(() => File.Exists(Path.Combine(_directory, "capture-map.flag")), "Capture checkpoint");
            Current.mapPlayers = PlayerData.ActivePlayers.OrderBy(p => p.Object.InputAuthority.PlayerId).Select(p => new Avatar
            {
                playerId = p.Object.InputAuthority.PlayerId,
                cat = (int)p.SelectedCatType,
                position = p.transform.position,
                stamina = p.CurrentStamina,
                parkourMode = p.GetComponent<PlayerParkour>().Mode.ToString()
            }).ToArray();
            Current.mapCaptured = true;
            Save("mapCaptured");
            if (_host)
            {
                await Until(() => PeersAt(r => r.mapCaptured), "Peer movement snapshots");
                await PrepareSuccess(LocalPlayer(), home);
                File.WriteAllText(Path.Combine(_directory, "depart.flag"), "depart");
                if (Current.expectedPlayers == 1) FindAnyObjectByType<EscapeButtonInteraction>().TryInteract();
            }
            else if (Current.peer == "client1")
            {
                await Until(() => File.Exists(Path.Combine(_directory, "depart.flag")) && InventoryManager.HasAnyPlayerItem(1), "Replicated catnip and departure signal");
                FindAnyObjectByType<EscapeButtonInteraction>().TryInteract();
                Note("Client requested departure through normal RPC");
            }
            await Until(() => RuleManager.Instance != null && RuleManager.Instance.HasDecidedResult &&
                GameManager.Instance.CurrentState == GameState.Result, "Successful result");
            StageResultSnapshot result = default;
            await Until(() => RuleManager.Instance.TryGetResult(out result), "Consumed result snapshot");
            Current.outcome = result.Outcome.ToString();
            Current.baseTotal = result.BaseTotal;
            Current.finalTotal = result.FinalTotal;
            Current.bonus = result.BonusApplied;
            Current.spawned = result.SpawnedPlayers;
            Current.alive = result.AlivePlayers;
            Current.resultRows = string.Join(";", Enumerable.Range(0, result.RowCount).Select(i => result.GetRow(i).ToString()));
            if (result.Outcome != StageResultOutcome.Success || result.SpawnedPlayers != Current.expectedPlayers ||
                result.AlivePlayers != Current.expectedPlayers || !result.BonusApplied || result.BaseTotal <= 0)
                throw new Exception("Unexpected settlement: " + result);
            Save("result");
            if (_host)
            {
                await Until(() => PeersAt(r => r.phase == "result" && r.outcome == "Success"), "All peers consumed success result");
                await Task.Delay(1000);
                RuleManager.Instance.RequestReturnToLobby();
            }
            await Until(() => SceneManager.GetActiveScene().name == SceneNames.Lobby &&
                GameManager.Instance.CurrentState == GameState.Lobby && NetworkManager.Instance.Runner == null, "Clean lobby return");
            Current.runnerCleared = true;
            Note("Lobby returned and runner cleared");
            Save("passed");
            Finish(0);
        }
        catch (Exception exception)
        {
            Current.error = exception.ToString();
            Save("failed");
            Debug.LogError("[NetworkProbe] " + Current.peer + " failed: " + exception.Message);
            Finish(1);
        }
    }

    private static PlayerData LocalPlayer()
    {
        return PlayerData.ActivePlayers.First(p => p.Object != null && p.Object.HasInputAuthority);
    }

    private async Task PrepareSuccess(PlayerData player, Vector3 home)
    {
        var inventory = player.GetComponent<InventoryManager>();
        var vault = FindObjectsByType<VaultChest>(FindObjectsSortMode.None).First(v => v.Object != null && v.Object.IsValid);
        for (int i = vault.UsedKeyCount; i < vault.RequiredKeyCount; i++)
        {
            await PickupWorldItem(player, 10);
            player.GetComponent<NetworkCharacterController>().Teleport(vault.transform.position + Vector3.forward * 0.6f + Vector3.up * 0.1f);
            await Task.Delay(250);
            int before = vault.UsedKeyCount;
            vault.RequestInteract(player.Object);
            await Until(() => vault.UsedKeyCount > before, "Vault consumed actual world key", 10);
        }
        Note("World keys consumed by vault: " + vault.UsedKeyCount);
        vault.RequestOpenAfterMinigame(player.Object, true);
        await Until(() => vault.IsOpened, "Vault success callback and reward spawn", 10);
        Note("Assisted minigame success callback; vault opened normally");
        await PickupWorldItem(player, vault.RewardItemId);
        player.GetComponent<NetworkCharacterController>().Teleport(home);
        await Task.Delay(600);
        if (!inventory.HasItem(vault.RewardItemId) || !FindObjectsByType<MainbaseZone>(FindObjectsSortMode.None).Any(z => z.ContainsPoint(player.transform.position)))
            throw new Exception("Catnip not in bag or host not in headquarters");
        Note("Actual spawned catnip picked up; host returned to headquarters");
    }

    private async Task PickupWorldItem(PlayerData player, int itemId)
    {
        NetworkItem item = null;
        await Until(() => (item = FindObjectsByType<NetworkItem>(FindObjectsSortMode.None)
            .FirstOrDefault(i => i.Object != null && i.Object.IsValid && i.ItemId == itemId && !i.IsPickedUp)) != null,
            "World item " + itemId, 15);
        MethodInfo pickup = typeof(PlayerInteraction).GetMethod("TryPickupItem", BindingFlags.Instance | BindingFlags.NonPublic);
        if (pickup == null) throw new MissingMethodException("PlayerInteraction.TryPickupItem");
        var inventory = player.GetComponent<InventoryManager>();
        Vector3 position = item.transform.position;
        for (int i = 0; i < 8 && !inventory.HasItem(itemId); i++)
        {
            float angle = i * Mathf.PI / 4f;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.55f;
            player.GetComponent<NetworkCharacterController>().Teleport(position + offset + Vector3.up * 0.05f);
            await Task.Delay(200);
            Physics.SyncTransforms();
            pickup.Invoke(player.GetComponent<PlayerInteraction>(), new object[] { item.Object });
            await Task.Delay(200);
        }
        if (!inventory.HasItem(itemId)) throw new Exception("World pickup failed for item " + itemId);
        Note("World item pickup accepted: " + itemId);
    }

    private void Finish(int code)
    {
        Application.runInBackground = _previousBackground;
#if !UNITY_EDITOR
        Application.Quit(code);
#endif
    }
}
#endif
