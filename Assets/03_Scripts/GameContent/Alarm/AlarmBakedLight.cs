using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵 경보가 라이트맵으로 구운 조명을 어둡고 붉게 바꾼다(튜토리얼 맵).
/// 구운 조명은 실행 중에 끌 수 없으므로, 물들인 라이트맵을 원래 것 뒤에 덧붙여 두고 물결이 닿은 모델부터 그쪽을 보게 한다.
/// </summary>
internal sealed class AlarmBakedLight
{
    private static readonly int TintId = Shader.PropertyToID("_Tint");

    private sealed class Baked
    {
        public MeshRenderer Renderer;
        public int Index;
        public float Distance;
        public bool IsTinted;
    }

    private readonly List<Baked> _baked = new List<Baked>(128);
    private readonly List<Texture2D> _owned = new List<Texture2D>(4);
    private LightmapData[] _normalMaps;

    /// <param name="tint">라이트맵에 그대로 곱하는 값(선형).</param>
    /// <param name="tintShader">없으면 이 맵은 구운 조명을 쓰지 않는 것으로 본다.</param>
    public void TakeOver(Transform[] roots, Vector3 origin, Color tint, Shader tintShader)
    {
        _baked.Clear();
        LightmapData[] maps = LightmapSettings.lightmaps;

        if (tintShader == null || maps.Length == 0)
        {
            return;
        }

        foreach (Transform root in roots)
        {
            if (root == null)
            {
                continue;
            }

            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.lightmapIndex >= 0 && renderer.lightmapIndex < maps.Length)
                {
                    _baked.Add(new Baked
                    {
                        Renderer = renderer,
                        Index = renderer.lightmapIndex,
                        Distance = AlarmMoment.Distance(origin, renderer.bounds.center)
                    });
                }
            }
        }

        if (_baked.Count > 0)
        {
            AppendTinted(maps, tint, tintShader);
        }
    }

    /// <summary>경보의 물결이 다 지나간 뒤에는 부를 필요가 없다.</summary>
    public void Show(AlarmMoment moment)
    {
        if (_normalMaps == null)
        {
            return;
        }

        for (int i = 0; i < _baked.Count; i++)
        {
            Baked baked = _baked[i];
            bool isTinted = moment.At(baked.Distance).Normal < 0.5f;

            if (isTinted != baked.IsTinted && baked.Renderer != null)
            {
                baked.IsTinted = isTinted;
                baked.Renderer.lightmapIndex = isTinted ? baked.Index + _normalMaps.Length : baked.Index;
            }
        }
    }

    /// <param name="isSceneStaying">씬이 내려가는 중이면 라이트맵은 이미 다음 씬의 것이라 건드리지 않는다.</param>
    public void GiveBack(bool isSceneStaying)
    {
        foreach (Baked baked in _baked)
        {
            if (baked.Renderer != null && baked.IsTinted)
            {
                baked.Renderer.lightmapIndex = baked.Index;
            }
        }

        if (_normalMaps != null && isSceneStaying)
        {
            LightmapSettings.lightmaps = _normalMaps;
        }

        foreach (Texture2D texture in _owned)
        {
            Object.Destroy(texture);
        }

        _normalMaps = null;
        _baked.Clear();
        _owned.Clear();
    }

    private void AppendTinted(LightmapData[] maps, Color tint, Shader tintShader)
    {
        Material material = new Material(tintShader) { hideFlags = HideFlags.DontSave };
        material.SetVector(TintId, tint);
        LightmapData[] both = new LightmapData[maps.Length * 2];

        for (int i = 0; i < maps.Length; i++)
        {
            both[i] = maps[i];
            both[maps.Length + i] = new LightmapData
            {
                lightmapColor = Tinted(maps[i].lightmapColor, material),
                lightmapDir = maps[i].lightmapDir,
                shadowMask = maps[i].shadowMask
            };
        }

        Object.Destroy(material);
        _normalMaps = maps;
        LightmapSettings.lightmaps = both;
    }

    private Texture2D Tinted(Texture2D source, Material material)
    {
        if (source == null)
        {
            return null;
        }

        RenderTexture buffer = RenderTexture.GetTemporary(
            source.width, source.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        Graphics.Blit(source, buffer, material);

        Texture2D copy = new Texture2D(source.width, source.height, TextureFormat.RGBAHalf, false, true)
        {
            name = source.name + " (비상)",
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };
        Graphics.CopyTexture(buffer, 0, 0, copy, 0, 0);
        RenderTexture.ReleaseTemporary(buffer);
        _owned.Add(copy);
        return copy;
    }
}
