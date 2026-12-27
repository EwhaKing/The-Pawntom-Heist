using System.Collections.Generic;
using Fusion;
using Pawntom.Network;
using Pawntom.Stage;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 세상에서 나는 소리. 문·금고·조명·스프링클러·분전반·맵 경보와 고양이들의 발소리·점프·비명을,
/// 이미 모든 피어에 복제된 상태가 바뀌는 것을 보고 낸다. 게임 코드는 소리를 모른다(이 파일이 일방적으로 지켜본다).
/// 적의 소리는 적 프리팹의 <see cref="Pawntom.EnemyBridge.EnemyVoice"/> 가 낸다.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorldSfx : MonoBehaviour
{
    // 씬이 열린 직후에는 문·조명이 한꺼번에 처음 상태로 맞춰진다. 그동안은 지켜보기만 한다.
    private const float SettleSeconds = 1.5f;

    private const float SirenHeadquartersLevel = 0.5f; // 본부에서는 멀리서 들린다
    private const float LightsOutLevel = 2.2f;         // 맵 전체의 불이 내려가는 소리는 방 하나를 끄는 소리보다 크고 무겁다
    private const float LightsOutPitch = 0.62f;
    private const float OwnStepLevel = 0.62f;    // 내 발소리는 쉬지 않고 들리므로 남의 것보다 작게
    private const float WalkStepLevel = 0.6f;
    private const float TeleportDistance = 1.6f; // 한 프레임에 이보다 멀리 갔으면 걸은 것이 아니다
    private const float LandMinAirSeconds = 0.28f;
    private const float ClimbStroke = 0.42f;     // 벽을 짚고 오를 때 앞발 한 번에 오르는 높이(m)
    private const float ClimbStartHeight = 0.5f;
    private const float ClimbMinSpeed = 0.35f;   // m/s
    private const float ClimbMaxSpeed = 2.4f;
    private const float ClimbMaxForward = 0.6f;
    private const float LowHealthRatio = 0.3f;

    private static readonly Stride CatStride = new Stride(1.3f, 0.52f, 3.2f, 0.88f);

    private sealed class DoorWatch
    {
        public ControllableWall Wall;
        public Vector3 Center;
        public bool Steel;
        public bool Open;
        public bool Unlocked;
        public bool Broken;
    }

    private sealed class LightWatch
    {
        public ControllableLight Light;
        public bool On;
    }

    private sealed class SprinklerWatch
    {
        public SprinklerZone Zone;
        public Vector3 Center;
        public bool Running;
        public SfxLoop Loop;
    }

    private sealed class PlayerWatch
    {
        public PlayerData Data;
        public NetworkCharacterController Body;
        public Vector3 Last;
        public StepCounter Steps;
        public bool Grounded = true;
        public float AirSeconds;
        public float FallSpeed;
        public float ClimbHeight;
        public float ClimbDone;
        public float Health;
        public bool Dead;
        public bool InVent;
        public bool Parkour;
        public bool Seen;
    }

    private readonly List<DoorWatch> _doors = new List<DoorWatch>(48);
    private readonly List<LightWatch> _lights = new List<LightWatch>(48);
    private readonly List<SprinklerWatch> _sprinklers = new List<SprinklerWatch>(8);
    private readonly List<PlayerWatch> _players = new List<PlayerWatch>(4);
    private readonly List<SfxLoop> _hums = new List<SfxLoop>(8);

    private VaultChest _vault;
    private bool _vaultUnlocked;
    private bool _vaultOpened;
    private bool _scanned;
    private float _scanAt;
    private float _listenFrom;
    private readonly AlarmSirens _sirens = new AlarmSirens();
    private bool _alarmHeard;
    private float _nextHeartbeat;
    private AmbienceSfx _ambience;

    private void Awake()
    {
        _ambience = GetComponent<AmbienceSfx>();
        _scanAt = Time.time + 0.5f;
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        DoorBreakView.Struck += HandleDoorStruck;
        DoorBreakView.Shattered += HandleDoorShattered;
        ControllableWall.LocalRequestRejected += HandleWallRejected;
        NetworkItem.DropSpawned += HandleItemDropped;
        PlayerInteraction.LocalItemPickedUp += HandleItemPickedUp;
        PlayerInteraction.PickupRejected += HandlePickupRejected;
        SecurityNode.LocalCastStarted += HandleCabinetTouched;
        SecurityNode.LocalConnectRejected += HandleCabinetRejected;
        SecurityNode.Connected += HandleCabinetConnected;
        VaultHackFlow.LocalHackStarted += HandleVaultTouched;
        RuleManager.StageResultReady += HandleStageResult;
        RuleManager.DepartureRejected += HandleDepartureRejected;
        MapAlarm.LightWentOut += HandleLightWentOut;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        DoorBreakView.Struck -= HandleDoorStruck;
        DoorBreakView.Shattered -= HandleDoorShattered;
        ControllableWall.LocalRequestRejected -= HandleWallRejected;
        NetworkItem.DropSpawned -= HandleItemDropped;
        PlayerInteraction.LocalItemPickedUp -= HandleItemPickedUp;
        PlayerInteraction.PickupRejected -= HandlePickupRejected;
        SecurityNode.LocalCastStarted -= HandleCabinetTouched;
        SecurityNode.LocalConnectRejected -= HandleCabinetRejected;
        SecurityNode.Connected -= HandleCabinetConnected;
        VaultHackFlow.LocalHackStarted -= HandleVaultTouched;
        RuleManager.StageResultReady -= HandleStageResult;
        RuleManager.DepartureRejected -= HandleDepartureRejected;
        MapAlarm.LightWentOut -= HandleLightWentOut;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single)
        {
            return;
        }

        _doors.Clear();
        _lights.Clear();
        _sprinklers.Clear();
        _players.Clear();
        _vault = null;
        _scanned = false;
        _scanAt = Time.time + 0.5f;
        _sirens.Stop(0.5f);
        _alarmHeard = false;
        StopHums();
    }

    private void LateUpdate()
    {
        if (!_scanned && Time.time >= _scanAt)
        {
            Scan();
        }

        bool listening = _scanned && Time.time >= _listenFrom;
        WatchDoors(listening);
        WatchLights(listening);
        WatchSprinklers(listening);
        WatchVault(listening);
        WatchAlarm();
        WatchPlayers(Time.deltaTime);
    }

    // ───────── 장치 ─────────

    private void Scan()
    {
        _scanned = true;
        _listenFrom = Time.time + SettleSeconds;

        foreach (ControllableWall wall in FindObjectsByType<ControllableWall>(FindObjectsSortMode.None))
        {
            DoorBreakView view = wall.GetComponent<DoorBreakView>();
            _doors.Add(new DoorWatch
            {
                Wall = wall,
                Center = DoorCenter(wall),
                Steel = view == null || view.IsSteel
            });
        }

        foreach (ControllableLight light in FindObjectsByType<ControllableLight>(FindObjectsSortMode.None))
        {
            _lights.Add(new LightWatch { Light = light });
        }

        foreach (SprinklerZone zone in FindObjectsByType<SprinklerZone>(FindObjectsSortMode.None))
        {
            Vector3 center = zone.GetComponent<BoxCollider>().bounds.center;
            _sprinklers.Add(new SprinklerWatch { Zone = zone, Center = center });
        }

        _vault = FindFirstObjectByType<VaultChest>();
        StopHums();

        foreach (SecurityNode cabinet in FindObjectsByType<SecurityNode>(FindObjectsSortMode.None))
        {
            _hums.Add(GameSfx.Loop(SfxId.PanelHumLoop, cabinet.transform.position + Vector3.up * 1.2f));
        }
    }

    private void StopHums()
    {
        for (int i = 0; i < _hums.Count; i++)
        {
            _hums[i].Stop(0.2f);
        }

        _hums.Clear();
    }

    private static Vector3 DoorCenter(ControllableWall wall)
    {
        Vector3 center = ((Pawntom.Enemy.Core.IEnemyDoorway)wall).Center;
        center.y += 0.2f;
        return center;
    }

    private static bool IsReady(NetworkBehaviour behaviour)
    {
        return behaviour != null && behaviour.Object != null && behaviour.Object.IsValid;
    }

    private void WatchDoors(bool listening)
    {
        for (int i = 0; i < _doors.Count; i++)
        {
            DoorWatch door = _doors[i];

            if (!IsReady(door.Wall))
            {
                continue;
            }

            bool open = door.Wall.IsOpen;
            bool unlocked = door.Wall.IsUnlocked;
            bool broken = door.Wall.IsBroken;

            // 부서지며 열린 것은 여닫는 소리가 아니다(부서지는 소리는 DoorBreakView 가 알린다).
            if (listening && open != door.Open && !broken)
            {
                SfxId id = door.Steel
                    ? (open ? SfxId.DoorSteelOpen : SfxId.DoorSteelClose)
                    : (open ? SfxId.DoorWoodOpen : SfxId.DoorWoodClose);
                GameSfx.PlayAt(id, door.Center);
            }

            if (listening && unlocked && !door.Unlocked)
            {
                GameSfx.PlayAt(SfxId.DoorUnlock, door.Center);
            }

            door.Open = open;
            door.Unlocked = unlocked;
            door.Broken = broken;
        }
    }

    private void HandleDoorStruck(DoorBreakView view, int hits)
    {
        // 두 번째가 첫 번째보다 조금 더 크다. 세 번째는 부서지는 소리가 대신한다.
        GameSfx.PlayAt(view.IsSteel ? SfxId.DoorBashSteel : SfxId.DoorBashWood, view.Center, hits <= 1 ? 0.85f : 1f);
    }

    private void HandleDoorShattered(DoorBreakView view)
    {
        // 마지막 충돌의 둔중한 울림 위에 부서지는 소리를 얹는다.
        GameSfx.PlayAt(view.IsSteel ? SfxId.DoorBashSteel : SfxId.DoorBashWood, view.Center);
        GameSfx.PlayAt(view.IsSteel ? SfxId.DoorBreakSteel : SfxId.DoorBreakWood, view.Center);

        if (!view.IsSteel)
        {
            GameSfx.PlayAt(SfxId.DebrisWood, view.Center + Vector3.down);
        }
    }

    private void HandleWallRejected(ControllableWall wall, WallCommand command, RequestVerdict verdict)
    {
        GameSfx.Play(SfxId.DoorLocked, 0.6f);
    }

    private void WatchLights(bool listening)
    {
        for (int i = 0; i < _lights.Count; i++)
        {
            LightWatch watch = _lights[i];

            if (!IsReady(watch.Light))
            {
                continue;
            }

            bool on = watch.Light.IsOn;

            if (listening && on != watch.On)
            {
                GameSfx.PlayAt(SfxId.LightSwitch, watch.Light.transform.position);
            }

            watch.On = on;
        }
    }

    private void WatchSprinklers(bool listening)
    {
        for (int i = 0; i < _sprinklers.Count; i++)
        {
            SprinklerWatch watch = _sprinklers[i];

            if (!IsReady(watch.Zone))
            {
                continue;
            }

            bool running = watch.Zone.IsRunning;

            if (running != watch.Running)
            {
                if (running)
                {
                    if (listening)
                    {
                        GameSfx.PlayAt(SfxId.SprinklerStart, watch.Center);
                    }

                    watch.Loop = GameSfx.Loop(SfxId.SprinklerLoop, watch.Center, 1f, 1.2f);
                }
                else
                {
                    watch.Loop.Stop(1.5f);
                }
            }

            watch.Running = running;
        }
    }

    private void WatchVault(bool listening)
    {
        if (!IsReady(_vault))
        {
            return;
        }

        bool unlocked = _vault.IsUnlocked;
        bool opened = _vault.IsOpened;
        Vector3 center = _vault.transform.position + Vector3.up * 0.6f;

        if (listening && unlocked && !_vaultUnlocked)
        {
            GameSfx.PlayAt(SfxId.VaultUnlock, center);
        }

        if (listening && opened && !_vaultOpened)
        {
            GameSfx.PlayAt(SfxId.VaultOpen, center);
        }

        _vaultUnlocked = unlocked;
        _vaultOpened = opened;
    }

    private static void HandleVaultTouched(VaultHackFlow flow)
    {
        GameSfx.Play(SfxId.VaultDial);
    }

    private void WatchAlarm()
    {
        MapAlarm alarm = MapAlarm.Current;

        if (alarm == null)
        {
            if (_alarmHeard)
            {
                _alarmHeard = false;
                _sirens.Stop(1f);
            }

            return;
        }

        float elapsed = alarm.Elapsed;

        if (!_alarmHeard)
        {
            _alarmHeard = true;

            // 이미 울리던 경보에 늦게 들어왔으면 전기가 내려가는 소리는 지나간 일이다.
            if (elapsed < 1f)
            {
                GameSfx.Play(SfxId.AlarmStart);
            }
        }

        GameSfx sfx = GameSfx.Instance;

        if (sfx != null && sfx.HasEar)
        {
            bool headquarters = _ambience != null && _ambience.Place == SoundPlace.Headquarters;
            _sirens.Tick(sfx.Ear, elapsed, AlarmLightRule.SirenLevel(elapsed) * (headquarters ? SirenHeadquartersLevel : 1f));
        }
    }

    private static void HandleLightWentOut(Vector3 position)
    {
        GameSfx.PlayAt(SfxId.LightSwitch, position, LightsOutLevel, LightsOutPitch);
    }

    private static void HandleCabinetTouched(SecurityNode cabinet)
    {
        GameSfx.PlayAt(SfxId.LightSwitch, cabinet.transform.position + Vector3.up);
    }

    private static void HandleCabinetConnected(SecurityNode cabinet)
    {
        GameSfx.PlayAt(SfxId.PanelConnect, cabinet.transform.position + Vector3.up);
    }

    private static void HandleCabinetRejected(SecurityNode cabinet)
    {
        GameSfx.Play(SfxId.UiError);
    }

    // ───────── 물건과 결과 ─────────

    private void HandleItemPickedUp(Transform item, int itemId)
    {
        GameSfx.Play(PickupSound(itemId));

        if (itemId == CatnipItemId)
        {
            GameSfx.Play(SfxId.CatMeow, 0.8f); // 그토록 찾던 황금 캣닢
        }
    }

    private const int CatnipItemId = 1;

    private static SfxId PickupSound(int itemId)
    {
        switch (itemId)
        {
            case CatnipItemId: return SfxId.PickupPlant;
            case 2: return SfxId.PickupGlass;   // 다이아
            case 3: return SfxId.PickupCeramic; // 항아리
            case 4: return SfxId.PickupMetal;   // 목걸이
            case 5: return SfxId.PickupPaper;   // 그림
            case 10: return SfxId.PickupMetal;  // 금고 열쇠
            default: return SfxId.PickupGeneric;
        }
    }

    private static void HandlePickupRejected(PickupFeedback feedback)
    {
        GameSfx.Play(SfxId.UiError);
    }

    private void HandleItemDropped(NetworkItem item)
    {
        // 늦게 들어왔을 때 이미 바닥에 있던 것과, 금고가 열리며 나타난 캣닢은 지금 떨어진 것이 아니다.
        if (!_scanned || Time.time < _listenFrom)
        {
            return;
        }

        if (_vault != null && (item.transform.position - _vault.transform.position).sqrMagnitude < 1f)
        {
            return;
        }

        Vector3 position = item.transform.position;
        bool soft = item.ItemId == CatnipItemId || SurfaceAt(position) == FloorSurface.Carpet;
        GameSfx.PlayAt(soft ? SfxId.ItemDropSoft : SfxId.ItemDropHard, position);
    }

    private static void HandleStageResult(StageResultSnapshot result)
    {
        if (result.Outcome == StageResultOutcome.Success)
        {
            GameSfx.Play(SfxId.StingSuccess);
        }
        else if (result.Outcome == StageResultOutcome.Failure)
        {
            GameSfx.Play(SfxId.StingFail);
        }
    }

    private static void HandleDepartureRejected(DepartureVerdict verdict)
    {
        GameSfx.Play(SfxId.UiError);
    }

    // ───────── 고양이들 ─────────

    private void WatchPlayers(float deltaTime)
    {
        for (int i = 0; i < _players.Count; i++)
        {
            _players[i].Seen = false;
        }

        List<PlayerData> players = PlayerData.ActivePlayers;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerData data = players[i];

            if (!IsReady(data))
            {
                continue;
            }

            PlayerWatch watch = FindWatch(data);
            watch.Seen = true;
            WatchPlayer(watch, deltaTime);
        }

        for (int i = _players.Count - 1; i >= 0; i--)
        {
            if (!_players[i].Seen)
            {
                _players.RemoveAt(i);
            }
        }
    }

    private PlayerWatch FindWatch(PlayerData data)
    {
        for (int i = 0; i < _players.Count; i++)
        {
            if (_players[i].Data == data)
            {
                return _players[i];
            }
        }

        PlayerWatch watch = new PlayerWatch
        {
            Data = data,
            Body = data.GetComponent<NetworkCharacterController>(),
            Last = data.transform.position,
            Health = data.CurrentHealth,
            Dead = data.IsDead,
            Parkour = data.IsParkouring,
            InVent = data.Controller != null && data.Controller.IsInsideVent
        };
        _players.Add(watch);
        return watch;
    }

    private void WatchPlayer(PlayerWatch watch, float deltaTime)
    {
        PlayerData data = watch.Data;
        Vector3 position = data.transform.position;
        Vector3 moved = position - watch.Last;
        watch.Last = position;
        bool mine = data.HasInputAuthority;

        WatchHealth(watch, position, mine);

        if (watch.Dead || deltaTime <= 0f || moved.sqrMagnitude > TeleportDistance * TeleportDistance)
        {
            watch.Grounded = true;
            watch.AirSeconds = 0f;
            watch.ClimbHeight = 0f;
            return;
        }

        bool inVent = data.Controller != null && data.Controller.IsInsideVent;
        bool grounded = watch.Body == null || watch.Body.Grounded || inVent;
        float rise = moved.y / deltaTime;
        moved.y = 0f;
        float level = mine ? OwnStepLevel : 1f;

        if (watch.Steps.Advance(moved.magnitude, deltaTime, grounded, CatStride))
        {
            bool running = moved.magnitude / deltaTime > 2.2f;
            SfxId step = inVent ? SfxId.StepDuct : StepSound(SurfaceAt(position));
            GameSfx.PlayAt(step, position, running || inVent ? level : level * WalkStepLevel);
        }

        WatchJump(watch, position, grounded, rise, deltaTime, level);
        WatchClimb(watch, position, rise, moved.magnitude / deltaTime, deltaTime, level);

        if (inVent != watch.InVent)
        {
            GameSfx.PlayAt(SfxId.StepDuct, position, level); // 덕트 입구의 철판을 밟고 넘는다
        }

        bool parkour = data.IsParkouring;

        if (parkour && !watch.Parkour)
        {
            GameSfx.PlayAt(SfxId.BodyWhoosh, position, level * 0.8f);
        }

        watch.InVent = inVent;
        watch.Parkour = parkour;
    }

    private static void WatchJump(PlayerWatch watch, Vector3 position, bool grounded, float rise, float deltaTime, float level)
    {
        if (!grounded)
        {
            if (watch.Grounded && rise > 1.2f)
            {
                GameSfx.PlayAt(SfxId.Jump, position, level);
            }

            watch.AirSeconds += deltaTime;
            watch.FallSpeed = Mathf.Max(watch.FallSpeed * 0.98f, -rise);
        }
        else
        {
            if (!watch.Grounded && watch.AirSeconds > LandMinAirSeconds)
            {
                GameSfx.PlayAt(SfxId.Land, position, level * Mathf.Lerp(0.6f, 1.3f, Mathf.InverseLerp(1.5f, 7f, watch.FallSpeed)));
            }

            watch.AirSeconds = 0f;
            watch.FallSpeed = 0f;
        }

        watch.Grounded = grounded;
    }

    /// <summary>벽을 짚고 환풍구로 오르내릴 때 발톱이 벽을 긁는 소리.</summary>
    private static void WatchClimb(
        PlayerWatch watch, Vector3 position, float rise, float forward, float deltaTime, float level)
    {
        float speed = Mathf.Abs(rise);

        // 벽을 탈 때는 제자리에서 위아래로만 움직인다. 덕트를 기어가거나 떨어지는 것은 오르내리기가 아니다.
        if (speed < ClimbMinSpeed || speed > ClimbMaxSpeed || forward > ClimbMaxForward)
        {
            watch.ClimbHeight = 0f;
            watch.ClimbDone = 0f;
            return;
        }

        watch.ClimbHeight += speed * deltaTime;

        if (watch.ClimbHeight > ClimbStartHeight && watch.ClimbHeight - watch.ClimbDone > ClimbStroke)
        {
            watch.ClimbDone = watch.ClimbHeight;
            GameSfx.PlayAt(SfxId.ClawClimb, position + Vector3.up * 0.8f, level);
        }
    }

    private void WatchHealth(PlayerWatch watch, Vector3 position, bool mine)
    {
        PlayerData data = watch.Data;
        float health = data.CurrentHealth;
        bool dead = data.IsDead;

        if (dead && !watch.Dead)
        {
            if (mine)
            {
                GameSfx.Play(SfxId.CatDeath);
            }
            else
            {
                GameSfx.PlayAt(SfxId.CatDeath, position + Vector3.up * 0.5f);
            }
        }
        else if (!dead && !mine && health < watch.Health - 0.5f)
        {
            // 내가 맞은 소리는 PlayerHitFeedback 이 화면 연출과 함께 낸다.
            GameSfx.PlayAt(SfxId.CatHurt, position + Vector3.up * 0.8f);
        }

        if (mine && !dead && data.HealthRatio < LowHealthRatio && data.HealthRatio > 0f && Time.time >= _nextHeartbeat)
        {
            _nextHeartbeat = Time.time + Mathf.Lerp(0.72f, 1.1f, data.HealthRatio / LowHealthRatio);
            GameSfx.Play(SfxId.Heartbeat);
        }

        watch.Health = health;
        watch.Dead = dead;
    }

    private FloorSurface SurfaceAt(Vector3 position)
    {
        return _ambience != null ? _ambience.SurfaceAt(position) : FloorSurface.Unknown;
    }

    private static SfxId StepSound(FloorSurface surface)
    {
        switch (surface)
        {
            case FloorSurface.Marble: return SfxId.StepMarble;
            case FloorSurface.Wood: return SfxId.StepWood;
            case FloorSurface.Carpet: return SfxId.StepCarpet;
            default: return SfxId.StepConcrete;
        }
    }
}
