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

    [Tooltip("부러진 속살의 재질. 문짝 겉면에 입힌 상태색(잠김 빨강 등)을 입히지 않는다")]
    [SerializeField] private Material core;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public Piece[] Pieces
    {
        get { return pieces; }
    }

    /// <summary>온전한 문짝에 입혀 둔 상태색을 조각에도 입힌다. 첫 충돌에 문 색이 바뀌어 보이지 않게 한다.</summary>
    public void Tint(Color tint)
    {
        MaterialPropertyBlock block = new MaterialPropertyBlock();

        for (int i = 0; i < pieces.Length; i++)
        {
            Renderer pieceRenderer = pieces[i].Transform.GetComponent<Renderer>();
            Material[] materials = pieceRenderer.sharedMaterials;

            for (int m = 0; m < materials.Length; m++)
            {
                if (materials[m] == null || materials[m] == core || !materials[m].HasProperty(BaseColorId))
                {
                    continue;
                }

                block.SetColor(BaseColorId, materials[m].GetColor(BaseColorId) * tint);
                pieceRenderer.SetPropertyBlock(block, m);
            }
        }
    }
}
