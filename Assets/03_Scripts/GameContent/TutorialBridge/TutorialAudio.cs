using Pawntom.Tutorial.Core;
using UnityEngine;

namespace Pawntom.TutorialBridge
{
    /// <summary>
    /// 튜토리얼의 무전·자막·심장 소리. 어떤 소리를 언제 낼지만 정하고, 재생은 <see cref="GameSfx"/> 가 한다.
    /// 소리는 모두 실제 녹음이다(<see cref="SfxBank"/>). 무전은 귀에 직접 들리는 소리라 위치가 없다.
    /// </summary>
    public sealed class TutorialAudio : MonoBehaviour
    {
        private const float CommandPitch = 0.82f;    // 지휘부: 낮고 묵직한 타자
        private const float CatPitch = 1.2f;         // 깜냥이: 가볍고 높은 타자
        private const float ShortCrackleSeconds = 0.12f;
        private const float LongCrackleSeconds = 0.45f;
        private const float StaticIdleSeconds = 1.5f;

        [Header("크기")]
        [SerializeField, Range(0f, 1f)] private float blipLevel = 1f;
        [SerializeField, Range(0f, 1f)] private float radioLevel = 1f;
        [SerializeField, Range(0f, 1f)] private float heartbeatLevel = 1f;
        [Tooltip("무전이 튀는 순간, 잔잔한 배경 잡음보다 몇 배 크게 들리는가")]
        [SerializeField, Range(1f, 5f)] private float crackleBoost = 3.2f;

        [Tooltip("글자가 빠르게 찍혀도 타자 소리는 이 간격보다 촘촘히 나지 않는다(초)")]
        [SerializeField, Min(0f)] private float minBlipInterval = 0.055f;

        private float _nextBlipTime;
        private SfxLoop _static;
        private float _ambientLevel;
        private float _crackleUntil;
        private float _staticIdleAt;

        private void OnDisable()
        {
            _static.Stop(0.2f);
            _static = default;
        }

        private void Update()
        {
            if (!_static.IsPlaying)
            {
                return;
            }

            float now = Time.unscaledTime;
            bool crackling = now < _crackleUntil;
            _static.SetLevel(crackling ? crackleBoost * radioLevel : _ambientLevel * radioLevel);

            if (crackling || _ambientLevel > 0f)
            {
                _staticIdleAt = now + StaticIdleSeconds;
            }
            else if (now >= _staticIdleAt)
            {
                _static.Stop(0.1f);
                _static = default;
            }
        }

        /// <summary>글자 하나가 찍히는 소리. 말하는 이에 따라 높이가 다르다.</summary>
        public void PlayBlip(TutorialSpeaker speaker)
        {
            float now = Time.unscaledTime;

            if (now < _nextBlipTime)
            {
                return;
            }

            _nextBlipTime = now + minBlipInterval;
            GameSfx.Play(SfxId.UiType, blipLevel, speaker == TutorialSpeaker.Command ? CommandPitch : CatPitch);
        }

        /// <summary>무전기가 열린다(버튼, 이어서 수신음).</summary>
        public void PlayRadioOpen()
        {
            GameSfx.Play(SfxId.RadioIn, radioLevel);
        }

        /// <summary>교신이 끝난다(잡음 꼬리, 버튼을 놓는 소리).</summary>
        public void PlayRadioClose()
        {
            GameSfx.Play(SfxId.RadioOut, radioLevel);
        }

        /// <summary>무전이 잠깐 튄다. 흐르던 잡음이 그 순간만 커진다. longBurst = "칙..." 하고 시작하는 교신.</summary>
        public void PlayCrackle(bool longBurst = false)
        {
            _crackleUntil = Time.unscaledTime + (longBurst ? LongCrackleSeconds : ShortCrackleSeconds);
            StartStatic(0.02f);
        }

        /// <summary>안내 하나를 마쳤다.</summary>
        public void PlayHintDone()
        {
            GameSfx.Play(SfxId.UiClick);
        }

        /// <summary>임무를 마쳤다.</summary>
        public void PlayMissionDone()
        {
            GameSfx.Play(SfxId.UiSuccess);
        }

        /// <summary>정산표에 도장이 찍힌다.</summary>
        public void PlayStamp()
        {
            GameSfx.Play(SfxId.UiClose, 1.4f, 0.8f);
        }

        public void PlayHeartbeat(float volumeScale)
        {
            GameSfx.Play(SfxId.Heartbeat, heartbeatLevel * volumeScale);
        }

        /// <summary>잔잔한 무전 배경 잡음. 0이면 끈다.</summary>
        public void SetAmbientStatic(float level)
        {
            _ambientLevel = Mathf.Clamp01(level);

            if (_ambientLevel > 0f)
            {
                StartStatic(1.2f);
            }
        }

        private void StartStatic(float fadeSeconds)
        {
            if (!_static.IsPlaying)
            {
                _static = GameSfx.Loop(SfxId.RadioStaticLoop, Vector3.zero, 0f, fadeSeconds);
                _staticIdleAt = Time.unscaledTime + StaticIdleSeconds;
            }
        }
    }
}
