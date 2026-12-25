using System;
using UnityEngine;

/// <summary>
/// 부서지는 문짝 한 벌. 온전할 때의 자리에 맞춰 둔 조각들이다(원점은 문 바닥 한가운데, X 는 문 폭, +Z 는 부서져 날아가는 쪽).
/// <para>움직임은 <see cref="DoorBreakView"/> 가 정한다. 이 컴포넌트는 조각 목록만 안다.</para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Level/Door Wreck")]
public sealed class DoorWreck : MonoBehaviour
{
    [Serializable]
    public struct Piece
    {
        [Tooltip("조각. 피벗은 조각의 한가운데")]
        public Transform Transform;

        [Tooltip("조각의 크기(m). 폭, 높이, 두께")]
        public Vector3 Size;

        [Tooltip("문틀에 매달려 남는 조각")]
        public bool Hangs;

        [Tooltip("떨어져 나갈 때 갈아 끼우는 찌그러진 모양. 비우면 그대로 날아간다(나무)")]
        public Mesh Crumpled;
    }

    [SerializeField] private Piece[] pieces = Array.Empty<Piece>();

    public Piece[] Pieces
    {
        get { return pieces; }
    }
}
