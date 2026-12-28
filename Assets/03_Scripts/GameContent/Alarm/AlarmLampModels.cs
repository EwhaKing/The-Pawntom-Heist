using System;
using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 맵 경보가 빛나는 전등 모델(천장 등판, 벽등 유리)을 껐다가 붉게 켠다.
/// 꺼진 재질과 붉은 재질을 하나씩만 만들어 모든 전등이 나눠 쓰므로, 재질 하나만 바꾸면 맵 전체가 함께 숨 쉰다.
/// </summary>
internal sealed class AlarmLampModels
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly Color OffColor = new Color(0.10f, 0.09f, 0.08f, 1f);
    private static readonly Color LitColor = new Color(0.45f, 0.05f, 0.04f, 1f);

    private sealed class Lamp
    {
        public MeshRenderer Renderer;
        public Material[] Normal;
        public Material[] Off;
        public Material[] Lit;
        public Material[] Shown;
        public float Distance;
    }

    private readonly List<Lamp> _lamps = new List<Lamp>(256);
    private readonly List<Material> _lit = new List<Material>(4);
    private readonly List<Material> _owned = new List<Material>(8);
    private Material[] _materials = Array.Empty<Material>();
    private Color _glow;

    /// <summary>전등 재질을 쓰는 모델을 찾아 둔다. 맵 전체를 훑으므로 씬을 읽을 때 한 번만 부른다.</summary>
    public void Find(Transform[] roots, Material[] lampMaterials)
    {
        _materials = lampMaterials;
        List<MeshRenderer> renderers = new List<MeshRenderer>(1024);
        List<Material> used = new List<Material>(8);

        foreach (Transform root in roots)
        {
            if (root == null)
            {
                continue;
            }

            root.GetComponentsInChildren(true, renderers);

            foreach (MeshRenderer renderer in renderers)
            {
                renderer.GetSharedMaterials(used);

                if (used.Exists(IsLampMaterial))
                {
                    _lamps.Add(new Lamp { Renderer = renderer });
                }
            }
        }
    }

    public void TakeOver(Vector3 origin, Color glow)
    {
        _glow = glow;
        Material[] off = new Material[_materials.Length];
        Material[] lit = new Material[_materials.Length];

        for (int i = 0; i < _materials.Length; i++)
        {
            if (_materials[i] == null)
            {
                continue;
            }

            off[i] = Copy(_materials[i], " (꺼짐)", OffColor, Color.black);
            lit[i] = Copy(_materials[i], " (비상)", LitColor, glow);
            _lit.Add(lit[i]);
        }

        foreach (Lamp lamp in _lamps)
        {
            if (lamp.Renderer == null)
            {
                continue;
            }

            lamp.Normal = lamp.Renderer.sharedMaterials;
            lamp.Off = Swap(lamp.Normal, off);
            lamp.Lit = Swap(lamp.Normal, lit);
            lamp.Shown = lamp.Normal;
            lamp.Distance = AlarmMoment.Distance(origin, lamp.Renderer.bounds.center);
        }
    }

    /// <summary>전등마다 지금 써야 할 재질을 고른다. 경보의 물결이 다 지나간 뒤에는 부를 필요가 없다.</summary>
    public void Show(AlarmMoment moment)
    {
        for (int i = 0; i < _lamps.Count; i++)
        {
            Lamp lamp = _lamps[i];

            if (lamp.Renderer == null)
            {
                continue;
            }

            AlarmLight state = moment.At(lamp.Distance);
            Material[] wanted = state.Normal > 0.5f ? lamp.Normal : state.Red > 0.08f ? lamp.Lit : lamp.Off;

            if (wanted != lamp.Shown)
            {
                lamp.Shown = wanted;
                lamp.Renderer.sharedMaterials = wanted;
            }
        }
    }

    /// <summary>붉은 전등 전체를 사이렌에 맞춰 밝혔다 어둡힌다.</summary>
    public void Pulse(AlarmMoment moment)
    {
        Color glow = _glow * moment.SharedGlow;

        for (int i = 0; i < _lit.Count; i++)
        {
            _lit[i].SetColor(EmissionColorId, glow);
        }
    }

    public void GiveBack()
    {
        foreach (Lamp lamp in _lamps)
        {
            if (lamp.Renderer != null && lamp.Shown != lamp.Normal)
            {
                lamp.Shown = lamp.Normal;
                lamp.Renderer.sharedMaterials = lamp.Normal;
            }
        }

        foreach (Material material in _owned)
        {
            UnityEngine.Object.Destroy(material);
        }

        _owned.Clear();
        _lit.Clear();
    }

    private bool IsLampMaterial(Material material)
    {
        return material != null && Array.IndexOf(_materials, material) >= 0;
    }

    private Material Copy(Material source, string suffix, Color color, Color glow)
    {
        Material copy = new Material(source) { name = source.name + suffix, hideFlags = HideFlags.DontSave };
        copy.SetColor(BaseColorId, color);
        copy.SetColor(EmissionColorId, glow);
        _owned.Add(copy);
        return copy;
    }

    private Material[] Swap(Material[] normal, Material[] replacements)
    {
        Material[] swapped = (Material[])normal.Clone();

        for (int i = 0; i < swapped.Length; i++)
        {
            if (IsLampMaterial(swapped[i]))
            {
                swapped[i] = replacements[Array.IndexOf(_materials, swapped[i])];
            }
        }

        return swapped;
    }
}
