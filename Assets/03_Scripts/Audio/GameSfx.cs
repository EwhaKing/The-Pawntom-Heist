using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 효과음을 내는 곳. 어디서나 <see cref="Play"/>(화면·무전처럼 귀에 바로 들리는 소리),
/// <see cref="PlayAt"/>(세상의 한 지점에서 나는 소리), <see cref="Loop"/>(계속 나는 소리)로 부른다.
/// <list type="bullet">
/// <item>소리는 모두 녹음 파일이다. 파일과 크기는 <see cref="SfxBank"/> 에 있고, 여기서 만들어 내지 않는다.</item>
/// <item>같은 소리는 매번 다른 녹음과 조금 다른 음높이로 나고, 한꺼번에 너무 많이 겹치지 않는다.</item>
/// <item>벽이나 닫힌 문 너머의 소리는 작고 둔하게 들린다.</item>
/// </list>
/// 게임이 시작될 때 스스로 생겨 씬이 바뀌어도 남는다. 소리는 각자의 컴퓨터에서만 나고 네트워크로 보내지 않는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class GameSfx : MonoBehaviour
{
    private const string BankPath = "Audio/SfxBank";
    private const int ShotVoices = 26;
    private const int LoopVoices = 18;
    private const float WallCheckSeconds = 0.15f;
    private const float WallSmoothing = 9f;   // 문이 닫히는 순간 소리가 뚝 바뀌지 않게
    private const float WallMinHeight = 2.2f; // 이보다 낮거나 좁은 것(가구, 진열장, 기둥)은 소리를 막지 않는다
    private const float WallMinWidth = 2.5f;
    private const float SameWallGap = 0.7f;   // 벽 하나가 콜라이더 여러 겹일 때 한 겹으로 센다

    public static GameSfx Instance { get; private set; }

    private sealed class Voice
    {
        public AudioSource Source;
        public AudioLowPassFilter Filter;
        public SfxBank.Entry Entry;     // null 이면 쉬는 중
        public Transform Follow;
        public bool Follows;
        public float Level;             // 부른 쪽이 정한 크기
        public float Fade;
        public float FadeTarget;
        public float FadePerSecond;
        public float WallGain;
        public float WallGainTarget;
        public float Cutoff;
        public float CutoffTarget;
        public float NextWallCheck;
        public int Ticket;              // 자리를 다시 쓸 때마다 늘어난다. 옛 손잡이가 새 소리를 건드리지 못하게 한다
    }

    private sealed class Channel
    {
        public SfxBank.Entry Entry;
        public SoundShuffle Shuffle;
        public float NextAllowed;
    }

    private readonly Voice[] _shots = new Voice[ShotVoices];
    private readonly Voice[] _loops = new Voice[LoopVoices];
    private readonly Dictionary<int, Channel> _channels = new Dictionary<int, Channel>(80);
    private readonly RaycastHit[] _hits = new RaycastHit[24];
    private readonly float[] _wallDistances = new float[24];

    private AudioListener _listener;
    private float _nextListenerSearch;

    /// <summary>귀의 위치. 듣는 카메라가 없으면 원점.</summary>
    public Vector3 Ear { get; private set; }

    /// <summary>듣는 카메라가 있는가.</summary>
    public bool HasEar { get; private set; }

#if UNITY_EDITOR
    /// <summary>자동 시험이 "무엇이 몇 번 났는가"를 확인하는 데 쓴다.</summary>
    public static readonly Dictionary<SfxId, int> PlayedCounts = new Dictionary<SfxId, int>();
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
#if UNITY_EDITOR
        PlayedCounts.Clear();
#endif
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Instance != null)
        {
            return;
        }

        SfxBank bank = Resources.Load<SfxBank>(BankPath);

        if (bank == null)
        {
            Debug.LogWarning($"[GameSfx] 효과음 목록이 없습니다: Resources/{BankPath}. 소리 없이 진행합니다.");
            return;
        }

        GameObject root = new GameObject("GameSfx");
        DontDestroyOnLoad(root);
        GameSfx sfx = root.AddComponent<GameSfx>();
        sfx.Build(bank);
        Instance = sfx;
        root.AddComponent<AmbienceSfx>();
        root.AddComponent<WorldSfx>();
        root.AddComponent<UiSfx>();
    }

    // ───────── 부르는 곳 ─────────

    /// <summary>위치 없이 귀에 바로 들리는 소리(화면, 무전, 내 몸).</summary>
    public static void Play(SfxId id, float level = 1f, float pitch = 1f)
    {
        if (Instance != null)
        {
            Instance.Shoot(id, Vector3.zero, false, level, pitch);
        }
    }

    /// <summary>세상의 한 지점에서 나는 소리. 멀거나 벽 너머면 작고 둔하게 들린다.</summary>
    public static void PlayAt(SfxId id, Vector3 position, float level = 1f, float pitch = 1f)
    {
        if (Instance != null)
        {
            Instance.Shoot(id, position, true, level, pitch);
        }
    }

    /// <summary>계속 나는 소리를 시작한다. 받은 손잡이로 크기를 바꾸거나 끈다.</summary>
    /// <param name="playedSeconds">
    /// 녹음의 어디부터 낼지: 처음부터 이만큼 이미 울린 것처럼 이어 낸다(여러 대가 같은 박자로 울려야 할 때).
    /// 음수면 매번 다른 곳에서 시작한다.
    /// </param>
    public static SfxLoop Loop(SfxId id, Vector3 position, float level = 1f, float fadeInSeconds = 0.4f, float playedSeconds = -1f)
    {
        return Instance != null ? Instance.StartLoop(id, position, null, level, fadeInSeconds, playedSeconds) : default;
    }

    /// <summary>움직이는 것을 따라다니며 계속 나는 소리를 시작한다.</summary>
    public static SfxLoop Loop(SfxId id, Transform follow, float level = 1f, float fadeInSeconds = 0.4f)
    {
        return Instance != null && follow != null
            ? Instance.StartLoop(id, follow.position, follow, level, fadeInSeconds, -1f)
            : default;
    }

    // ───────── 손잡이가 부르는 곳 ─────────

    internal bool IsLoopAlive(int index, int ticket)
    {
        return _loops[index].Ticket == ticket && _loops[index].Entry != null;
    }

    internal void SetLoopLevel(int index, int ticket, float level)
    {
        if (IsLoopAlive(index, ticket))
        {
            _loops[index].Level = Mathf.Max(0f, level);
        }
    }

    internal void MoveLoop(int index, int ticket, Vector3 position)
    {
        if (IsLoopAlive(index, ticket))
        {
            _loops[index].Source.transform.position = position;
        }
    }

    internal void StopLoop(int index, int ticket, float fadeSeconds)
    {
        if (!IsLoopAlive(index, ticket))
        {
            return;
        }

        Voice voice = _loops[index];
        voice.FadeTarget = 0f;
        voice.FadePerSecond = fadeSeconds > 0.01f ? 1f / fadeSeconds : 100f;
    }

    // ───────── 만들기 ─────────

    private void Build(SfxBank bank)
    {
        for (int i = 0; i < bank.Count; i++)
        {
            SfxBank.Entry entry = bank[i];

            if (entry.clips != null && entry.clips.Length > 0)
            {
                _channels[(int)entry.id] = new Channel { Entry = entry };
            }
        }

        for (int i = 0; i < _shots.Length; i++)
        {
            _shots[i] = CreateVoice("Shot" + i);
        }

        for (int i = 0; i < _loops.Length; i++)
        {
            _loops[i] = CreateVoice("Loop" + i);
        }
    }

    private Voice CreateVoice(string voiceName)
    {
        GameObject go = new GameObject(voiceName);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Custom;
        source.spread = 25f; // 한쪽 귀에만 꽂히지 않게 조금 퍼뜨린다
        AudioLowPassFilter filter = go.AddComponent<AudioLowPassFilter>();
        filter.enabled = false;
        return new Voice { Source = source, Filter = filter };
    }

    // ───────── 한 번 나는 소리 ─────────

    private void Shoot(SfxId id, Vector3 position, bool positional, float level, float pitch)
    {
        if (level <= 0.001f || !_channels.TryGetValue((int)id, out Channel channel))
        {
            return;
        }

        SfxBank.Entry entry = channel.Entry;
        float now = Time.unscaledTime;
        positional &= entry.IsPositional;

        if (now < channel.NextAllowed ||
            (positional && HasEar && (position - Ear).sqrMagnitude >= entry.far * entry.far))
        {
            return;
        }

        Voice voice = TakeShot(entry);

        if (voice == null)
        {
            return;
        }

        channel.NextAllowed = now + entry.cooldown;
        AudioClip clip = entry.clips[channel.Shuffle.Next(entry.clips.Length, Random.value)];

        if (clip == null)
        {
            return;
        }

        Begin(voice, entry, clip, position, positional, false);
        voice.Level = level * (1f - Random.value * entry.volumeJitter);
        voice.Fade = voice.FadeTarget = 1f;
        voice.Source.pitch = pitch * (1f + Random.Range(-entry.pitchJitter, entry.pitchJitter));
        ApplyVolume(voice);
        voice.Source.Play();
        Count(id);
    }

    /// <summary>쉬는 자리를 고른다. 같은 소리가 이미 한도만큼 나고 있으면 가장 오래된 것을 물려받는다.</summary>
    private Voice TakeShot(SfxBank.Entry entry)
    {
        Voice free = null;
        Voice oldestSame = null;
        Voice quietest = null;
        int same = 0;

        for (int i = 0; i < _shots.Length; i++)
        {
            Voice voice = _shots[i];

            if (voice.Entry == null)
            {
                free = free ?? voice;
                continue;
            }

            if (voice.Entry == entry)
            {
                same++;

                if (oldestSame == null || voice.Source.time > oldestSame.Source.time)
                {
                    oldestSame = voice;
                }
            }

            if (quietest == null || voice.Source.volume < quietest.Source.volume)
            {
                quietest = voice;
            }
        }

        return same >= entry.maxVoices ? oldestSame : free ?? quietest;
    }

    // ───────── 계속 나는 소리 ─────────

    private SfxLoop StartLoop(SfxId id, Vector3 position, Transform follow, float level, float fadeInSeconds, float playedSeconds)
    {
        if (!_channels.TryGetValue((int)id, out Channel channel))
        {
            return default;
        }

        for (int i = 0; i < _loops.Length; i++)
        {
            Voice voice = _loops[i];

            if (voice.Entry != null)
            {
                continue;
            }

            SfxBank.Entry entry = channel.Entry;
            AudioClip clip = entry.clips[channel.Shuffle.Next(entry.clips.Length, Random.value)];

            if (clip == null)
            {
                return default;
            }

            Begin(voice, entry, clip, position, entry.IsPositional, true);
            voice.Follow = follow;
            voice.Follows = follow != null;
            voice.Level = level;
            voice.Fade = 0f;
            voice.FadeTarget = 1f;
            voice.FadePerSecond = fadeInSeconds > 0.01f ? 1f / fadeInSeconds : 100f;
            voice.Source.pitch = 1f;
            ApplyVolume(voice);
            voice.Source.Play();
            voice.Source.time = playedSeconds >= 0f
                ? Mathf.Min(playedSeconds % clip.length, clip.length - 0.01f)
                : Random.value * Mathf.Max(0f, clip.length - 0.1f); // 여러 대가 같은 박자로 울리지 않게
            Count(id);
            return new SfxLoop(this, i, voice.Ticket);
        }

        Debug.LogWarning($"[GameSfx] 계속 나는 소리의 자리가 모자랍니다: {id}");
        return default;
    }

    // ───────── 매 프레임 ─────────

    private void Begin(Voice voice, SfxBank.Entry entry, AudioClip clip, Vector3 position, bool positional, bool loop)
    {
        AudioSource source = voice.Source;
        source.Stop();
        voice.Entry = entry;
        voice.Ticket++;
        voice.Follow = null;
        voice.Follows = false;
        source.clip = clip;
        source.loop = loop;
        source.spatialBlend = positional ? 1f : 0f;
        source.reverbZoneMix = positional ? 1f : 0f;
        source.ignoreListenerPause = !positional;
        source.transform.position = position;

        if (positional)
        {
            source.maxDistance = entry.far;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, entry.Rolloff);
            CheckWalls(voice);
        }
        else
        {
            voice.WallGainTarget = 1f;
            voice.CutoffTarget = SoundSpace.OpenCutoff;
        }

        voice.WallGain = voice.WallGainTarget;
        voice.Cutoff = voice.CutoffTarget;
        ApplyCutoff(voice);
    }

    private void LateUpdate()
    {
        FindEar();
        float dt = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;

        for (int i = 0; i < _shots.Length; i++)
        {
            Tick(_shots[i], dt, now);
        }

        for (int i = 0; i < _loops.Length; i++)
        {
            Tick(_loops[i], dt, now);
        }
    }

    private void Tick(Voice voice, float dt, float now)
    {
        if (voice.Entry == null)
        {
            return;
        }

        AudioSource source = voice.Source;
        voice.Fade = Mathf.MoveTowards(voice.Fade, voice.FadeTarget, voice.FadePerSecond * dt);
        bool finished = source.loop
            ? voice.Fade <= 0f && voice.FadeTarget <= 0f
            : !source.isPlaying && !AudioListener.pause;

        // 따라다니던 것이 사라졌다(스테이지 종료, 디스폰).
        if (finished || (voice.Follows && voice.Follow == null))
        {
            source.Stop();
            source.clip = null;
            voice.Entry = null;
            voice.Follow = null;
            return;
        }

        if (voice.Follows)
        {
            source.transform.position = voice.Follow.position;
        }

        if (source.spatialBlend > 0f)
        {
            if (now >= voice.NextWallCheck)
            {
                CheckWalls(voice);
            }

            float blend = 1f - Mathf.Exp(-WallSmoothing * dt);
            voice.WallGain = Mathf.Lerp(voice.WallGain, voice.WallGainTarget, blend);
            voice.Cutoff = Mathf.Lerp(voice.Cutoff, voice.CutoffTarget, blend);
            ApplyCutoff(voice);
        }

        ApplyVolume(voice);
    }

    private static void ApplyVolume(Voice voice)
    {
        float option = voice.Entry.ambient ? GameAudioVolume.Bgm : GameAudioVolume.Sfx;
        voice.Source.volume = voice.Entry.volume * voice.Level * voice.Fade * voice.WallGain * option;
    }

    private static void ApplyCutoff(Voice voice)
    {
        bool muffled = voice.Cutoff < SoundSpace.OpenCutoff * 0.9f;

        if (voice.Filter.enabled != muffled)
        {
            voice.Filter.enabled = muffled;
        }

        if (muffled)
        {
            voice.Filter.cutoffFrequency = voice.Cutoff;
        }
    }

    // ───────── 귀와 벽 ─────────

    private void FindEar()
    {
        bool listening = _listener != null && _listener.isActiveAndEnabled;

        if (!listening && Time.unscaledTime >= _nextListenerSearch)
        {
            _nextListenerSearch = Time.unscaledTime + 0.25f;
            _listener = FindListener();
            listening = _listener != null;
        }

        HasEar = listening;

        if (listening)
        {
            Ear = _listener.transform.position;
        }
    }

    // 다른 플레이어의 카메라에도 꺼진 리스너가 붙어 있다. 켜져 있는 것만 내 귀다.
    private static AudioListener FindListener()
    {
        foreach (AudioListener listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
        {
            if (listener.isActiveAndEnabled)
            {
                return listener;
            }
        }

        return null;
    }

    private void CheckWalls(Voice voice)
    {
        voice.NextWallCheck = Time.unscaledTime + WallCheckSeconds;

        if (!HasEar)
        {
            voice.WallGainTarget = 1f;
            voice.CutoffTarget = SoundSpace.OpenCutoff;
            return;
        }

        int walls = CountWalls(Ear, voice.Source.transform.position);
        voice.WallGainTarget = SoundSpace.WallGain(walls);
        voice.CutoffTarget = SoundSpace.WallCutoff(walls);
    }

    /// <summary>귀와 소리 사이에 낀 벽·닫힌 문의 수.</summary>
    private int CountWalls(Vector3 ear, Vector3 point)
    {
        Vector3 delta = point - ear;
        float distance = delta.magnitude;

        if (distance < 0.8f)
        {
            return 0;
        }

        // 바닥이나 문에 붙은 소리가 제 몸에 가리지 않도록 조금 못 미쳐 멈춘다.
        int count = Physics.RaycastNonAlloc(
            ear, delta / distance, _hits, distance - 0.45f, Physics.DefaultRaycastLayers & 1, QueryTriggerInteraction.Ignore);
        int walls = 0;

        for (int i = 0; i < count; i++)
        {
            Vector3 size = _hits[i].collider.bounds.size;

            if (size.y < WallMinHeight || Mathf.Max(size.x, size.z) < WallMinWidth)
            {
                continue;
            }

            float at = _hits[i].distance;
            bool counted = false;

            for (int k = 0; k < walls && !counted; k++)
            {
                counted = Mathf.Abs(_wallDistances[k] - at) < SameWallGap;
            }

            if (!counted)
            {
                _wallDistances[walls++] = at;
            }
        }

        return walls;
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private static void Count(SfxId id)
    {
#if UNITY_EDITOR
        PlayedCounts.TryGetValue(id, out int count);
        PlayedCounts[id] = count + 1;
#endif
    }
}

/// <summary>계속 나는 소리의 손잡이. 소리가 이미 끝났으면 무엇을 불러도 아무 일도 일어나지 않는다.</summary>
public readonly struct SfxLoop
{
    private readonly GameSfx _owner;
    private readonly int _index;
    private readonly int _ticket;

    internal SfxLoop(GameSfx owner, int index, int ticket)
    {
        _owner = owner;
        _index = index;
        _ticket = ticket;
    }

    public bool IsPlaying => _owner != null && _owner.IsLoopAlive(_index, _ticket);

    public void SetLevel(float level)
    {
        if (_owner != null)
        {
            _owner.SetLoopLevel(_index, _ticket, level);
        }
    }

    public void MoveTo(Vector3 position)
    {
        if (_owner != null)
        {
            _owner.MoveLoop(_index, _ticket, position);
        }
    }

    public void Stop(float fadeSeconds = 0.4f)
    {
        if (_owner != null)
        {
            _owner.StopLoop(_index, _ticket, fadeSeconds);
        }
    }
}
