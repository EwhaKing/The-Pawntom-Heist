using System;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 효과음 목록. 이름표(<see cref="SfxId"/>)마다 녹음 파일 여러 개와 크기, 들리는 거리를 적어 둔다.
/// 소리를 바꾸거나 크기를 맞출 때는 코드가 아니라 이 에셋(Assets/Resources/Audio/SfxBank)만 고친다.
/// </summary>
[CreateAssetMenu(fileName = "SfxBank", menuName = "Pawntom/Audio/Sfx Bank")]
public sealed class SfxBank : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        [Tooltip("코드가 부르는 이름표")]
        public SfxId id;

        [Tooltip("녹음 파일들. 여러 개면 매번 다른 것을 낸다")]
        public AudioClip[] clips;

        [Range(0f, 1f)] public float volume = 0.7f;

        [Tooltip("낼 때마다 음높이를 이만큼 위아래로 흔든다")]
        [Range(0f, 0.3f)] public float pitchJitter = 0.05f;

        [Tooltip("낼 때마다 크기를 이만큼까지 줄인다")]
        [Range(0f, 0.5f)] public float volumeJitter = 0.12f;

        [Tooltip("이 거리 안에서는 그대로 들린다(m). 0이면 거리와 상관없이 들리는 소리(UI·무전·배경)")]
        [Min(0f)] public float near = 1.5f;

        [Tooltip("이 거리부터는 들리지 않는다(m)")]
        [Min(0f)] public float far = 18f;

        [Tooltip("같은 소리를 다시 내기까지의 최소 간격(초)")]
        [Min(0f)] public float cooldown = 0.04f;

        [Tooltip("동시에 낼 수 있는 개수")]
        [Range(1, 8)] public int maxVoices = 4;

        [Tooltip("켜면 옵션의 배경음 음량을 따른다(배경 소리). 끄면 효과음 음량을 따른다")]
        public bool ambient;

        [NonSerialized] private AnimationCurve _rolloff;

        public bool IsPositional => near > 0f && far > near;

        /// <summary>거리(0~1, 1 = far)에 따른 크기 곡선.</summary>
        public AnimationCurve Rolloff
        {
            get
            {
                if (_rolloff == null)
                {
                    const int points = 16;
                    Keyframe[] keys = new Keyframe[points + 1];

                    for (int i = 0; i <= points; i++)
                    {
                        // 가까운 쪽이 급하게 변하므로 촘촘히 찍는다.
                        float t = i / (float)points;
                        t *= t;
                        keys[i] = new Keyframe(t, SoundSpace.Gain(t * far, near, far));
                    }

                    _rolloff = new AnimationCurve(keys);

                    for (int i = 0; i <= points; i++)
                    {
                        _rolloff.SmoothTangents(i, 0f);
                    }
                }

                return _rolloff;
            }
        }
    }

    [SerializeField] private Entry[] entries = Array.Empty<Entry>();

    public int Count => entries.Length;

    public Entry this[int index] => entries[index];

    /// <summary>이름표의 항목. 없으면 null.</summary>
    public Entry Find(SfxId id)
    {
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i].id == id)
            {
                return entries[i];
            }
        }

        return null;
    }
}
