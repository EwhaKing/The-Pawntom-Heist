using Pawntom.Tutorial.Core;
using UnityEngine;

namespace Pawntom.TutorialBridge
{
    /// <summary>
    /// 튜토리얼의 무전·자막·심장 소리. 어떤 소리를 언제 낼지만 정하고, 재생은 <see cref="GameSfx"/> 가 한다.
    /// 소리는 모두 실제 녹음이다(<see cref="SfxBank"/>).
    /// 무전은 귀에 직접 들리는 소리라 위치가 없다.
    /// </summary>
    public sealed class TutorialAudio : MonoBehaviour
    {
        private const float CommandPitch = 0.82f; // 지휘부: 낮고 묵직한 타자
        private const float CatPitch = 1.2f;      // 깜냥이: 가볍고 높은 타자
        private const float ShortStaticLevel = 0.6f;

        [Header("크기")]
        [SerializeField, Range(0f, 1f)] private float blipLevel = 1f;
        [SerializeField, Range(0f, 1f)] private float radioLevel = 1f;
        [SerializeField, Range(0f, 1f)] private float heartbeatLevel = 1f;

        [Header("간격(초)")]
        [Tooltip("글자가 빠르게 찍혀도 타자 소리는 이 간격보다 촘촘히 나지 않는다")]
        [SerializeField, Min(0f)] private float minBlipInterval = 0.055f;

        [Tooltip("지휘부 말이 이어질 때마다 무전기가 열리는 소리를 되풀이하지 않는 간격")]
        [SerializeField, Min(0f)] private float minRadioInterval = 2.5f;

        private float _nextBlipTime;
        private float _nextRadioTime;
        private SfxLoop _ambient;

        private void OnEnable()
        {
            TutorialDirector.LineShown += HandleLineShown;
        }

        private void OnDisable()
        {
            TutorialDirector.LineShown -= HandleLineShown;
            _ambient.Stop(0.2f);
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

        /// <summary>무전 잡음. long = 교신이 끝나며 길게, short = 잠깐 튀는 순간.</summary>
        public void PlayStatic(bool longBurst)
        {
            if (longBurst)
            {
                GameSfx.Play(SfxId.RadioOut, radioLevel);
            }
            else
            {
                GameSfx.Play(SfxId.RadioIn, radioLevel * ShortStaticLevel);
            }
        }

        /// <summary>무전기 버튼을 놓는 소리.</summary>
        public void PlaySquelch()
        {
            GameSfx.Play(SfxId.RadioOut, radioLevel);
        }

        public void PlayHeartbeat(float volumeScale)
        {
            GameSfx.Play(SfxId.Heartbeat, heartbeatLevel * volumeScale);
        }

        /// <summary>잔잔한 무전 배경 잡음. 0이면 서서히 끈다.</summary>
        public void SetAmbientStatic(float level)
        {
            level = Mathf.Clamp01(level);

            if (level <= 0f)
            {
                _ambient.Stop(1.5f);
                _ambient = default;
                return;
            }

            if (!_ambient.IsPlaying)
            {
                _ambient = GameSfx.Loop(SfxId.RadioStaticLoop, Vector3.zero, level, 1.2f);
            }

            _ambient.SetLevel(level);
        }

        // 지휘부가 말을 시작하면 무전기가 열린다.
        private void HandleLineShown(TutorialLine line)
        {
            if (line == null || line.Speaker != TutorialSpeaker.Command || Time.unscaledTime < _nextRadioTime)
            {
                return;
            }

            _nextRadioTime = Time.unscaledTime + minRadioInterval;
            GameSfx.Play(SfxId.RadioIn, radioLevel);
        }
    }
}
