using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 자식 조명을 미니맵·본부 지도 카메라가 그릴 때만 끈다. <see cref="MinimapOnlyLight"/> 의 반대 역할이다.
/// <para>
/// 실내 조명은 바닥을 얼룩지게 비추는데, 지도 바닥도 같은 자리에 있어 그대로 두면 지도에 조명 자국이 찍힌다.
/// 조명을 끄고 켜는 다른 기능(구역 소등)의 상태는 그리기 전 값을 기억했다가 그대로 되돌린다.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Lighting/Minimap Hidden Lights")]
public class MinimapHiddenLights : MonoBehaviour
{
    [Tooltip("미니맵 레이어(MinimapGround/MinimapWall/MinimapIcon). 이 레이어만 그리는 카메라에서 끈다")]
    [SerializeField] private LayerMask minimapLayers = (1 << 6) | (1 << 7) | (1 << 8);

    private readonly List<Light> _lights = new List<Light>(128);
    private readonly List<Light> _hidden = new List<Light>(128);

    private void Awake()
    {
        GetComponentsInChildren(true, _lights);
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        Restore();
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        Restore();

        if (!IsMinimapCamera(cam))
        {
            return;
        }

        for (int i = 0; i < _lights.Count; i++)
        {
            Light target = _lights[i];

            if (target != null && target.enabled)
            {
                target.enabled = false;
                _hidden.Add(target);
            }
        }
    }

    private void OnEndCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        Restore();
    }

    private void Restore()
    {
        for (int i = 0; i < _hidden.Count; i++)
        {
            if (_hidden[i] != null)
            {
                _hidden[i].enabled = true;
            }
        }

        _hidden.Clear();
    }

    private bool IsMinimapCamera(Camera cam)
    {
        return cam.targetTexture != null && cam.cullingMask != 0 && (cam.cullingMask & ~minimapLayers.value) == 0;
    }
}
