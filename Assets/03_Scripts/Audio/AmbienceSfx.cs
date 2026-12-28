using Pawntom.Enemy.Adapters;
using Pawntom.Stage;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 지금 있는 곳의 공기. 장소마다 다른 실내음을 깔고, 방의 크기를 재서 소리의 울림을 맞춘다.
/// 큰 전시실에서는 발소리가 길게 울리고, 덕트 속에서는 짧고 단단하게 울린다.
/// </summary>
[DisallowMultipleComponent]
public sealed class AmbienceSfx : MonoBehaviour
{
    private const string MapPrefix = "Audio/Floor_";
    private const float CrossfadeSeconds = 2f;
    private const float ProbeReach = 24f;
    private const float ProbeSeconds = 0.06f;  // 한 방향씩 돌아가며 잰다
    private const float EchoSmoothing = 1.6f;

    private static readonly Vector3[] ProbeDirections = BuildDirections();

    private readonly float[] _probes = new float[ProbeDirections.Length];
    private FloorSoundMap _map;
    private AudioReverbZone _echo;
    private RoomEcho _current;
    private SfxLoop _room;
    private SfxId _roomId;
    private int _nextProbe;
    private float _nextProbeAt;
    private string _sceneName;

    /// <summary>내 귀가 있는 장소.</summary>
    public SoundPlace Place { get; private set; }

    /// <summary>이 자리의 바닥. 본부는 판마다 다른 입구에 놓이므로 지도가 아니라 본부 구역으로 안다.</summary>
    public FloorSurface SurfaceAt(Vector3 position)
    {
        if (_map == null || EnemySafeZone.Registry.Contains(position))
        {
            return FloorSurface.Concrete;
        }

        return _map.SurfaceAt(position);
    }

    private void Awake()
    {
        _echo = new GameObject("Echo").AddComponent<AudioReverbZone>();
        _echo.transform.SetParent(transform, false);
        _echo.minDistance = 400f;
        _echo.maxDistance = 500f;
        _echo.reverbPreset = AudioReverbPreset.User;
        _echo.diffusion = 100f;
        _echo.density = 100f;
        _current = RoomEcho.FromMeanDistance(5f);

        for (int i = 0; i < _probes.Length; i++)
        {
            _probes[i] = 5f;
        }

        LoadMap(SceneManager.GetActiveScene());
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
        {
            LoadMap(scene);
        }
    }

    private void LoadMap(Scene scene)
    {
        _sceneName = scene.name;
        _map = Resources.Load<FloorSoundMap>(MapPrefix + _sceneName);
    }

    private void Update()
    {
        GameSfx sfx = GameSfx.Instance;

        if (sfx == null || !sfx.HasEar)
        {
            return;
        }

        Vector3 ear = sfx.Ear;
        Place = PlaceAt(ear);
        PlayRoom(RoomSound());
        Measure(ear);
    }

    private SoundPlace PlaceAt(Vector3 ear)
    {
        if (EnemySafeZone.Registry.Contains(ear))
        {
            return SoundPlace.Headquarters;
        }

        if (_map == null)
        {
            return SoundPlace.Outside;
        }

        SoundPlace place = _map.PlaceAt(ear);

        // 문턱처럼 지도에 비어 있는 자리에서는 있던 곳의 소리를 이어 간다.
        return place != SoundPlace.Outside ? place : Place != SoundPlace.Outside ? Place : SoundPlace.Gallery;
    }

    private SfxId RoomSound()
    {
        switch (Place)
        {
            case SoundPlace.Gallery: return SfxId.AmbMuseum;
            case SoundPlace.Storage:
            case SoundPlace.Vault: return SfxId.AmbVault;
            case SoundPlace.Headquarters: return SfxId.AmbHeadquarters;
        }

        // 지도가 없는 씬: 튜토리얼은 본부와 같은 시설, 타이틀·로비는 밤 창가.
        return _sceneName != null && _sceneName.StartsWith("Tutorial") ? SfxId.AmbHeadquarters : SfxId.AmbNightWind;
    }

    private void PlayRoom(SfxId id)
    {
        if (id == _roomId && _room.IsPlaying)
        {
            return;
        }

        _room.Stop(CrossfadeSeconds);
        _room = GameSfx.Loop(id, Vector3.zero, 1f, CrossfadeSeconds);
        _roomId = id;
    }

    // ───────── 울림 ─────────

    private void Measure(Vector3 ear)
    {
        _echo.transform.position = ear;

        if (Time.unscaledTime >= _nextProbeAt)
        {
            _nextProbeAt = Time.unscaledTime + ProbeSeconds;
            Vector3 direction = ProbeDirections[_nextProbe];
            _probes[_nextProbe] = Physics.Raycast(ear, direction, out RaycastHit hit, ProbeReach, 1, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : ProbeReach;
            _nextProbe = (_nextProbe + 1) % _probes.Length;
        }

        RoomEcho target = IsEarInDuct(ear) ? RoomEcho.Duct : RoomEcho.FromMeanDistance(MeanDistance());
        float blend = 1f - Mathf.Exp(-EchoSmoothing * Time.unscaledDeltaTime);
        _current = new RoomEcho(
            Mathf.Lerp(_current.DecaySeconds, target.DecaySeconds, blend),
            Mathf.Lerp(_current.LevelDecibels, target.LevelDecibels, blend),
            Mathf.Lerp(_current.FirstReflectionSeconds, target.FirstReflectionSeconds, blend));

        // AudioReverbZone 의 크기 단위는 1/100 dB 다.
        _echo.room = Mathf.RoundToInt(_current.LevelDecibels * 100f);
        _echo.roomHF = -700;
        _echo.roomLF = -200;
        _echo.decayTime = _current.DecaySeconds;
        _echo.decayHFRatio = 0.6f;
        _echo.reflections = -900;
        _echo.reflectionsDelay = _current.FirstReflectionSeconds;
        _echo.reverb = 100;
        _echo.reverbDelay = Mathf.Min(0.1f, _current.FirstReflectionSeconds * 0.8f);
    }

    // 관전 중이면 지켜보는 고양이를 따른다. 귀에서 가장 가까운 고양이가 듣는 이다.
    private static bool IsEarInDuct(Vector3 ear)
    {
        for (int i = 0; i < PlayerData.ActivePlayers.Count; i++)
        {
            PlayerData player = PlayerData.ActivePlayers[i];

            if (player != null && player.Controller != null && player.Controller.IsInsideVent &&
                (player.transform.position - ear).sqrMagnitude < 2.5f * 2.5f)
            {
                return true;
            }
        }

        return false;
    }

    private float MeanDistance()
    {
        float sum = 0f;

        for (int i = 0; i < _probes.Length; i++)
        {
            sum += _probes[i];
        }

        return sum / _probes.Length;
    }

    private static Vector3[] BuildDirections()
    {
        const int around = 10;
        Vector3[] directions = new Vector3[around + 1];

        for (int i = 0; i < around; i++)
        {
            directions[i] = Quaternion.Euler(-8f, i * 360f / around, 0f) * Vector3.forward;
        }

        directions[around] = Vector3.up;
        return directions;
    }
}
