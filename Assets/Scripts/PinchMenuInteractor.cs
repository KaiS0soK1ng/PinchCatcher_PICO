using UnityEngine;
using Unity.XR.PXR;
using System;

// 单独处理 technique 菜单的 gaze 高亮和确认逻辑。
// 目标选择与菜单选择共享 gaze 输入，但命中层和确认语义不同，
// 所以这里拆成独立脚本，避免把两套状态混到一起。
public class PinchMenuInteractor : MonoBehaviour
{
    public PicoInputProvider inputProvider;
    public Camera xrCamera;
    public LayerMask menuLayer;

    public float fullPinchMaxDistance = 0.02f;

    private TechniqueButton currentButton;
    private bool previousRightFullPinch;

    private void Start()
    {
        if(inputProvider == null)
        {
            inputProvider = GetComponent<PicoInputProvider>();
        }

        if(xrCamera == null)
        {
            xrCamera = Camera.main;
        }
    }

    private void Update()
    {
        if(inputProvider == null)
        {
            return;
        }

        // 菜单按钮的高亮只取决于 gaze 命中，不取决于 pinch。
        // 这样用户先看向按钮时就能得到明确的视觉反馈。
        UpdateGazeMenu();

        bool rightOk = inputProvider.TryGetHandData(
            HandType.HandRight,
            out Vector3 thumb,
            out Vector3 index,
            out Pose palm
        );

        if (!rightOk)
        {
            previousRightFullPinch = false;
            return;
        }

        float distance = Vector3.Distance(thumb, index);

        bool rightFullPinch = distance <= fullPinchMaxDistance;

        // 菜单点击只取 FullPinch 的上升沿。
        // 如果用户捏住不放，这里不会连续多次 Activate。
        if(rightFullPinch && !previousRightFullPinch)
        {
            if(currentButton != null)
            {
                currentButton.Activate();
            }
        }

        previousRightFullPinch = rightFullPinch;
    }

    private void UpdateGazeMenu()
    {
        TechniqueButton hitButton = null;

        if(inputProvider.TryGetGazeRay(out Ray ray))
        {
            // 菜单和目标使用不同 LayerMask，互不干扰。
            // 所以 gaze 即使穿过按钮附近的球体，也只会在这里命中菜单按钮。
            if(Physics.Raycast(ray, out RaycastHit hit, 10f, menuLayer))
            {
                hitButton = hit.collider.GetComponent<TechniqueButton>();
            }
        }

        if(currentButton != null && currentButton != hitButton)
        {
            // gaze 从旧按钮移开时，立刻取消旧按钮的高亮。
            currentButton.SetSelected(false);
        }

        currentButton = hitButton;

        if(currentButton != null)
        {
            // gaze 命中的按钮始终保持高亮，直到 gaze 离开。
            currentButton.SetSelected(true);
        }
    }
}
