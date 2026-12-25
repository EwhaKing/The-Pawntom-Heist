using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using Hacking;
using Pawntom.EnemyBridge;
using Pawntom.Tutorial.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Pawntom.TutorialBridge
{
    /// <summary>
    /// 튜토리얼 진행 총괄. Tutorial_Scene(<see cref="SceneNames.DemoTutorialMap"/>)이 로드되면 스스로 생성되어
    /// 눈 뜨기 오프닝 → 1~8단계 대사·키 안내 → 정산 → 교신 종료 엔딩까지 이끈다.
    ///
    /// <para><b>구성</b></para>
    /// <list type="bullet">
    /// <item><see cref="TutorialSequencer"/>(순수 C#): 무엇을 언제 말할지.</item>
    /// <item><see cref="TutorialSignalProbe"/>: 게임 상태 → 신호.</item>
    /// <item>뷰(대화창·키 안내·무전 아이콘·캐스팅 바·정산·눈꺼풀): 코드로 만든 UI.</item>
    /// <item><see cref="TutorialAudio"/>: 무전·자막·심장 소리.</item>
    /// </list>
    ///
    /// <para>
    /// 씬을 고치지 않고 동작하도록 씬 로드 훅에서 만든다. 씬에 이 컴포넌트를 직접 배치해 두면 그쪽이 우선이다
    /// (폰트·대체 효과음·속도를 인스펙터로 바꾸고 싶을 때).
    /// </para>
    /// <para>
    /// 각 클라이언트가 자기 로컬 플레이어 기준으로 따로 진행한다(대사·안내는 개인 화면 연출이다).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pawntom/Tutorial/Tutorial Director")]
    public sealed class TutorialDirector : MonoBehaviour
    {
        private const string EndTitle = "교신 종료";
        private const string EndSubtitle = "TUTORIAL COMPLETE";

        [Header("시작")]
        [Tooltip("눈 뜨기 오프닝을 재생한다. 끄면 바로 1-1 부터 시작한다")]
        [SerializeField] private bool playOpening = true;

        [Tooltip("로컬 플레이어가 스폰되기를 이만큼 기다린다. 넘으면 플레이어 없이 진행한다(씬 단독 미리보기용)")]
        [SerializeField, Min(0f)] private float waitForPlayerSeconds = 12f;

        [Header("대사 속도 (글자/초)")]
        [SerializeField, Min(1f)] private float commandCharactersPerSecond = 22f;
        [SerializeField, Min(1f)] private float catCharactersPerSecond = 27f;

        [Header("표시")]
        [Tooltip("비우면 TMP 기본 폰트(NanumBarunpenR SDF)")]
        [SerializeField] private TMP_FontAsset fontOverride;

        [Header("길 안내")]
        [Tooltip("켜면 바닥 화살표와 함께 예전 연초록 안내 상자도 띄운다")]
        [SerializeField] private bool showGuideBoxes = false;

        [Header("사망 후 재개")]
        [Tooltip("죽은 뒤 사망 대사를 들려주고 화면이 어두워지기까지의 시간")]
        [SerializeField, Min(0f)] private float respawnDelaySeconds = 3.5f;

        [Header("종료")]
        [Tooltip("'교신 종료' 카드를 보여 준 뒤 메인(로비) 화면으로 돌아가기까지의 시간")]
        [SerializeField, Min(0f)] private float endCardHoldSeconds = 2.5f;

        [Header("경비견 투시 (6단계)")]
        [Tooltip("6-1 순찰 안내 대사가 끝난 뒤 경비견의 붉은 실루엣이 사라지기까지의 시간(초)")]
        [SerializeField, Min(0f)] private float enemyGlowLingerSeconds = 5f;

        [Header("정산")]
        [Tooltip("출발 버튼을 누른 뒤 정산 창을 띄우기까지의 시간(출발 버튼 경로는 0.3초로 부른다)")]
        [SerializeField, Min(0f)] private float settlementDelay = 1.2f;

        [Tooltip("정산이 뜨기 전에 화면이 까맣게 페이드되는 시간(초)")]
        [SerializeField, Min(0.1f)] private float settlementFadeSeconds = 0.9f;

        private static bool _bootstrapRegistered;

        private TutorialSequencer _sequencer;
        private TutorialSignalProbe _probe;
        private TutorialAudio _audio;
        private TutorialUIFactory _factory;

        private TutorialDialogueView _dialogue;
        private TutorialHintView _hints;
        private TutorialRadioIndicatorView _radio;
        private TutorialCastBarView _castBar;
        private TutorialSettlementView _settlement;
        private TutorialEyelidView _eyelids;
        private TutorialGuideMarker _guide;


        // 전리품 방에서는 여러 개를 동시에 띄운다(_guide 가 첫째, 나머지는 여기). 구역용보다 작은 상자를 쓴다.
        private const int MaxItemGuides = 4;
        private const float ItemGuideMinWidth = 0.7f;
        private const float ItemGuideMinHeight = 0.9f;
        private TutorialGuideMarker[] _extraGuides = new TutorialGuideMarker[0];
        private readonly List<Bounds> _itemGuideBounds = new List<Bounds>(MaxItemGuides);
        private TutorialDeathFlow _deathFlow;
        private Func<TutorialSignal, bool> _canResolveGuide;
        private bool _controlEverEnabled;
        private float _nextGuideUpdate;

        // 6-1 순찰 안내 대사 동안 경비견을 벽 너머 붉은 실루엣으로 비춘다. 대사가 끝난 뒤에도 잠깐 남긴다.
        private const string EnemyGlowBeatId = "6-1";
        private const float EnemyGlowRefreshSeconds = 0.5f;
        private Coroutine _enemyGlowRoutine;
        private float _enemyGlowEndTime;
        private bool _enemyGlowDialogueDone;

        private bool _directorLock;
        private bool _dialogueHold;
        private bool _settlementOpening;

        // 7-13 이후 출발 버튼에 띄우는 초록 안내 상자. 버튼은 움직이지 않으므로 범위를 한 번만 구해 둔다.
        private const string EscapeGuideBeatId = "7-13";
        private EscapeButtonInteraction _escapeButton;
        private Bounds _escapeButtonBounds;
        private float _nextEscapeButtonSearch;
        private bool _ending;
        private float _nextLockReassert;

        /// <summary>지금 씬에서 동작 중인 디렉터. 없으면 null.</summary>
        public static TutorialDirector Active { get; private set; }

        /// <summary>
        /// 엔딩 연출(교신 종료)이 끝났다. 8-7 "질의응답 단계로 전환"을 이 이벤트에 연결한다.
        /// </summary>
        public static event Action Completed;

        /// <summary>대사가 화면에 뜰 때. 자막 로그·음성 재생 등 외부 연동용.</summary>
        public static event Action<TutorialLine> LineShown;

        /// <summary>로컬 플레이어가 죽었을 때. 경보·사이렌 같은 연출을 끄는 데 쓴다(부활은 이후 별도로 진행된다).</summary>
        public static event Action LocalPlayerDied;

        /// <summary>사망 재시도로 단계를 처음부터 다시 시작한 직후(<see cref="ResumeStage"/>). 부서진 금고 복구 같은 연출 정리에 쓴다.</summary>
        public static event Action StageResumed;

        // 이번 사망 뒤 StageResumed 를 이미 보냈는가. 재시도 도중 예외로 못 보냈을 때 Update 가 대신 보낸다.
        private bool _stageResumedSent = true;
        private bool _deathShowingLastFrame;

        public TutorialSequencer Sequencer
        {
            get { return _sequencer; }
        }

        public Transform LocalPlayerTransform
        {
            get { return _probe != null ? _probe.LocalPlayerTransform : null; }
        }

        public InventoryManager LocalInventory
        {
            get { return _probe != null ? _probe.LocalInventory : null; }
        }

        public const string TerminalUnlockBeatId = "4-1";      // 단말기는 4-1 차례부터
        public const string SecurityNodeUnlockBeatId = "3-0";  // 분전반은 3단계부터
        public const string LockedPrompt = "아직 쓸 수 없습니다 — 지휘부 안내를 먼저 따라가세요";

        // 메인 비트 beatId 의 차례가 왔는가(그보다 앞 메인 비트가 남아 있으면 false)
        public bool HasReachedMain(string beatId)
        {
            if (_sequencer == null) return true;

            int target = _sequencer.Script.IndexOfMain(beatId);
            if (target < 0) return true;

            int pending = _sequencer.PendingMainIndex;
            return pending < 0 || pending >= target;
        }

        private Func<Component, string> _gateQuery;

        private const string TerminalCloseLockedMessage = "아직 단말기에서 나갈 수 없습니다 — 지휘부 안내를 먼저 따라가세요";

        private Func<string> _closeQuery;

        private string QueryTerminalClose()
        {
            if (_sequencer == null || _sequencer.GetMainState("4-4") == TutorialBeatState.Pending)
            {
                return null;
            }

            TutorialBeat pending = _sequencer.PendingMain;

            if (pending == null || pending.Stage != 4)
            {
                return null;
            }

            if (FindObjectsByType<ControllableWall>(FindObjectsSortMode.None).Length < 2)
            {
                return null;
            }

            return TerminalCloseLockedMessage;
        }

        private const string VaultBarrierUnlockBeatId = "6-1";
        private const float VaultBarrierInset = 1f;
        private const float VaultBarrierThickness = 0.3f;
        private const float VaultBarrierSideMargin = 0.5f;
        private const float VaultBarrierGiveUpSeconds = 15f;

        private bool _vaultBarrierPlaced;

        private void TryPlaceVaultBarrier()
        {
            if (_vaultBarrierPlaced) return;

            if (FindAnyObjectByType<TutorialStageBarrier>() != null)
            {
                _vaultBarrierPlaced = true;
                return;
            }

            Bounds zone;
            Bounds mainbase;

            if (!_probe.TryGetGuideBounds(TutorialSignal.VaultCorridorEntered, out zone) ||
                !_probe.TryGetGuideBounds(TutorialSignal.PlayerInMainbase, out mainbase))
            {
                if (Time.timeSinceLevelLoad > VaultBarrierGiveUpSeconds)
                {
                    _vaultBarrierPlaced = true;
                    Debug.LogWarning("[TutorialDirector] 금고 복도 구역이나 본부를 찾지 못해 금고 쪽 막는 벽을 세우지 않습니다.");
                }

                return;
            }

            _vaultBarrierPlaced = true;

            // 구역에서 본부 쪽을 향한 면(플레이어가 들어오는 쪽)에 세운다.
            Vector3 toBase = mainbase.center - zone.center;
            Vector3 center = zone.center;
            Vector3 size = zone.size;

            if (Mathf.Abs(toBase.x) >= Mathf.Abs(toBase.z))
            {
                center.x = toBase.x < 0f ? zone.min.x + VaultBarrierInset : zone.max.x - VaultBarrierInset;
                size.x = VaultBarrierThickness;
                size.z += VaultBarrierSideMargin * 2f;
            }
            else
            {
                center.z = toBase.z < 0f ? zone.min.z + VaultBarrierInset : zone.max.z - VaultBarrierInset;
                size.z = VaultBarrierThickness;
                size.x += VaultBarrierSideMargin * 2f;
            }

            TutorialStageBarrier.Create(gameObject.scene, new Bounds(center, size), VaultBarrierUnlockBeatId);
        }

        private string QueryInteractionGate(Component target)
        {
            if (target is ControlMachine && !HasReachedMain(TerminalUnlockBeatId))
            {
                return LockedPrompt;
            }

            return null;
        }

        /// <summary>디렉터 자신이 조작을 막고 있는가(오프닝·정산·엔딩). 분전반·금고 상호작용을 막는 데 쓴다.</summary>
        public bool IsControlLockedByDirector
        {
            get { return _directorLock; }
        }

        // ───────────── 자동 생성 ─────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active = null;
            Completed = null;
            LineShown = null;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _bootstrapRegistered = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterBootstrap()
        {
            if (_bootstrapRegistered)
            {
                return;
            }

            _bootstrapRegistered = true;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != SceneNames.DemoTutorialMap)
            {
                return;
            }

            if (FindAnyObjectByType<TutorialDirector>(FindObjectsInactive.Include) != null)
            {
                return; // 씬에 직접 배치된 디렉터가 우선
            }

            GameObject host = new GameObject(nameof(TutorialDirector));
            SceneManager.MoveGameObjectToScene(host, scene); // 씬을 떠나면 함께 사라지도록
            host.AddComponent<TutorialDirector>();

            Debug.Log("[TutorialDirector] " + scene.name + " 진입 — 튜토리얼을 시작합니다.");
        }

        // ───────────── 수명 ─────────────

        private void Awake()
        {
            if (Active != null && Active != this)
            {
                Destroy(gameObject);
                return;
            }

            Active = this;
            // 게임 코드는 튜토리얼을 직접 보지 않고 이 모드만 본다(사망 시 관전 대신 재시도, 체크포인트 복원 허용 등).
            ScriptedSessionMode.Enter(this);

            _audio = GetOrAdd<TutorialAudio>();
            _probe = GetOrAdd<TutorialSignalProbe>();

            TutorialScript script = TutorialScriptLibrary.CreateDefault();

            if (FindAnyObjectByType<TutorialSecurityNode>() == null)
            {
                Debug.LogWarning("[TutorialDirector] 씬에 TutorialSecurityNode(분전반)가 없습니다 — 3단계 3-1 에서 진행이 멈춥니다. " +
                                 "분전반을 배치하거나, 미리보기는 F10 으로 강제 진행하세요.");
            }
            BuildViews(script);

            _sequencer = new TutorialSequencer(script);
            _sequencer.LineStarted += HandleLineStarted;
            _sequencer.ActionRequested += HandleActionRequested;
            _sequencer.BeatStarted += HandleBeatStarted;
            _sequencer.BeatSkipped += HandleBeatSkipped;
            _sequencer.MainBeatCompleted += HandleMainBeatCompleted;
            _sequencer.HintAdded += _hints.OnHintAdded;
            _sequencer.HintRemoved += _hints.OnHintRemoved;
            _sequencer.HintRecalled += _hints.OnHintRecalled;
            _sequencer.Finished += HandleFinished;

            _probe.SignalRaised += _sequencer.Raise;
            _probe.SignalRaised += HandleProbeSignal;
            GameManager.OnStateChanged += HandleGameStateChanged;

            _closeQuery = QueryTerminalClose;
            MainbaseControlUI.CloseBlocker = _closeQuery;

            _gateQuery = QueryInteractionGate;
            InteractionGate.Query = _gateQuery;

            _eyelids.SetBlackout(playOpening ? 1f : 0f);
            _eyelids.SetOpenness(playOpening ? 0f : 1f, playOpening ? 1f : 0f);
        }

        private void Start()
        {
            StartCoroutine(RunOpening());
        }

        private void OnDestroy()
        {
            if (Active != this)
            {
                return;
            }

            Active = null;
            ScriptedSessionMode.Exit(this);
            StopEnemyGlow();

            if (_probe != null && _sequencer != null)
            {
                _probe.SignalRaised -= _sequencer.Raise;
                _probe.SignalRaised -= HandleProbeSignal;
            }

            GameManager.OnStateChanged -= HandleGameStateChanged;

            if (_closeQuery != null && MainbaseControlUI.CloseBlocker == _closeQuery)
            {
                MainbaseControlUI.CloseBlocker = null;
            }

            if (_gateQuery != null && InteractionGate.Query == _gateQuery)
            {
                InteractionGate.Query = null;
            }

            HackingManager.PreferredGameType = null;
            TutorialInputLock.ForgetOwner(this);
            TutorialInputLock.ForgetOwner(_dialogue);
            GameWorldPause.ForgetOwner(this);
            GameWorldPause.ForgetOwner(_dialogue);
            Hacking.HackingGameBase.Paused = false;
            _factory?.DestroyOwnedTextures();
            _factory?.DestroyRuntimeFont();
        }

        private void Update()
        {
            TryPlaceVaultBarrier();

            bool deathShowing = _deathFlow != null && _deathFlow.IsShowing;

            // 실패 화면이 닫혔는데 재시도 알림이 못 나갔다면(재시도 도중 예외 등) 여기서 대신 보낸다.
            if (_deathShowingLastFrame && !deathShowing && !_stageResumedSent)
            {
                RaiseStageResumed();
            }

            _deathShowingLastFrame = deathShowing;

            if (_sequencer == null || deathShowing)
            {
                if (deathShowing && _guide != null)
                {
                    HideAllGuides();
                }

                return;
            }

            _sequencer.Tick(Time.unscaledDeltaTime);
            UpdateDialogueHold();
            _hints.SetDialogueIdle(_sequencer.IsDialogueIdle && !_ending);
            _probe.SetDialogueBusy(!_sequencer.IsDialogueIdle || _ending);

            // 데모 진입 경로 등이 입력을 다시 켰을 수 있다. 잠겨 있으면 가끔 다시 끈다.
            float now = Time.unscaledTime;

            if (TutorialInputLock.IsLocked && now >= _nextLockReassert)
            {
                _nextLockReassert = now + 0.5f;
                TutorialInputLock.Reassert();
            }

            if (now >= _nextGuideUpdate)
            {
                _nextGuideUpdate = now + 0.2f;
                UpdateGuide();
            }

            HandleDebugKeys();
        }

        // ───────────── 외부 API ─────────────

        /// <summary>씬 배치 컴포넌트(영역·분전반·금고)가 신호를 보낸다.</summary>
        public void Raise(TutorialSignal signal)
        {
            if (_sequencer == null)
            {
                return;
            }

            _sequencer.Raise(signal);
        }

        public void ShowCastProgress(string label, float progress)
        {
            _castBar.Show(label, progress);
        }

        public void HideCastProgress()
        {
            _castBar.Hide();
        }

        // ───────────── 오프닝 ─────────────

        private IEnumerator RunOpening()
        {
            float waited = 0f;

            while (!_probe.HasLocalPlayer && waited < waitForPlayerSeconds)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            if (!_probe.HasLocalPlayer)
            {
                Debug.LogWarning("[TutorialDirector] 로컬 플레이어가 스폰되지 않아 플레이어 없이 진행합니다(위치 기반 신호는 나지 않습니다).");
            }

            LockControl(true);

            if (playOpening)
            {
                yield return PlayEyeOpening();
            }

            _radio.SetMode(TutorialRadioIndicatorView.Mode.Idle);
            _sequencer.Raise(TutorialSignal.EyesOpened);
        }

        /// <summary>
        /// 암전 → 심장 박동 → 눈꺼풀이 살짝 떴다 감김 → 반쯤 → 깜빡 → 완전히 뜸. 흐릿함은 비네트로 걷힌다.
        /// </summary>
        private IEnumerator PlayEyeOpening()
        {
            EyelidTimeline timeline = EyelidTimeline.CreateOpening();
            float end = timeline.Duration + 0.6f;
            float time = 0f;
            bool firstBeat = false;
            bool secondBeat = false;
            bool radioCrackle = false;

            _audio.SetAmbientStatic(0.7f);

            while (time < end)
            {
                time += Time.unscaledDeltaTime;

                if (!firstBeat && time >= 0.15f)
                {
                    firstBeat = true;
                    _audio.PlayHeartbeat(1f);
                }

                if (!secondBeat && time >= 1.15f)
                {
                    secondBeat = true;
                    _audio.PlayHeartbeat(0.65f);
                }

                if (!radioCrackle && time >= 2.4f)
                {
                    radioCrackle = true;
                    _audio.PlayStatic(false);
                }

                // 처음엔 완전 암전, 꺼풀이 움직이기 직전에 암전을 걷어 꺼풀에 넘긴다.
                _eyelids.SetBlackout(1f - Mathf.Clamp01((time - 0.75f) / 0.35f));
                _eyelids.SetOpenness(timeline.Evaluate(time), timeline.Haze(time));
                yield return null;
            }

            _eyelids.SetBlackout(0f);
            _eyelids.SetOpenness(1f, 0f);
            _audio.SetAmbientStatic(0f);
        }

        // ───────────── 시퀀서 이벤트 ─────────────

        private void HandleLineStarted(TutorialLine line)
        {
            // 메인 대사는 Space·클릭으로 넘기고, 떠 있는 동안 이동·시점을 막는다.
            // 상황 대사(추격 경고·재촉 등)는 플레이 도중에 끼어들므로 막지 않고 저절로 넘긴다 — 쫓기는 중에 멈춰 세우면 그대로 잡힌다.
            TutorialBeat beat = _sequencer.CurrentBeat;
            bool waitForConfirm = beat != null && (beat.Kind == TutorialBeatKind.Main || beat.WaitsForConfirm);
            _dialogue.Show(line, waitForConfirm);
            UpdateDialogueHold();
            _radio.SetMode(line.Speaker == TutorialSpeaker.Command
                ? TutorialRadioIndicatorView.Mode.Receiving
                : TutorialRadioIndicatorView.Mode.Transmitting);
            _hints.SetDialogueIdle(false);
            LineShown?.Invoke(line);
        }

        private void HandleDialogueLineDone()
        {
            if (_deathFlow != null && _deathFlow.IsShowing) return;
            _sequencer.CompleteCurrentLine();

            if (_sequencer.CurrentLine == null && !_ending)
            {
                _radio.SetMode(TutorialRadioIndicatorView.Mode.Idle);
            }
        }

        private void HandleBeatStarted(TutorialBeat beat)
        {
            if (beat.Kind != TutorialBeatKind.Main)
            {
                Debug.Log("[TutorialDirector] 상황 대사 " + beat.Id);
                return;
            }

            _probe.ResetLookReference();
            _deathFlow?.CaptureCheckpoint(beat.Stage);

            if (beat.Id == EnemyGlowBeatId)
            {
                StartEnemyGlow();
            }

            // 단계별 미니게임을 맞춘다: 격벽 해킹(4단계)은 세 종류 중 무작위(4-7~4-10 이 걸린 종류를 안내한다),
            // 6단계 이후 금고는 Space 타이밍(DigitalSync)으로 고정한다.
            HackingManager.PreferredGameType = beat.Stage >= 6 ? HackingGameType.DigitalSync : (HackingGameType?)null;

            Debug.Log("[TutorialDirector] 비트 시작 " + beat.Id + " (" + beat.Stage + "단계)");
        }

        private void HandleMainBeatCompleted(TutorialBeat beat)
        {
            if (beat.Id == EnemyGlowBeatId && _enemyGlowRoutine != null)
            {
                // 대사 이벤트가 끝났다 — 지금부터 잠깐 더 비추고 끈다.
                _enemyGlowDialogueDone = true;
                _enemyGlowEndTime = Time.time + enemyGlowLingerSeconds;
            }
        }

        private void StartEnemyGlow()
        {
            StopEnemyGlow();
            _enemyGlowDialogueDone = false;
            _enemyGlowRoutine = StartCoroutine(EnemyGlowRoutine());
        }

        private void StopEnemyGlow()
        {
            if (_enemyGlowRoutine != null)
            {
                StopCoroutine(_enemyGlowRoutine);
                _enemyGlowRoutine = null;
            }

            EnemyXRayGlow.ApplyToAll(false);
        }

        // 경비견은 네트워크로 나중에 스폰될 수 있으므로 켜진 동안 주기적으로 새 개체에도 적용한다.
        private IEnumerator EnemyGlowRoutine()
        {
            WaitForSeconds wait = new WaitForSeconds(EnemyGlowRefreshSeconds);

            while (!_enemyGlowDialogueDone || Time.time < _enemyGlowEndTime)
            {
                EnemyXRayGlow.ApplyToAll(true);
                yield return wait;
            }

            _enemyGlowRoutine = null;
            EnemyXRayGlow.ApplyToAll(false);
        }

        private void HandleBeatSkipped(TutorialBeat beat)
        {
            Debug.Log("[TutorialDirector] 비트 건너뜀 " + beat.Id + " — 플레이어가 앞질렀거나 씬에 해당 지점이 없습니다.");
        }

        private void HandleActionRequested(TutorialLineAction action, TutorialLine line)
        {
            switch (action)
            {
                case TutorialLineAction.EnableControl:
                    _controlEverEnabled = true;
                    LockControl(false);
                    _probe.MarkControlEnabled();
                    break;
                case TutorialLineAction.OpenSettlement:
                    StartCoroutine(OpenSettlement(settlementDelay));
                    break;
                case TutorialLineAction.RevealSettlement:
                    _settlement.Reveal(HandleSettlementRevealed);
                    break;
                case TutorialLineAction.EndTransmission:
                    StartCoroutine(PlayEnding());
                    break;
            }
        }

        private void HandleFinished()
        {
            Debug.Log("[TutorialDirector] 대본 진행 완료");
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            if (_deathFlow != null && _deathFlow.IsShowing) return;
            // 출발 버튼으로 정식 결과 상태가 되면 그 시점에 정산을 띄운다(7-10 경로보다 먼저 올 수 있다).
            if (next == GameState.Result)
            {
                // 출발 버튼을 누른 순간 사이렌과 붉은 화면을 끈다(서서히 잦아든다).
                TutorialCatnipAlarm alarm = FindFirstObjectByType<TutorialCatnipAlarm>();

                if (alarm != null && alarm.IsRunning)
                {
                    alarm.Stop();
                }

                StartCoroutine(OpenSettlement(0.3f));
            }
        }

        // 앞 단계를 건너뛰고 금고로 먼저 와도 앞 비트를 건너뜀 처리하지 않는다. 필수 비트는 순서대로 다 재생하고,
        // 안내 상자(TutorialGuidePlanner)가 아직 안 한 가장 이른 단계로 데려간다.
        private void HandleProbeSignal(TutorialSignal signal)
        {
            if (signal == TutorialSignal.PlayerDied)
            {
                StopEnemyGlow();
                LocalPlayerDied?.Invoke();
            }
        }

        // ───────────── 정산 ─────────────

        private IEnumerator OpenSettlement(float delay)
        {
            if (_settlementOpening || _settlement.IsOpen)
            {
                yield break;
            }

            _settlementOpening = true;
            LockControl(true);

            yield return new WaitForSecondsRealtime(delay);

            // 화면이 까맣게 페이드된 뒤 정산이 뜬다(눈꺼풀 연출 없이 검은 화면만).
            float fade = 0f;

            while (fade < 1f)
            {
                fade += Time.unscaledDeltaTime / settlementFadeSeconds;
                _eyelids.SetBlackout(fade);
                yield return null;
            }

            // 정산의 검은 바탕이 이어받고, 위에 덮었던 검은 막은 걷는다(같은 프레임이라 깜빡임이 없다).
            _settlement.Open(BuildSettlementEntries());
            _eyelids.SetBlackout(0f);
            _audio.PlaySquelch();

            yield return new WaitForSecondsRealtime(0.6f);

            _sequencer.Raise(TutorialSignal.SettlementShown);
        }

        private void HandleSettlementRevealed()
        {
            _sequencer.Raise(TutorialSignal.SettlementRevealed);
        }

        private List<TutorialSettlementView.Entry> BuildSettlementEntries()
        {
            // 가방에 든 것 + 본부 안 바닥에 내려둔 것. 같은 아이템은 "이름 ×N" 한 줄로 묶는다(정산 창은 4줄까지).
            List<int> itemIds = new List<int>(8);
            InventoryManager inventory = _probe.LocalInventory;

            if (inventory != null && inventory.Object != null && inventory.Object.IsValid)
            {
                for (int i = 0; i < InventoryManager.MaxSlotCount; i++)
                {
                    int itemId = inventory.Slots[i];

                    if (itemId != InventoryManager.EmptySlot)
                    {
                        itemIds.Add(itemId);
                    }
                }
            }

            MainbaseZone[] bases = FindObjectsByType<MainbaseZone>(FindObjectsSortMode.None);

            if (bases.Length > 0)
            {
                foreach (NetworkItem item in FindObjectsByType<NetworkItem>(FindObjectsSortMode.None))
                {
                    if (item == null || item.Object == null || !item.Object.IsValid || item.IsPickedUp)
                    {
                        continue;
                    }

                    for (int b = 0; b < bases.Length; b++)
                    {
                        if (bases[b].ContainsPoint(item.transform.position))
                        {
                            itemIds.Add(item.ItemId);
                            break;
                        }
                    }
                }
            }

            const int MaxRows = 4;
            List<int> order = new List<int>(8);
            Dictionary<int, int> counts = new Dictionary<int, int>(8);

            foreach (int itemId in itemIds)
            {
                if (counts.ContainsKey(itemId))
                {
                    counts[itemId]++;
                }
                else
                {
                    counts[itemId] = 1;
                    order.Add(itemId);
                }
            }

            List<TutorialSettlementView.Entry> entries = new List<TutorialSettlementView.Entry>(MaxRows);
            int restCount = 0;
            int restValue = 0;

            for (int i = 0; i < order.Count; i++)
            {
                int itemId = order[i];
                int count = counts[itemId];
                ItemData data = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemData(itemId) : null;
                string itemName = data != null && !string.IsNullOrEmpty(data.itemName) ? data.itemName : "아이템 #" + itemId;
                int value = (data != null ? data.sellPrice : 0) * count;

                // 마지막 줄은 남은 종류를 합쳐 "그 외"로 보여 합계가 빠지지 않게 한다.
                if (i >= MaxRows - 1 && order.Count > MaxRows)
                {
                    restCount += count;
                    restValue += value;
                    continue;
                }

                entries.Add(new TutorialSettlementView.Entry
                {
                    Name = count > 1 ? itemName + " ×" + count : itemName,
                    Value = value
                });
            }

            if (restCount > 0)
            {
                entries.Add(new TutorialSettlementView.Entry { Name = "그 외 " + restCount + "개", Value = restValue });
            }

            return entries;
        }

        // ───────────── 엔딩 ─────────────

        /// <summary>
        /// 8-7 이후: 무전 아이콘 비활성화 → 교신 종료 잡음 → 눈이 감기며 암전 → "교신 종료" → <see cref="Completed"/>.
        /// </summary>
        private IEnumerator PlayEnding()
        {
            _ending = true;
            LockControl(true);

            _radio.SetMode(TutorialRadioIndicatorView.Mode.Disabled);
            _audio.PlaySquelch();
            _audio.PlayStatic(true);
            _hints.HideAll();

            yield return new WaitForSecondsRealtime(1.4f);

            // 눈꺼풀 연출 없이 검은 화면만 페이드한다. 정산 패널은 그 아래에서 가려진다.
            float fade = 0f;

            while (fade < 1f)
            {
                fade += Time.unscaledDeltaTime / 0.6f;
                _eyelids.SetBlackout(fade);
                yield return null;
            }

            _settlement.Close(); // 이미 검은 막에 가려져 있다

            _radio.SetMode(TutorialRadioIndicatorView.Mode.Hidden);

            // 검은 화면 위에 글자가 하나씩 떨어지는 MISSION COMPLETE 연출. 끝날 때까지 기다린다.
            _missionComplete.Play();

            while (!_missionComplete.IsDone)
            {
                yield return null;
            }

            Debug.Log("[TutorialDirector] 튜토리얼 완료 — 질의응답 단계로 전환합니다(Completed 이벤트).");
            Completed?.Invoke();

            // 카드를 잠시 보여 준 뒤 메인(로비) 화면으로 돌아간다. 씬이 바뀌면 이 디렉터도 함께 사라진다.
            yield return new WaitForSecondsRealtime(Mathf.Min(endCardHoldSeconds, 1f)); // 연출 자체에 유지 시간이 들어 있다
            _ = GameManager.Instance.ReturnToMainMenuAsync();
        }

        // ───────────── 내부 ─────────────

        private void BuildViews(TutorialScript script)
        {
            _factory = new TutorialUIFactory(fontOverride);

            Canvas hud = _factory.CreateCanvas("TutorialHudCanvas", TutorialTheme.HudSortingOrder, transform);
            Canvas overlay = _factory.CreateCanvas("TutorialOverlayCanvas", TutorialTheme.OverlaySortingOrder, transform);

            int maxTextLength = 16;
            Dictionary<string, string> tokens = TutorialKeyLabels.Build();

            // 튜토리얼에 나올 글자를 전용 아틀라스에 미리 굽는다(대사·안내·고정 문구·잡음 기호·숫자).
            System.Text.StringBuilder glyphs = new System.Text.StringBuilder(4096);
            glyphs.Append(TutorialTheme.CommandName).Append(TutorialTheme.CatName)
                .Append("RX 수신 TX 발신 RADIO 수신 중 발신 중 대기 교신 종료 TUTORIAL COMPLETE")
                .Append("정산 가져온 전리품 가방이 비어 있습니다 합계 G 정산 완료 아이템 # 분전반 접속 중 %")
                .Append("격벽 탭 클릭 클릭해서 해킹 더블클릭해서 열기")
                .Append("MISSION COMPLETE 교신 종료  ·  TUTORIAL COMPLETE")
                .Append("0123456789").Append(RadioNoiseText.Glyphs);

            foreach (TutorialLine line in script.AllLines())
            {
                maxTextLength = Mathf.Max(maxTextLength, line.Text.Length);
                glyphs.Append(line.Text);

                if (line.HasHint)
                {
                    glyphs.Append(TutorialHintFormatter.Plain(line.Hint, tokens));
                }
            }

            _factory.Prewarm(glyphs.ToString());

            _castBar = hud.gameObject.AddComponent<TutorialCastBarView>();
            _castBar.Build(_factory, hud.transform);

            _settlement = hud.gameObject.AddComponent<TutorialSettlementView>();
            _settlement.Build(_factory, hud.transform, _audio);

            _hints = hud.gameObject.AddComponent<TutorialHintView>();
            _hints.Build(_factory, hud.transform, tokens, _audio);

            _dialogue = hud.gameObject.AddComponent<TutorialDialogueView>();
            _dialogue.Build(_factory, hud.transform, _audio, maxTextLength, HandleDialogueLineDone);
            _dialogue.SetSpeeds(commandCharactersPerSecond, catCharactersPerSecond);

            _radio = hud.gameObject.AddComponent<TutorialRadioIndicatorView>();
            _radio.Build(_factory, hud.transform);

            _missionComplete = overlay.gameObject.AddComponent<TutorialMissionCompleteView>();
            _missionComplete.Build(_factory, overlay,
                letter => _audio?.PlayBlip(Pawntom.Tutorial.Core.TutorialSpeaker.Command),
                () => _audio?.PlaySquelch());

            _terminalGuide = overlay.gameObject.AddComponent<TutorialTerminalGuideView>();
            _terminalGuide.Build(_factory, overlay);

            _guide = GetOrAdd<TutorialGuideMarker>();
            _guide.Build();

            _extraGuides = new TutorialGuideMarker[MaxItemGuides - 1];

            for (int i = 0; i < _extraGuides.Length; i++)
            {
                GameObject holder = new GameObject("TutorialGuideExtra" + i);
                holder.transform.SetParent(transform, false);
                _extraGuides[i] = holder.AddComponent<TutorialGuideMarker>();
                _extraGuides[i].Build();
            }

            _canResolveGuide = _probe.CanResolveGuide; // 대리자는 한 번만 만든다(주기 호출마다 할당하지 않도록)

            _eyelids = overlay.gameObject.AddComponent<TutorialEyelidView>();
            _eyelids.Build(_factory, overlay.transform);

            _deathFlow = GetOrAdd<TutorialDeathFlow>();
            _deathFlow.Build(this, _factory);
        }

        public void SuspendForDeath()
        {
            // 사망 처리는 실패 연출(TutorialDeathFlow)이 맡는다. 경보·소집 같은 연출은 여기서 끈다.
            _stageResumedSent = false;
            LocalPlayerDied?.Invoke();
            StopAllCoroutines();
            LockControl(true);
            _dialogue.Close();
            _hints.HideAll();
            _castBar.Hide();
            _settlement.Close();
            HideAllGuides();
            _radio.SetMode(TutorialRadioIndicatorView.Mode.Hidden);
            _eyelids.SetBlackout(0f);
            _eyelids.SetOpenness(1f, 0f);
            _probe.enabled = false;
        }

        public void ResumeStage(int stage)
        {
            _ending = _settlementOpening = false;
            _dialogue.Close();
            _dialogueHold = false;
            TutorialInputLock.Release(_dialogue);
            GameWorldPause.Release(_dialogue);
            Hacking.HackingGameBase.Paused = false;
            _probe.ResetForRetry();
            _probe.enabled = true;
            _controlEverEnabled = true;
            LockControl(false);
            _radio.SetMode(TutorialRadioIndicatorView.Mode.Idle);

            try
            {
                _sequencer.RestartStage(stage);
            }
            finally
            {
                RaiseStageResumed();
            }
        }

        // 구독자 하나가 예외를 내도 나머지(금고 복구·적 초기화)는 실행되게 하나씩 부른다.
        private void RaiseStageResumed()
        {
            _stageResumedSent = true;
            Action handlers = StageResumed;

            if (handlers == null)
            {
                return;
            }

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        /// <summary>
        /// 다음 목적지에 연초록 안내 상자를 띄운다. 조작이 허용된 뒤부터, 엔딩·정산 전까지만.
        /// </summary>
        // ───────────── 터미널 안에서 누를 곳 안내 ─────────────

        private float _holdReleaseWait;
        private TutorialMissionCompleteView _missionComplete;
        private TutorialTerminalGuideView _terminalGuide;
        private MainbaseControlUI _terminalUi;
        private float _nextTerminalUiSearch;

        private const string TerminalLabelTab = "격벽 탭 클릭";
        private const string TerminalLabelHack = "클릭해서 해킹";
        private const string TerminalLabelOpen = "더블클릭해서 열기";
        private const string TerminalLabelClose = "더블클릭해서 닫기";

        /// <summary>
        /// 터미널이 열려 있는 동안, 지금 눌러야 할 곳(탭 → 격벽 버튼)을 초록 틀로 가리킨다.
        /// 해금됐지만 닫힌 격벽이 있으면 그것을 더블클릭으로 열게 하고, 없으면 붉은(잠긴) 격벽을 클릭해 해킹하게 한다.
        /// 격벽 탭이 아닌 화면이면 먼저 탭을 가리킨다. 4-6(격벽 안내)이 시작된 뒤에만 나온다.
        /// </summary>
        private void UpdateTerminalGuide()
        {
            if (_terminalGuide == null)
            {
                return;
            }

            if (!TryGetTerminalGuide(out RectTransform target, out string label))
            {
                _terminalGuide.Hide();
                return;
            }

            _terminalGuide.Show(target, label);
        }

        private bool TryGetTerminalGuide(out RectTransform target, out string label)
        {
            target = null;
            label = null;

            // 대사가 끝난 뒤에 띄운다(대사가 뜨는 동안에는 막과 틀이 화면을 가리지 않는다).
            if (!_controlEverEnabled || _ending || _directorLock || HackingManager.AnyHackingActive || !_sequencer.IsDialogueIdle)
            {
                return false;
            }

            TutorialBeatState gateState = _sequencer.GetMainState("4-4");

            if (gateState != TutorialBeatState.Playing && gateState != TutorialBeatState.Done)
            {
                return false;
            }

            if (_terminalUi == null)
            {
                if (Time.unscaledTime < _nextTerminalUiSearch)
                {
                    return false;
                }

                _nextTerminalUiSearch = Time.unscaledTime + 1f;
                _terminalUi = FindFirstObjectByType<MainbaseControlUI>(FindObjectsInactive.Include);

                if (_terminalUi == null)
                {
                    return false;
                }
            }

            if (!_terminalUi.IsOpen)
            {
                return false;
            }

            // 해야 할 일이 남았는지 먼저 본다: 해금됐지만 닫힌 격벽 → 더블클릭, 없으면 잠긴 격벽 → 해킹.
            bool secondPhaseOver = _sequencer.GetMainState("4-14") != TutorialBeatState.Pending;
            bool closeLesson = _sequencer.GetMainState("4-14") == TutorialBeatState.Done &&
                               _sequencer.GetMainState("4-14b") == TutorialBeatState.Pending;
            WallControlButtonUI closeTarget = null;
            ControllableWall firstDoor = _sequencer.GetMainState("4-11") == TutorialBeatState.Pending ? _probe.FirstDoorWall() : null;

            WallControlButtonUI openTarget = null;
            WallControlButtonUI hackTarget = null;
            WallControlButtonUI hackFirst = null;
            var buttons = WallControlButtonUI.Active;

            for (int i = 0; i < buttons.Count; i++)
            {
                WallControlButtonUI button = buttons[i];
                ControllableWall wall = button != null ? button.TargetWall : null;

                if (wall == null)
                {
                    continue;
                }

                if (wall.IsUnlocked)
                {
                    if (!wall.IsOpen && openTarget == null)
                    {
                        openTarget = button;
                    }
                    
                    if (wall.IsOpen && closeTarget == null)
                    {
                        closeTarget = button;
                    }
                }
                else
                {
                    if (hackTarget == null)
                    {
                        hackTarget = button;
                    }

                    if (wall == firstDoor)
                    {
                        hackFirst = button;
                    }
                }
            }

            WallControlButtonUI pick = null;
            string pickLabel = null;

            if (closeLesson && closeTarget != null)
            {
                pick = closeTarget;
                pickLabel = TerminalLabelClose;
            }

            else if (openTarget != null)

            if (openTarget != null)
            {
                pick = openTarget;
                pickLabel = TerminalLabelOpen;
            }
            else if (hackTarget != null && !secondPhaseOver)
            {
                pick = hackFirst != null ? hackFirst : hackTarget;
                pickLabel = TerminalLabelHack;
            }

            // 격벽 버튼이 안 보이는 화면(다른 탭)이면 격벽 탭부터 누르게 한다.
            if (_terminalUi.CurrentTab != MainbaseControlUI.Tab.Wall)
            {
                // 누를 격벽이 남아 있을 때만(할 일이 없는데 탭만 가리키지 않는다).
                bool wallsLeft = false;
                ControllableWall[] all = FindObjectsByType<ControllableWall>(FindObjectsSortMode.None);

                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && ((!all[i].IsUnlocked && !secondPhaseOver) || (all[i].IsUnlocked && !all[i].IsOpen) ||
                                           (closeLesson && all[i].IsUnlocked && all[i].IsOpen)))
                    {
                        wallsLeft = true;
                        break;
                    }
                }

                if (!wallsLeft)
                {
                    return false;
                }

                target = _terminalUi.GetTabRect(MainbaseControlUI.Tab.Wall);
                label = TerminalLabelTab;
                return target != null;
            }

            if (pick == null)
            {
                return false;
            }

            target = (RectTransform)pick.transform;
            label = pickLabel;
            return true;
        }

        private void UpdateGuide()
        {
            UpdateTerminalGuide();

            Transform player = _probe.LocalPlayerTransform;

            if (!_controlEverEnabled || _ending || _directorLock || player == null)
            {
                HideAllGuides();
                return;
            }

            // 전리품 방: 화살표는 가장 가까운 물건으로, 상자는 옵션이 켜져 있을 때만
            int itemCount = Mathf.Min(_probe.CollectLootRoomGuide(_itemGuideBounds), MaxItemGuides);

            if (itemCount > 0)
            {
                int nearest = 0;
                float nearestSqr = float.MaxValue;

                for (int i = 0; i < MaxItemGuides; i++)
                {
                    TutorialGuideMarker marker = i == 0 ? _guide : _extraGuides[i - 1];

                    if (i >= itemCount)
                    {
                        marker.Hide();
                        continue;
                    }

                    float sqr = (_itemGuideBounds[i].center - player.position).sqrMagnitude;

                    if (sqr < nearestSqr)
                    {
                        nearestSqr = sqr;
                        nearest = i;
                    }

                    if (showGuideBoxes) marker.Show(_itemGuideBounds[i], player.position, ItemGuideMinWidth, ItemGuideMinHeight);
                    else marker.Hide();
                }

                PathGuide.Show(this, player, _itemGuideBounds[nearest]);
                return;
            }

            HideExtraGuides();

            Bounds escapeBounds;

            if (TryGetEscapeButtonGuide(out escapeBounds))
            {
                ShowMainGuide(player, escapeBounds, EscapeGuideMinSize, EscapeGuideMinSize);
                return;
            }

            TutorialSignal target = TutorialGuidePlanner.Choose(_sequencer, _canResolveGuide);
            Bounds bounds;

            if (target != TutorialSignal.None && _probe.TryGetGuideBounds(target, out bounds))
            {
                ShowMainGuide(player, bounds, 1f, 2f);
            }
            else
            {
                _guide.Hide();
                PathGuide.Hide(this);
            }
        }

        private void ShowMainGuide(Transform player, Bounds bounds, float boxMinWidth, float boxMinHeight)
        {
            PathGuide.Show(this, player, bounds);

            if (showGuideBoxes) _guide.Show(bounds, player.position, boxMinWidth, boxMinHeight);
            else _guide.Hide();
        }

        private const float EscapeGuideMinSize = 0.5f;

        /// <summary>
        /// 7-13(본부 도착, 출발 버튼 안내)이 시작된 뒤 정산이 뜨기 전까지, 출발 버튼의 범위를 준다.
        /// 캣닢 없이 눌러 거절돼도(7-14) 정산이 뜨기 전이면 계속 가리킨다.
        /// </summary>
        private bool TryGetEscapeButtonGuide(out Bounds bounds)
        {
            bounds = default;

            TutorialBeatState state = _sequencer.GetMainState(EscapeGuideBeatId);

            if ((state != TutorialBeatState.Playing && state != TutorialBeatState.Done) ||
                _settlementOpening || _settlement.IsOpen)
            {
                return false;
            }

            if (_escapeButton == null)
            {
                // 못 찾았으면 1초에 한 번만 다시 찾는다(UpdateGuide 는 매 프레임 돈다).
                if (Time.unscaledTime < _nextEscapeButtonSearch)
                {
                    return false;
                }

                _nextEscapeButtonSearch = Time.unscaledTime + 1f;
                _escapeButton = FindFirstObjectByType<EscapeButtonInteraction>();

                if (_escapeButton == null)
                {
                    return false;
                }

                Renderer[] renderers = _escapeButton.GetComponentsInChildren<Renderer>();
                bool has = false;

                for (int i = 0; i < renderers.Length; i++)
                {
                    if (!has)
                    {
                        _escapeButtonBounds = renderers[i].bounds;
                        has = true;
                    }
                    else
                    {
                        _escapeButtonBounds.Encapsulate(renderers[i].bounds);
                    }
                }

                if (!has)
                {
                    _escapeButtonBounds = new Bounds(_escapeButton.transform.position, Vector3.one * EscapeGuideMinSize);
                }

                _escapeButtonBounds.Expand(0.12f);
            }

            bounds = _escapeButtonBounds;
            return true;
        }

        private void HideExtraGuides()
        {
            for (int i = 0; i < _extraGuides.Length; i++)
            {
                if (_extraGuides[i] != null)
                {
                    _extraGuides[i].Hide();
                }
            }
        }

        private void HideAllGuides()
        {
            _guide.Hide();
            HideExtraGuides();
        }

        /// <summary>
        /// 넘기기를 기다리는 메인 대사가 떠 있으면 이동·시점을 막는다. 대사 창이 소유자다(오프닝·정산 잠금과 별개).
        /// 풀 때는 넘기기에 쓴 Space 를 뗀 뒤에 푼다 — 누른 채로 풀면 다음 틱에 "새로 눌림"으로 읽혀 점프가 나간다.
        /// </summary>
        private void UpdateDialogueHold()
        {
            if (_dialogue.IsHoldingPlayer)
            {
                if (!_dialogueHold)
                {
                    _dialogueHold = true;
                    TutorialInputLock.Acquire(_dialogue);
                    GameWorldPause.Acquire(_dialogue); // 대사만 움직이고 적·상호작용 대상은 멈춘다
                }
            }
            else if (_dialogueHold)
            {
                // 넘기기에 쓴 Space 를 뗀 뒤에 푼다. 그런데 Space 가 눌린 채로 읽히면(창 포커스를 잃어 키 상태가 남는 등)
                // 영원히 못 풀어 게임이 멈춘 것처럼 된다 — 3초가 지나도 안 풀리면 강제로 풀고 기록을 남긴다.
                if (!TutorialDialogueView.IsConfirmHeld())
                {
                    _dialogueHold = false;
                    _holdReleaseWait = 0f;
                    TutorialInputLock.Release(_dialogue);
                    GameWorldPause.Release(_dialogue);
                }
                else
                {
                    _holdReleaseWait += Time.unscaledDeltaTime;

                    if (_holdReleaseWait >= 3f)
                    {
                        Debug.LogWarning("[TutorialDirector] 넘기기 키가 3초 넘게 눌린 것으로 읽혀 대사 정지를 강제로 풀었습니다(멈춤 방지).");
                        _dialogueHold = false;
                        _holdReleaseWait = 0f;
                        TutorialInputLock.Release(_dialogue);
                        GameWorldPause.Release(_dialogue);
                    }
                }
            }

            // 대사를 읽는 동안 해킹 미니게임의 제한 시간이 흐르지 않게 멈춘다. 넘기기에 쓴 Space 를 뗀 뒤에 다시 돌린다
            // (누른 채로 풀면 그 Space 가 타이밍 미니게임 입력으로 읽힌다).
            Hacking.HackingGameBase.Paused = _dialogueHold;
        }

        private void LockControl(bool locked)
        {
            if (_directorLock == locked)
            {
                return;
            }

            _directorLock = locked;

            if (locked)
            {
                TutorialInputLock.Acquire(this);
                GameWorldPause.Acquire(this); // 오프닝·정산·엔딩·부활 연출 중에도 월드는 멈춘다
            }
            else
            {
                TutorialInputLock.Release(this);
                GameWorldPause.Release(this);
            }
        }

        private T GetOrAdd<T>() where T : Component
        {
            T component = GetComponent<T>();
            return component != null ? component : gameObject.AddComponent<T>();
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void HandleDebugKeys()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
            {
                return;
            }

            // F9: 타자 출력/머무름 건너뛰기. F10: 지금 기다리는 비트를 트리거 없이 강제 진행(씬에 지점이 없을 때 미리보기용).
            if (keyboard.f9Key.wasPressedThisFrame)
            {
                _dialogue.SkipTyping();
            }

            if (keyboard.f10Key.wasPressedThisFrame)
            {
                if (_sequencer.CurrentLine != null)
                {
                    _dialogue.SkipTyping();
                    _dialogue.SkipTyping();
                }
                else
                {
                    TutorialBeat pending = _sequencer.PendingMain;
                    Debug.Log("[TutorialDirector] (디버그) 강제 진행: " + (pending != null ? pending.Id : "없음"));
                    _sequencer.ForceAdvance();
                }
            }
        }
    }
}
