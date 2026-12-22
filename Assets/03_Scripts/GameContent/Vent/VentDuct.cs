using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 천장 아래에 매달린 환풍구 덕트 하나. 덕트 루트에 붙이고, 그릴(<see cref="VentGrille"/>)과 덕트 충돌체를 자식으로 둔다.
/// 레벨 데이터에는 덕트마다 <see cref="VentEntry"/> 한 개로 구워진다(그릴은 따로 굽지 않는다).
/// 런타임 상태가 없다. 누가 덕트에 있는지는 플레이어 쪽 [Networked] 값(PlayerController)이 정한다.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Gameplay/Vent Duct")]
public sealed class VentDuct : MonoBehaviour, ILevelLayoutSource
{
    [Tooltip("덕트 Id. 비우면 GameObject 이름. 레벨 데이터의 다른 항목과 겹치면 안 된다")]
    [SerializeField] private string _id;

    public string Id
    {
        get { return LevelLayoutIds.Resolve(_id, this); }
    }

    public void AppendTo(StageLayout layout)
    {
        layout.Vents.Add(new VentEntry(Id, LevelLayoutData.ToStage(transform.position)));
    }
}
