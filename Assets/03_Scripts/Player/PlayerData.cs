using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>
/// 플레이어 한 명의 네트워크 상태를 보관합니다.
///
/// 담당:
/// - 선택한 고양이 종류
/// - 체력과 스태미나
/// - 현재 행동 상태
/// - 치트(무적·이동 3배·스태미나 무한). 켜기/끄기는 입력 권한이 요청하고 상태 권한(호스트)만 값을 바꾼다
/// </summary>
public class PlayerData : NetworkBehaviour
{
    public static readonly List<PlayerData> ActivePlayers = new List<PlayerData>();
    public static bool IsLocalPlayerDead
    {
        get
        {
            foreach (PlayerData player in ActivePlayers)
                if (player != null && player.Object != null && player.Object.IsValid && player.Object.HasInputAuthority)
                    return player.IsDead;
            return false;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPlayers() => ActivePlayers.Clear();

    [Header("Death Sequence")]
    [Tooltip("애니메이션 종료 이벤트가 없거나 누락됐을 때 드롭으로 넘어가는 최대 대기 시간(초)")]
    [SerializeField, Min(0.1f)] private float _deathAnimationTimeout = 1.5f;
    [Networked] public NetworkBool DeathSequenceCompleted { get; private set; }
    [Networked] public Vector3 DeathPosition { get; private set; }
    [Networked] private TickTimer DeathTimer { get; set; }
    private bool _animationFinished;
    private TickTimer _respawnProtection;
    private InventoryManager _inventory;
    private PlayerController _playerController;

    /// <summary>같은 아바타의 이동 컴포넌트(Spawned 에서 캐싱). 매 틱 GetComponent 하지 않도록 공개한다.</summary>
    public PlayerController Controller => _playerController;
    private const float DefaultMaxHealth = 100f;
    private const float DefaultMaxStamina = 100f;
    private const float DefaultStaminaRegenRate = 20f;
    private const float DefaultSprintStaminaCost = 10f;
    private const float DefaultJumpStaminaCost = 0f;
    private const float DefaultParkourStaminaCost = 10f;
    private const float DefaultExhaustedDuration = 3f;

    [Header("Cat Data")]
    [SerializeField] private CatData[] catDataList;

    [Networked] public CatType SelectedCatType { get; set; }

    [Networked] public NetworkBool IsSprinting { get; set; }
    [Networked] public NetworkBool IsParkouring { get; set; }
    [Networked] public NetworkBool IsExhausted { get; private set; }
    [Networked, OnChangedRender(nameof(OnDeathChanged))]
    public NetworkBool IsDead { get; private set; }
    [Networked] private TickTimer ExhaustedTimer { get; set; }

    [Networked, OnChangedRender(nameof(OnHealthChanged))]
    public float CurrentHealth { get; private set; }

    [Networked, OnChangedRender(nameof(OnStaminaChanged))]
    public float CurrentStamina { get; private set; }

    [Networked] public float MaxHealth { get; private set; }
    [Networked] public float MaxStamina { get; private set; }
    [Networked] public float StaminaRegenRate { get; private set; }
    [Networked] public float SprintStaminaCost { get; private set; }
    [Networked] public float JumpStaminaCost { get; private set; }
    [Networked] public float ParkourStaminaCost { get; private set; }
    [Networked] public float ExhaustedDuration { get; private set; }

    /// <summary>
    /// 치트 켜짐. 호스트만 쓴다(<see cref="RPC_RequestCheatToggle"/>). 이동 속도는 입력 권한의 예측과 호스트 시뮬레이션이
    /// 이 같은 값을 읽으므로 어긋나지 않는다(로컬 변수로 두면 예측만 3배가 되어 되돌림이 생긴다).
    /// </summary>
    [Networked, OnChangedRender(nameof(OnCheatChanged))]
    public NetworkBool CheatEnabled { get; private set; }

    public float HealthRatio => MaxHealth > 0f ? CurrentHealth / MaxHealth : 0f;
    public float StaminaRatio => MaxStamina > 0f ? CurrentStamina / MaxStamina : 0f;

    /// <summary>각 클라이언트에서 사망 상태가 반영되면 한 번 알립니다. 연출 전용이며 게임 판정에 사용하지 않습니다.</summary>
    public event Action Died;
    private bool _deathNotified;

    public event Action<float, float> HealthChanged;
    public event Action<float, float> StaminaChanged;

    public override void Spawned()
    {
        if (!ActivePlayers.Contains(this)) ActivePlayers.Add(this);
        _inventory = GetComponent<InventoryManager>();
        _playerController = GetComponent<PlayerController>();
        _animationFinished = false;
        _deathNotified = false;
        _respawnProtection = TickTimer.None;
        SubscribeCheatInput();
        if (!Object.HasStateAuthority)
        {
            OnDeathChanged();
            return;
        }

        InitializeStats();
        IsSprinting = false;
        IsParkouring = false;
        IsExhausted = false;
        ExhaustedTimer = TickTimer.None;
        IsDead = false;
        DeathSequenceCompleted = false;
        DeathTimer = TickTimer.None;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        ActivePlayers.Remove(this);
        UnsubscribeCheatInput();
    }

    private void OnDestroy()
    {
        ActivePlayers.Remove(this);
        UnsubscribeCheatInput();
    }

    // ───────────── 치트 ─────────────

    private InputManager _cheatInput;

    // 내 아바타(입력 권한)만 키 시퀀스를 듣는다. 호스트의 자기 아바타도 입력 권한이 있어 같은 경로를 탄다.
    private void SubscribeCheatInput()
    {
        if (_cheatInput != null || !Object.HasInputAuthority)
        {
            return;
        }

        _cheatInput = InputManager.Live;

        if (_cheatInput != null)
        {
            _cheatInput.CheatCodeEntered += HandleCheatCodeEntered;
            _cheatInput.VaultKeyCheatPressed += HandleVaultKeyCheatPressed;
        }
    }

    private void UnsubscribeCheatInput()
    {
        if (_cheatInput == null)
        {
            return;
        }

        _cheatInput.CheatCodeEntered -= HandleCheatCodeEntered;
        _cheatInput.VaultKeyCheatPressed -= HandleVaultKeyCheatPressed;
        _cheatInput = null;
    }

    private void HandleCheatCodeEntered()
    {
        if (Object != null && Object.IsValid && Object.HasInputAuthority)
        {
            RPC_RequestCheatToggle();
        }
    }

    /// <summary>입력 권한 → 호스트: 치트 켜기/끄기 요청. 호스트가 자기 아바타의 요청인지 다시 확인하고 값을 바꾼다.</summary>
    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_RequestCheatToggle(RpcInfo info = default)
    {
        if (IsRequestFromOwner(info))
        {
            SetCheatEnabled(!CheatEnabled);
        }
    }

    // RpcSources.InputAuthority 라 다른 플레이어는 보낼 수 없지만, 호스트 로컬 호출(Source 없음)이 아니면 보낸 사람을 확인한다.
    private bool IsRequestFromOwner(RpcInfo info)
    {
        return Object.HasStateAuthority && (info.Source == PlayerRef.None || info.Source == Object.InputAuthority);
    }

    private void HandleVaultKeyCheatPressed()
    {
        if (Object == null || !Object.IsValid || !Object.HasInputAuthority ||
            !Pawntom.Player.Core.CheatModifiers.CanSummonVaultKey(CheatEnabled, IsDead))
        {
            return;
        }

        if (_inventory != null && _inventory.HasEmptySlot())
        {
            GameSfx.Play(SfxId.PickupMetal);
        }

        RPC_RequestVaultKey();
    }

    /// <summary>입력 권한 → 호스트: 치트 중 금고 열쇠 하나를 가방에 넣어 달라는 요청(K). 치트가 켜져 있는지는 호스트가 다시 확인한다.</summary>
    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_RequestVaultKey(RpcInfo info = default)
    {
        if (!IsRequestFromOwner(info) ||
            !Pawntom.Player.Core.CheatModifiers.CanSummonVaultKey(CheatEnabled, IsDead))
        {
            return;
        }

        VaultKeyInventoryBridge keys = GetComponent<VaultKeyInventoryBridge>();
        PlayerInteraction hands = GetComponent<PlayerInteraction>();

        if (keys != null && hands != null)
        {
            hands.TryGiveItemOnAuthority(keys.KeyItemId);
        }
    }

    /// <summary>호스트 전용. 켤 때 스태미나를 가득 채우고 탈진을 푼다.</summary>
    public void SetCheatEnabled(bool enabled)
    {
        if (!Object.HasStateAuthority || CheatEnabled == enabled)
        {
            return;
        }

        CheatEnabled = enabled;

        if (enabled && !IsDead)
        {
            CurrentStamina = MaxStamina;
            IsExhausted = false;
            ExhaustedTimer = TickTimer.None;
        }

        Debug.Log($"[PlayerData] 치트 {(enabled ? "켜짐" : "꺼짐")} (Player {Object.InputAuthority})");
    }

    private void OnCheatChanged()
    {
        if (Object != null && Object.HasInputAuthority)
        {
            Debug.Log(CheatEnabled ? "[Cheat] ON — 무적 · 이동 3배 · 스태미나 무한 · K 금고 열쇠" : "[Cheat] OFF");
        }
    }

    /// <summary>Animation Event의 서버 측 수신점. 클라이언트가 드롭 시점을 결정하지 않습니다.</summary>
    public void NotifyDeathAnimationFinished()
    {
        if (Object != null && Object.IsValid && Object.HasStateAuthority && IsDead)
            _animationFinished = true;
    }

    public override void FixedUpdateNetwork()
    {
        if (Object.HasStateAuthority && IsDead && !DeathSequenceCompleted &&
            (_animationFinished || DeathTimer.Expired(Runner)))
        {
            // 성공한 슬롯만 지웁니다. 스폰 실패 시 남은 슬롯만 다시 시도합니다.
            _animationFinished = false;
            if (_inventory == null || _inventory.TryDropAllOnDeath(DeathPosition))
                DeathSequenceCompleted = true;
            else
                DeathTimer = TickTimer.CreateFromSeconds(Runner, 1f);
        }

        if (Object.HasStateAuthority &&
            IsExhausted &&
            ExhaustedTimer.Expired(Runner))
        {
            IsExhausted = false;
            ExhaustedTimer = TickTimer.None;
        }

        // 대사·연출로 월드가 멈춰 있는 동안은 접촉 피해 시간도 흐르지 않는다.
        // 스테이지 결과가 정해진 뒤에는 적이 계속 움직여도 물지 않는다(RuleManager.IsStageResultLocked).
        // 천장 덕트 안에서는 바닥의 적에게 물리지 않는다(VentTravelRule.IsInsideVent).
        if (Object.HasStateAuthority && !IsDead && !GameWorldPause.IsPaused && !RuleManager.IsStageResultLocked &&
            (_playerController == null || !_playerController.IsInsideVent))
        {
            TickEnemyContactDamage();
        }
    }

    // 적 접촉 피해(GAME_DESIGN.md 3.7 "적 AI 충돌로 HP 0 이하"). 적 두뇌는 상태 권한 쪽(호스트)에서만 돌기 때문에
    // 플레이어 상태 권한도 같은 호스트에서 판정한다. 판정 규칙은 EnemyContactDamage(순수 C#).
    private readonly Pawntom.Enemy.Core.EnemyContactDamage _enemyContact =
        new Pawntom.Enemy.Core.EnemyContactDamage();
    private readonly System.Collections.Generic.List<Pawntom.Enemy.Core.EnemyAttacker> _attackers =
        new System.Collections.Generic.List<Pawntom.Enemy.Core.EnemyAttacker>(8);

    // _attackers 와 같은 순서로 쌓는다. 문 적을 되찾아 스턴을 걸 때 쓴다.
    private readonly System.Collections.Generic.List<Pawntom.Enemy.Authoring.EnemyAgent> _attackerAgents =
        new System.Collections.Generic.List<Pawntom.Enemy.Authoring.EnemyAgent>(8);

    private void TickEnemyContactDamage()
    {
        _attackers.Clear();
        _attackerAgents.Clear();
        System.Collections.Generic.IReadOnlyList<Pawntom.Enemy.Authoring.EnemyAgent> enemies =
            Pawntom.Enemy.Authoring.EnemyAgent.Active;

        for (int i = 0; i < enemies.Count; i++)
        {
            Pawntom.Enemy.Authoring.EnemyAgent enemy = enemies[i];

            // 쫓아와서 닿았을 때만 문다. 순찰 중 스친 접촉은 감지(경계→추격)로 이어지고, 추격이 되면 그때 문다.
            // 스턴 중인 적은 물지 못한다.
            // 규칙은 물기 연출(EnemyAnimationView)과 같은 EnemyActionGate 를 쓴다.
            if (enemy == null || !enemy.isActiveAndEnabled ||
                !Pawntom.Enemy.Core.EnemyActionGate.CanBite(enemy.State, enemy.IsStunned))
            {
                continue;
            }

            Pawntom.Enemy.Core.EnemyAttackSettings attack = enemy.Settings.Attack;
            Pawntom.Enemy.Core.EnemyAttacker attacker = new Pawntom.Enemy.Core.EnemyAttacker(
                enemy.transform.position, attack.Range, attack.Damage, attack.CooldownSeconds, enemy.BodyBelowPivot);

            // 닿는 거리 안의 적만 벽에 막혔는지 본다(레이를 아낀다). 벽 너머의 적은 후보에서 미리 뺀다 —
            // 남겨 두면 "가장 가까운 한 마리"로 뽑혀 옆에 있는 적까지 물지 못한다.
            if (!Pawntom.Enemy.Core.EnemyContactDamage.IsWithinReach(attacker, transform.position,
                    Pawntom.Enemy.Core.EnemyContactDamage.DefaultVerticalTolerance, out _) ||
                Pawntom.Enemy.Adapters.EnemySightOcclusion.IsBlocked(enemy.transform.position, enemy.EyePosition, transform))
            {
                continue;
            }

            _attackers.Add(attacker);
            _attackerAgents.Add(enemy);
        }

        float damage = _enemyContact.Tick(Runner.DeltaTime, transform.position, _attackers);

        if (damage > 0f)
        {
            ApplyDamage(damage);

            // 한 번 문 적은 설정된 시간(기본 2초) 동안 스턴.
            int bitIndex = _enemyContact.LastAttackerIndex;
            if (bitIndex >= 0 && bitIndex < _attackerAgents.Count)
            {
                Pawntom.Enemy.Authoring.EnemyAgent biter = _attackerAgents[bitIndex];
                biter.Stun(biter.Settings.Attack.StunSecondsAfterAttack);
            }
        }
    }

    public void ApplyDamage(float amount)
    {
        if (!Object.HasStateAuthority || IsDead || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
        {
            return;
        }

        if (RuleManager.IsStageResultLocked) return; // 결과 확정 뒤 피해 무시(성공·실패 결과가 바뀌지 않게).

        if (!Pawntom.Player.Core.CheatModifiers.TakesDamage(CheatEnabled)) return; // 치트: 무적

        if (ScriptedSessionMode.IsActive &&
            (!_respawnProtection.ExpiredOrNotRunning(Runner) ||
             GameWorldPause.IsPaused)) return; // 대사·연출로 월드가 멈춘 동안만 보호. 분전반 캐스팅(입력만 잠금) 중에는 맞는다.

        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);

        if (CurrentHealth <= 0f)
        {
            DeathPosition = transform.position;
            DeathTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0.1f, _deathAnimationTimeout));
            IsDead = true;
            IsSprinting = false;
            IsParkouring = false;
            IsExhausted = false;
            ExhaustedTimer = TickTimer.None;
        }
    }

    /// <summary>
    /// 연출 세션(<see cref="ScriptedSessionMode"/>, 지금은 혼자 진행하는 튜토리얼)의 체크포인트 재시도 전용.
    /// 일반 맵에서는 부활하지 않는다.
    /// </summary>
    public bool TryRespawnAtCheckpoint(Vector3 position, Quaternion rotation)
    {
        if (!ScriptedSessionMode.IsActive || Object == null ||
            !Object.IsValid || !Object.HasStateAuthority || !IsDead) return false;
        NetworkCharacterController controller = GetComponent<NetworkCharacterController>();
        if (controller == null) return false;
        controller.Teleport(position, rotation);
        controller.Velocity = Vector3.zero;
        GetComponent<PlayerController>().ResetLookForRespawn();
        CurrentHealth = MaxHealth;
        CurrentStamina = MaxStamina;
        IsSprinting = IsParkouring = IsExhausted = false;
        ExhaustedTimer = DeathTimer = TickTimer.None;
        DeathSequenceCompleted = false;
        _animationFinished = _deathNotified = false;
        _respawnProtection = TickTimer.CreateFromSeconds(Runner, 2f);
        IsDead = false;
        OnHealthChanged();
        OnStaminaChanged();
        return true;
    }

    public void RestoreHealth(float amount)
    {
        if (!Object.HasStateAuthority || IsDead || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
        {
            return;
        }

        CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
    }

    public bool HasStamina(float amount)
    {
        return amount >= 0f && CurrentStamina >= amount;
    }

    public bool TryConsumeStamina(float amount)
    {
        if (!Object.HasStateAuthority ||
            IsDead ||
            IsExhausted ||
            amount <= 0f ||
            CurrentStamina <= 0f)
        {
            return false;
        }

        if (!Pawntom.Player.Core.CheatModifiers.ConsumesStamina(CheatEnabled))
        {
            return true; // 치트: 쓴 것으로 치되 줄지 않는다
        }

        CurrentStamina = Mathf.Max(0f, CurrentStamina - amount);

        if (CurrentStamina <= 0f)
        {
            StartExhaustion();
        }

        return true;
    }

    public void RestoreStamina(float amount)
    {
        if (!Object.HasStateAuthority || IsDead || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
        {
            return;
        }

        CurrentStamina = Mathf.Min(MaxStamina, CurrentStamina + amount);
    }

    public bool TryStartParkour()
    {
        if (!Object.HasStateAuthority ||
            IsDead ||
            IsExhausted ||
            CurrentStamina <= 0f)
        {
            return false;
        }

        IsParkouring = true;
        IsSprinting = false;
        return true;
    }

    public void StopParkour()
    {
        if (Object.HasStateAuthority)
        {
            IsParkouring = false;
        }
    }

    private void InitializeStats()
    {
        CatData selectedCatData = FindSelectedCatData();

        MaxHealth = selectedCatData != null
            ? selectedCatData.MaxHealth
            : DefaultMaxHealth;
        MaxStamina = selectedCatData != null
            ? selectedCatData.MaxStamina
            : DefaultMaxStamina;
        StaminaRegenRate = selectedCatData != null
            ? selectedCatData.StaminaRegenRate
            : DefaultStaminaRegenRate;
        SprintStaminaCost = selectedCatData != null
            ? selectedCatData.SprintStaminaCost
            : DefaultSprintStaminaCost;
        JumpStaminaCost = selectedCatData != null
            ? selectedCatData.JumpStaminaCost
            : DefaultJumpStaminaCost;
        ParkourStaminaCost = selectedCatData != null
            ? selectedCatData.ParkourStaminaCost
            : DefaultParkourStaminaCost;
        ExhaustedDuration = selectedCatData != null
            ? selectedCatData.ExhaustedDuration
            : DefaultExhaustedDuration;

        CurrentHealth = MaxHealth;
        CurrentStamina = MaxStamina;

        if (selectedCatData == null)
        {
            Debug.LogWarning(
                $"[PlayerData] {SelectedCatType}에 해당하는 CatData가 없어 기본 능력치를 사용합니다."
            );
        }
    }

    private CatData FindSelectedCatData()
    {
        if (catDataList == null)
        {
            return null;
        }

        foreach (CatData catData in catDataList)
        {
            if (catData != null && catData.CatType == SelectedCatType)
            {
                return catData;
            }
        }

        return null;
    }

    private void StartExhaustion()
    {
        IsExhausted = true;
        IsSprinting = false;
        IsParkouring = false;
        ExhaustedTimer = TickTimer.CreateFromSeconds(
            Runner,
            ExhaustedDuration
        );
    }

    private void OnDeathChanged()
    {
        if (!IsDead || _deathNotified)
        {
            return;
        }

        _deathNotified = true;
        Died?.Invoke();
    }

    private void OnHealthChanged()
    {
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
    }

    private void OnStaminaChanged()
    {
        StaminaChanged?.Invoke(CurrentStamina, MaxStamina);
    }
}
