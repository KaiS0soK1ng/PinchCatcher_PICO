using UnityEngine;
using Unity.XR.PXR;
using System.Collections.Generic;
using Unity.VisualScripting;

// 这是项目里的核心交互控制器。
// 它负责把三类输入拼起来：
// 1. gaze：决定“当前注视的是哪个目标”
// 2. 右手 pinch：决定“是否进入子选择模式”
// 3. 左手或手掌动作：决定“在当前 technique 下如何确认选择”
public class PinchCatcherManager : MonoBehaviour
{
    public enum Technique
    {
        SemiDwell = 0,
        SemiSwipe = 1,
        SemiTilt = 2,
        SemiNDH = 3
    }

    public enum PinchState
    {
        FullPinch,
        SemiPinch,
        FullRelease,
        Unknown
    }

    [Header("References")]
    // 输入管理器，用于获取眼动和手部关节数据
    public PicoInputProvider inputProvider;

    public Camera xrCamera;

    public LayerMask targetLayer;

    [Header("Current Technique")]
    // 当前使用的 technique，由菜单按钮切换。
    public Technique currentTechnique = Technique.SemiDwell;

    [Header("Technique Status Label")]
    // 用于显示当前 technique 的运行时文字标签。
    // 如果场景里没有手动指定锚点，会自动挂到 TechniqueMenu 上。
    public Transform techniqueStatusAnchor;
    public Vector3 techniqueStatusOffset = new Vector3(0f, 0.16f, -0.03f);
    public int techniqueStatusFontSize = 48;
    public float techniqueStatusCharacterSize = 0.015f;
    public Color techniqueStatusColor = Color.white;

    [Header("Paper Parameters")]
    // 下面这组参数直接对应论文里的交互阈值定义。
    public float fullPinchMaxDistance = 0.02f;
    public float semiPinchMinDistance = 0.02f;
    public float semiPinchMaxDistance = 0.07f;
    public float fullReleaseMinDistance = 0.10f;
    public float semiDwellTime = 0.50f;
    public float semiSwipeDistance = 0.08f;
    public float semiTiltAngle = 30f;
    // 当前 gaze 命中的目标。
    private PinchTarget currentTarget;
    // 下面这些字段分别保存四种 technique 在一次 SemiPinch 生命周期里的子状态。
    private float dwellTimer;
    private bool dwellTriggered;
    private bool swipeArmed;
    private Vector3 swipeStartPalmPosition;
    private float swipeAccumulatedLeftDistance;
    private bool tiltArmed;
    private bool tiltTriggered;
    private Quaternion tiltStartPalmRotation;
    private bool previousLeftFullPinch;
    private List<PinchTarget> allTargets = new List<PinchTarget>();
    private TextMesh techniqueStatusText;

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

        // 场景开始时缓存全部目标，后续 FullRelease 可以一次性清空选中状态。
        allTargets.AddRange(FindObjectsOfType<PinchTarget>());
        EnsureTechniqueStatusLabel();
        RefreshTechniqueStatusLabel();
    }

    private void Update()
    {
        if(inputProvider == null)
        {
            return;
        }

        // 右手是主交互手：既负责进入 SemiPinch，也负责 Swipe / Tilt。
        bool rightHandOk = inputProvider.TryGetHandData(
            HandType.HandRight,
            out Vector3 rightThumb,
            out Vector3 rightIndex,
            out Pose rightPalm
        );

        bool leftHandOk = inputProvider.TryGetHandData(
            HandType.HandLeft,
            out Vector3 leftThumb,
            out Vector3 leftIndex,
            out Pose leftPalm
        );

        if (!rightHandOk)
        {
            // 右手丢跟踪时，不保留任何半选状态，避免恢复跟踪后直接误触发。
            ClearHover();

            ResetSubselectionState();

            return;
        }

        // 先把双手 pinch 距离转换成离散状态，后面状态机只和 PinchState 打交道。
        float rightPinchDistance = Vector3.Distance(rightThumb, rightIndex);
        PinchState rightState = GetPinchState(rightPinchDistance);
        PinchState leftState = PinchState.Unknown;

        if (leftHandOk)
        {
            float leftPinchDistance = Vector3.Distance(leftThumb, leftIndex);
            leftState = GetPinchState(leftPinchDistance);
        }

        UpdateGazeTarget();

        if(rightState == PinchState.FullRelease)
        {
            // FullRelease 作为一轮交互的结束信号，用来统一清空选择。
            ClearAllSelectedTargets();
            ResetSubselectionState();
            return;
        }

        // 只有右手处于 SemiPinch 时，才允许进入论文定义的“子选择”阶段。
        bool multiSeleectionMode = rightState == PinchState.SemiPinch;

        if(!multiSeleectionMode || currentTarget == null)
        {
            // 一旦退出 SemiPinch，或者 gaze 当前没有命中目标，就重置 technique 内部状态。
            ResetSubselectionState();
            previousLeftFullPinch = leftState == PinchState.FullPinch;
            return;
        }

        // 四种 technique 共用同一套前置状态，但确认动作各不相同。
        switch (currentTechnique)
        {
            case Technique.SemiDwell:
                UpdateSemiDwell();
                break;
            case Technique.SemiSwipe:
                UpdateSemiSwipe(rightPalm.position);
                break;
            case Technique.SemiTilt:
                UpdateSemiTilt(rightPalm.rotation);
                break;
            case Technique.SemiNDH:
                UpdateSemiNDH(leftState);
                break;
        }

        previousLeftFullPinch = leftState == PinchState.FullPinch;
    }

    private PinchState GetPinchState(float distance)
    {
        // 这里把连续距离映射成离散状态，后续逻辑只消费状态，不直接关心具体距离。
        if(distance <= fullPinchMaxDistance)
        {
            return PinchState.FullPinch;
        }

        if(distance >= semiPinchMinDistance && distance <= semiPinchMaxDistance)
        {
            return PinchState.SemiPinch;
        }

        if(distance >= fullReleaseMinDistance)
        {
            return PinchState.FullRelease;
        }

        return PinchState.Unknown;
    }

    private void UpdateGazeTarget()
    {
        PinchTarget hitTarget = null;

        if(inputProvider.TryGetGazeRay(out Ray gazeRay))
        {
            // 目标检测和菜单检测分层处理，这里只关注 targetLayer。
            if(Physics.Raycast(gazeRay, out RaycastHit hit, 50f, targetLayer))
            {
                hitTarget = hit.collider.GetComponentInParent<PinchTarget>();
            }
        }

        if(currentTarget != null && currentTarget != hitTarget)
        {
            // gaze 离开旧目标时及时取消 hover，避免视觉状态残留。
            currentTarget.SteHovered(false);
        }

        currentTarget = hitTarget;

        if(currentTarget != null)
        {
            // 只有当前 gaze 命中的目标会被设为 hover。
            currentTarget.SteHovered(true);
        }
    }

    private void UpdateSemiDwell()
    {
        if (dwellTriggered)
        {
            return;
        }

        // Dwell 的含义是“持续保持一段时间”。
        // 所以这里每帧累计时间，达到阈值后触发一次，然后锁住直到离开当前 SemiPinch。
        dwellTimer += Time.deltaTime;

        if(dwellTimer >= semiDwellTime)
        {
            ToggleCurrentTarget();

            dwellTriggered = true;
        }
    }

    private void UpdateSemiSwipe(Vector3 rightPalmPosition)
    {
        if (!swipeArmed)
        {
            // 进入 SemiSwipe 的第一帧先记录一个起点。
            // 之后不是始终对比最初起点，而是按逐帧增量累计左滑距离。
            swipeStartPalmPosition = rightPalmPosition;
            swipeAccumulatedLeftDistance = 0f;
            swipeArmed = true;
            return;
        }

        // Swipe 方向以相机坐标为基准，这样“向左”总是相对用户视角成立。
        Vector3 cameraLeft = -xrCamera.transform.right;

        float leftMovement = Vector3.Dot(
            rightPalmPosition - swipeStartPalmPosition,
            cameraLeft
        );

        // 只累计向左分量，向右回摆会被忽略。
        // 这样用户不需要一直维持单调左移，手势容错会明显更高。
        if(leftMovement > 0f)
        {
            swipeAccumulatedLeftDistance += leftMovement;
        }

        // 每一帧都把当前位置作为新的参考点，形成增量式累计。
        // 这样一次长 Swipe 和几段短 Swipe 的组合都能被正确累加。
        swipeStartPalmPosition = rightPalmPosition;

        if(swipeAccumulatedLeftDistance >= semiSwipeDistance)
        {
            ToggleCurrentTarget();
            swipeArmed = false;
            swipeAccumulatedLeftDistance = 0f;
        }
    }

    private void UpdateSemiTilt(Quaternion rightPalmRotation)
    {
        if(tiltTriggered)
        {
            return;
        }

        if (!tiltArmed)
        {
            // Tilt 的关键不是绝对角度，而是“相对于进入手势那一刻”的变化量。
            // 所以第一帧先记录基准朝向，后续都和它比较。
            tiltStartPalmRotation = rightPalmRotation;
            tiltArmed = true;
            return;
        }

        Vector3 startUp = tiltStartPalmRotation * Vector3.up;
        Vector3 currentUp = rightPalmRotation * Vector3.up;

        float signedAngle = Vector3.SignedAngle(
            startUp,
            currentUp,
            xrCamera.transform.forward
        );

        if(signedAngle >= semiTiltAngle)
        {
            ToggleCurrentTarget();
            // 一次 SemiPinch 阶段内只触发一次，避免持续倾斜时反复切换。
            tiltTriggered = true;
        }
    }

    private void UpdateSemiNDH(PinchState leftState)
    {
        bool leftFullPinch = leftState == PinchState.FullPinch;

        // NDH 的确认动作来自非主手，所以这里只监听左手从“未全捏”到“全捏”的瞬间。
        if(leftFullPinch && !previousLeftFullPinch)
        {
            ToggleCurrentTarget();
        }
    }

    private void ToggleCurrentTarget()
    {
        if(currentTarget == null)
        {
            return;
        }

        // 当前实现是“命中哪个目标，就切换哪个目标的选中状态”。
        currentTarget.ToggleSelected();
    }

    private void ClearHover()
    {
        if(currentTarget != null)
        {
            currentTarget.SteHovered(false);
            currentTarget = null;
        }
    }

    private void ClearAllSelectedTargets()
    {
        // FullRelease 时清空所有目标，而不是只清空 gaze 当前命中的那个。
        foreach(PinchTarget target in allTargets)
        {
            target.ClearSelected();
        }
    }

    private void ResetSubselectionState()
    {
        // 一旦 gaze 丢失、退出 SemiPinch 或切换 technique，都要把子状态清空。
        dwellTimer = 0f;
        dwellTriggered = false;
        swipeArmed = false;
        swipeAccumulatedLeftDistance = 0f;
        tiltArmed = false;
        tiltTriggered = false;
    }

    public void SetTechnique(int techniqueIndex)
    {
        // 切换 technique 时，让所有目标回到初始显示状态，避免把上一种方式的结果带到下一轮。
        ClearHover();
        ClearAllSelectedTargets();
        // 切换 technique 时立即清掉旧 technique 的中间状态，避免跨 technique 残留。
        currentTechnique = (Technique)techniqueIndex;
        ResetSubselectionState();
        RefreshTechniqueStatusLabel();
        Debug.Log("Current Technique:" + currentTechnique);
    }

    private void EnsureTechniqueStatusLabel()
    {
        Transform anchor = techniqueStatusAnchor;

        if(anchor == null)
        {
            GameObject techniqueMenuObject = GameObject.Find("TechniqueMenu");
            if(techniqueMenuObject != null)
            {
                anchor = techniqueMenuObject.transform;
            }
        }

        if(anchor == null)
        {
            anchor = transform;
        }

        techniqueStatusAnchor = anchor;

        // 运行时补一个简单的 3D 文本，避免场景里额外手工维护状态标签对象。
        // 这样即使场景里删除了状态文字，代码也能自动恢复。
        Transform existingLabel = anchor.Find("TechniqueStatusLabel");

        if(existingLabel == null)
        {
            GameObject labelObject = new GameObject("TechniqueStatusLabel");
            labelObject.layer = anchor.gameObject.layer;

            Transform labelTransform = labelObject.transform;
            labelTransform.SetParent(anchor, false);
            labelTransform.localPosition = techniqueStatusOffset;
            labelTransform.localRotation = Quaternion.identity;
            labelTransform.localScale = Vector3.one;

            techniqueStatusText = labelObject.AddComponent<TextMesh>();
        }
        else
        {
            techniqueStatusText = existingLabel.GetComponent<TextMesh>();

            if(techniqueStatusText == null)
            {
                techniqueStatusText = existingLabel.gameObject.AddComponent<TextMesh>();
            }
        }

        if(techniqueStatusText == null)
        {
            return;
        }

        techniqueStatusText.anchor = TextAnchor.MiddleCenter;
        techniqueStatusText.alignment = TextAlignment.Center;
        techniqueStatusText.fontSize = techniqueStatusFontSize;
        techniqueStatusText.characterSize = techniqueStatusCharacterSize;
        techniqueStatusText.color = techniqueStatusColor;

        Font arialFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
        techniqueStatusText.font = arialFont;

        MeshRenderer labelRenderer = techniqueStatusText.GetComponent<MeshRenderer>();
        if(labelRenderer != null && arialFont != null)
        {
            labelRenderer.sharedMaterial = arialFont.material;
            labelRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            labelRenderer.receiveShadows = false;
        }
    }

    private void RefreshTechniqueStatusLabel()
    {
        if(techniqueStatusText == null)
        {
            return;
        }

        // 当前状态文字只展示 technique 名称，不和按钮高亮耦合。
        techniqueStatusText.text = "Current: " + GetTechniqueDisplayName(currentTechnique);
        techniqueStatusText.transform.localPosition = techniqueStatusOffset;
        techniqueStatusText.transform.localRotation = Quaternion.identity;
    }

    private string GetTechniqueDisplayName(Technique technique)
    {
        switch (technique)
        {
            case Technique.SemiDwell:
                return "SemiDwell";
            case Technique.SemiSwipe:
                return "SemiSwipe";
            case Technique.SemiTilt:
                return "SemiTilt";
            case Technique.SemiNDH:
                return "SemiNDH";
            default:
                return technique.ToString();
        }
    }
}
