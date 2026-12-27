using System;
using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;

/// <summary>맵 경보가 맵의 실시간 조명을 붉은 비상등으로 바꾸고, 끝나면 그대로 돌려놓는다.</summary>
internal sealed class AlarmHouseLights
{
    // 늦게 들어왔을 때 이미 꺼져 있던 조명은 "막 꺼진 것"으로 알리지 않는다.
    private const float JustNowSeconds = 0.3f;

    private sealed class House
    {
        public Light Light;
        public Color Color;
        public Color AlarmColor;
        public float Intensity;
        public float AlarmIntensity;
        public float ShownIntensity;
        public float Distance;
        public bool IsFill;
        public bool WentOut;
        public bool IsRed;
    }

    private readonly List<House> _houses = new List<House>(192);
    private readonly List<House> _fills = new List<House>(2);

    /// <param name="level">방의 조명이 평소보다 얼마나 밝은가(배율).</param>
    /// <param name="fillLevel">맵 전체를 옅게 채우는 방향광의 배율.</param>
    public void TakeOver(Transform[] roots, Vector3 origin, Color color, float level, Color fillColor, float fillLevel)
    {
        _houses.Clear();
        _fills.Clear();

        foreach (Transform root in roots)
        {
            if (root == null)
            {
                continue;
            }

            foreach (Light light in root.GetComponentsInChildren<Light>(true))
            {
                // 구워 버린 조명은 실행 중에 아무것도 비추지 않는다.
                if (light.bakingOutput.isBaked && light.bakingOutput.lightmapBakeType == LightmapBakeType.Baked)
                {
                    continue;
                }

                bool isFill = light.type == LightType.Directional;
                House house = new House
                {
                    Light = light,
                    Color = light.color,
                    AlarmColor = isFill ? fillColor : color,
                    Intensity = light.intensity,
                    AlarmIntensity = light.intensity * (isFill ? fillLevel : level),
                    Distance = isFill ? 0f : AlarmMoment.Distance(origin, light.transform.position),
                    IsFill = isFill
                };
                _houses.Add(house);

                if (isFill)
                {
                    _fills.Add(house);
                }
            }
        }
    }

    /// <param name="wentOut">방의 조명 하나가 막 꺼졌을 때 그 자리를 알린다.</param>
    public void Show(AlarmMoment moment, Action<Vector3> wentOut)
    {
        for (int i = 0; i < _houses.Count; i++)
        {
            House house = _houses[i];

            if (house.Light == null)
            {
                continue;
            }

            AlarmLight state = moment.At(house.Distance);
            bool isRed = state.Normal <= 0f;

            if (isRed && !house.WentOut)
            {
                house.WentOut = true;

                if (!house.IsFill && moment.Elapsed - AlarmLightRule.WaveDelay(house.Distance) < JustNowSeconds)
                {
                    wentOut?.Invoke(house.Light.transform.position);
                }
            }

            if (isRed != house.IsRed)
            {
                house.IsRed = isRed;
                house.Light.color = isRed ? house.AlarmColor : house.Color;
            }

            house.Light.intensity = isRed ? house.AlarmIntensity * state.Red : house.Intensity * state.Normal;
        }
    }

    public void GiveBack()
    {
        foreach (House house in _houses)
        {
            if (house.Light != null)
            {
                house.Light.color = house.Color;
                house.Light.intensity = house.Intensity;
            }
        }
    }

    /// <summary>지도를 그리는 동안 방향광만 평소 값으로 둔다. 방의 조명은 MinimapHiddenLights 가 지도에서 가려 준다.</summary>
    public void BeginMap()
    {
        for (int i = 0; i < _fills.Count; i++)
        {
            House fill = _fills[i];

            if (fill.Light != null)
            {
                fill.ShownIntensity = fill.Light.intensity;
                fill.Light.color = fill.Color;
                fill.Light.intensity = fill.Intensity;
            }
        }
    }

    public void EndMap()
    {
        for (int i = 0; i < _fills.Count; i++)
        {
            House fill = _fills[i];

            if (fill.Light != null)
            {
                fill.Light.color = fill.IsRed ? fill.AlarmColor : fill.Color;
                fill.Light.intensity = fill.ShownIntensity;
            }
        }
    }
}
