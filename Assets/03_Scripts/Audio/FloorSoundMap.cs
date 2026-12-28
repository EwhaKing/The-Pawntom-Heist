using UnityEngine;

/// <summary>발이 닿는 바닥의 종류. 발소리와 물건 떨어지는 소리를 고른다.</summary>
public enum FloorSurface : byte
{
    Unknown = 0,
    Marble = 1,
    Wood = 2,
    Carpet = 3,
    Concrete = 4,
    Metal = 5
}

/// <summary>지금 있는 곳. 배경 소리를 고른다.</summary>
public enum SoundPlace : byte
{
    Outside = 0,
    Gallery = 1,
    Storage = 2,
    Vault = 3,
    Headquarters = 4
}

/// <summary>
/// 위에서 내려다본 바닥 지도(모눈). 박물관 바닥은 보이는 무늬와 밟히는 콜라이더가 따로라서(콜라이더는 평면 하나)
/// 무엇을 밟았는지 레이로 알 수 없다. 에디터에서 바닥 메시를 훑어 미리 적어 둔 것을 읽는다.
/// <para>위치: Resources/Audio/Floor_&lt;씬 이름&gt;. 본부는 판마다 옮겨 다니므로 여기에 적지 않는다.</para>
/// </summary>
public sealed class FloorSoundMap : ScriptableObject
{
    [SerializeField] private Vector2 origin;   // 모눈 (0,0)의 월드 X·Z
    [SerializeField, Min(0.1f)] private float cellSize = 0.5f;
    [SerializeField] private int width;
    [SerializeField] private int height;

    // 한 칸 = 아래 4비트 바닥(FloorSurface), 위 4비트 장소(SoundPlace)
    [SerializeField, HideInInspector] private byte[] cells = System.Array.Empty<byte>();

    public FloorSurface SurfaceAt(Vector3 position)
    {
        return (FloorSurface)(CellAt(position) & 0x0F);
    }

    public SoundPlace PlaceAt(Vector3 position)
    {
        return (SoundPlace)(CellAt(position) >> 4);
    }

    private byte CellAt(Vector3 position)
    {
        int x = Mathf.FloorToInt((position.x - origin.x) / cellSize);
        int z = Mathf.FloorToInt((position.z - origin.y) / cellSize);

        if (x < 0 || z < 0 || x >= width || z >= height)
        {
            return 0;
        }

        return cells[z * width + x];
    }

#if UNITY_EDITOR
    /// <summary>에디터에서 바닥을 훑어 만든 값을 넣는다.</summary>
    public void Bake(Vector2 newOrigin, float newCellSize, int newWidth, int newHeight, byte[] newCells)
    {
        origin = newOrigin;
        cellSize = newCellSize;
        width = newWidth;
        height = newHeight;
        cells = newCells;
    }
#endif
}
