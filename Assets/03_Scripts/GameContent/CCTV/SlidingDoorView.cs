using System;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 격벽·문의 보이는 문짝을 양쪽으로 열고 닫는 연출.
/// <para>
/// 통과 여부(콜라이더·내비 장애물)는 <see cref="ControllableWall"/> 이 바로 바꾸고, 이 뷰는 보이는 모양만 뒤따라 움직인다.
/// 모든 피어가 복제된 열림 상태를 보고 각자 재생하므로 따로 동기화하지 않는다.
/// 이 컴포넌트가 없는 문은 예전처럼 켜지고 꺼지기만 한다.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Level/Sliding Door View")]
public sealed class SlidingDoorView : MonoBehaviour
{
    [Serializable]
    private struct Leaf
    {
        [Tooltip("문짝. 피벗은 문 가운데(닫혔을 때 두 문짝이 만나는 선)")]
        public Transform Transform;

        [Tooltip("문짝이 열리는 쪽(문 로컬 축, 길이 1)")]
        public Vector3 Direction;

        [Tooltip("닫혔을 때 문짝 폭(월드 m)")]
        [Min(0.01f)] public float Width;

        [Tooltip("문틀 바깥으로 벽이 이어지는 길이(월드 m)")]
        [Min(0f)] public float Pocket;
    }

    [SerializeField] private Leaf[] leaves = Array.Empty<Leaf>();

    [Tooltip("다 열리는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.05f)] private float openSeconds = 0.75f;

    [Tooltip("다 닫히는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.05f)] private float closeSeconds = 0.55f;

    private Vector3[] _homes;
    private Vector3[] _scales;
    private float _progress;
    private bool _open;
    private bool _hasState;

    private void Awake()
    {
        CacheHomes();
        enabled = false; // 움직이는 동안만 Update 를 돈다.
    }

    /// <summary>
    /// 열림 상태를 알린다. 처음 한 번(씬에 들어온 순간의 상태)은 움직이지 않고 바로 맞춘다.
    /// </summary>
    public void SetOpen(bool open)
    {
        CacheHomes();

        if (!_hasState)
        {
            _hasState = true;
            _open = open;
            _progress = open ? 1f : 0f;
            Apply();
            return;
        }

        if (_open == open)
        {
            return;
        }

        _open = open;
        enabled = true;
    }

    private void Update()
    {
        _progress = SlidingDoorMotion.Advance(_progress, _open, openSeconds, closeSeconds, Time.deltaTime);
        Apply();

        if (Mathf.Approximately(_progress, _open ? 1f : 0f))
        {
            enabled = false;
        }
    }

    private void CacheHomes()
    {
        if (_homes != null)
        {
            return;
        }

        _homes = new Vector3[leaves.Length];
        _scales = new Vector3[leaves.Length];

        for (int i = 0; i < leaves.Length; i++)
        {
            if (leaves[i].Transform != null)
            {
                _homes[i] = leaves[i].Transform.localPosition;
                _scales[i] = leaves[i].Transform.localScale;
            }
        }
    }

    private void Apply()
    {
        float eased = SlidingDoorMotion.Ease(_progress);

        for (int i = 0; i < leaves.Length; i++)
        {
            Leaf leaf = leaves[i];

            if (leaf.Transform == null)
            {
                continue;
            }

            SlidingDoorMotion.Evaluate(leaf.Width, leaf.Pocket, eased, out float inner, out float scale);

            // 문은 비균일 스케일이라 월드 거리를 부모 스케일로 나눠 로컬 거리로 바꾼다.
            Vector3 axis = leaf.Direction;
            Transform parent = leaf.Transform.parent;
            float parentScale = parent != null ? Mathf.Abs(Vector3.Dot(parent.lossyScale, Absolute(axis))) : 1f;
            leaf.Transform.localPosition = _homes[i] + axis * (inner / Mathf.Max(0.0001f, parentScale));

            Vector3 along = Absolute(axis);
            leaf.Transform.localScale = Vector3.Scale(_scales[i], Vector3.one + along * (scale - 1f));
        }
    }

    private static Vector3 Absolute(Vector3 v)
    {
        return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
