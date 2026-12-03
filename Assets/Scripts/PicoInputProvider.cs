using UnityEngine;
using Unity.XR.PXR;
using System;
using UnityEngine.XR;

// 统一封装 PICO 的输入读取逻辑。
// 业务层只关心“能不能拿到 gaze ray / 手指位置 / pinch 距离”，
// 不需要知道底层是通过哪些 SDK 接口、哪些关节索引拿到数据。
public class PicoInputProvider : MonoBehaviour
{
    [Header("XR Camera")]
    public Camera xrCamera;

    [Header("Pinch Settings")]
    public float pinchThresgold = 0.025f;

    // SDK 每次写入右手关节数据的缓存。
    // 缓存下来可以避免业务脚本重复直接访问底层结构。
    private HandJointLocations rightHandLocations = new HandJointLocations();
    // SDK 每次写入左手关节数据的缓存。
    private HandJointLocations leftHandLocations = new HandJointLocations();


    // 这里把 PICO 的关节索引显式列出来，是为了避免后面直接写“魔法数字”。
    // 当前项目只实际用到了 ThumbTip / IndexTip / Palm，但保留完整枚举更容易对照 SDK 文档。
    private enum PicoHandJoint
    {
        Palm = 0,
        Wrist = 1,

        ThumbMetacarpal = 2,
        ThumbProximal = 3,
        ThumbDistal = 4,
        ThumbTip = 5,

        IndexMetacarpal = 6,
        IndexProximal = 7,
        IndexIntermediate = 8,
        IndexDistal = 9,
        IndexTip = 10,

        MiddleMetacarpal = 11,
        MiddleProximal = 12,
        MiddleIntermediate = 13,
        MiddleDistal = 14,
        MiddleTip = 15,

        RingMetacarpal = 16,
        RingProximal = 17,
        RingIntermediate = 18,
        RingDistal = 19,
        RingTip = 20,

        LittleMetacarpal = 21,
        LittleProximal = 22,
        LittleIntermediate = 23,
        LittleDistal = 24,
        LittleTip = 25
    }

    // 尝试把当前眼动方向转换成一条可用于 Physics.Raycast 的世界空间射线。
    // 返回 false 表示这一帧没有可用 gaze 数据，调用方应跳过 gaze 命中逻辑。
    public bool TryGetGazeRay(out Ray ray)
    {
        ray = new Ray();

        if(xrCamera == null)
        {
            return false;
        }

        if(PXR_Manager.Instance == null || !PXR_Manager.Instance.eyeTracking)
        {
            return false;
        }

        bool statusSuccess = PXR_EyeTracking.GetCombinedEyePoseStatus(out uint eyePoseStatus);
        bool gazeSuccess = PXR_EyeTracking.GetCombineEyeGazeVector(out Vector3 gazeDirLocal);

        // 这里分两层校验：
        // 1. eye pose status 必须有效，说明追踪状态本身可用；
        // 2. gaze 向量必须成功获取且不是零向量，说明这一帧真的有方向信息。
        // 只有两层都通过，后面的射线检测才有意义。
        if(!statusSuccess)
        {
            return false;
        }

        if(eyePoseStatus == 0)
        {
            return false;
        }

        if(!gazeSuccess)
        {
            return false;
        }

        if(gazeDirLocal.sqrMagnitude < 0.000001f)
        {
            return false;
        }

        Vector3 origin = xrCamera.transform.position;
        // SDK 返回的是“以 XR 相机为原点的局部方向”。
        // Unity 的 Physics.Raycast 需要的是世界空间方向，所以这里先归一化再做坐标转换。
        Vector3 direction = xrCamera.transform.TransformDirection(gazeDirLocal.normalized);

        ray = new Ray(origin, direction);

        return true;
    }

    // 读取指定手的一组最小必要信息：
    // - thumbTip / indexTip: 用于计算 pinch 距离
    // - palmPose: 用于 Swipe / Tilt 这类依赖手掌位置和朝向的 technique
    public bool TryGetHandData(
        HandType handType,
        out Vector3 thumbTip,
        out Vector3 indexTip,
        out Pose palmPose)
    {
        thumbTip = Vector3.zero;
        indexTip = Vector3.zero;
        palmPose = new Pose();

        bool success;
        HandJointLocations currentLocations;

        // 左右手分开读取，是因为 SDK 对每只手维护独立的关节缓存。
        if(handType == HandType.HandRight)
        {
            success = PXR_HandTracking.GetJointLocations(
                handType,
                ref rightHandLocations
            );

            currentLocations = rightHandLocations;
        }
        else
        {
            success = PXR_HandTracking.GetJointLocations(
                handType,
                ref leftHandLocations
            );

            currentLocations = leftHandLocations;
        }

        if (!success)
        {
            return false;
        }

        if(currentLocations.jointLocations == null)
        {
            return false;
        }

        // 当前项目只读取三个关节：
        // - 拇指尖和食指尖用于判断 pinch 程度
        // - 掌心用于计算 Swipe 位移和 Tilt 角度
        int thumbIndex = (int)PicoHandJoint.ThumbTip;
        int indexIndex = (int)PicoHandJoint.IndexTip;
        int palmIndex = (int)PicoHandJoint.Palm;

        int maxRequiredIndex = Mathf.Max(thumbIndex, indexIndex, palmIndex);
        if(currentLocations.jointLocations.Length <= maxRequiredIndex)
        {
            return false;
        }

        var thumbJoint = currentLocations.jointLocations[thumbIndex];
        var indexJoint = currentLocations.jointLocations[indexIndex];
        var palmJoint = currentLocations.jointLocations[palmIndex];

        thumbTip = thumbJoint.pose.Position.ToVector3();
        indexTip = indexJoint.pose.Position.ToVector3();

        palmPose = new Pose(
            palmJoint.pose.Position.ToVector3(),
            palmJoint.pose.Orientation.ToQuat()
        );

        return true;
    }

    // 这是业务层最常用的一个辅助方法：
    // 直接返回两指尖之间的欧氏距离，后续可以基于阈值判断 FullPinch / SemiPinch。
    public bool TryGetPinchDistance(
        HandType handType,
        out float pinchDistance)
    {
        pinchDistance = 0f;

        Vector3 thumbTip;
        Vector3 indexTip;
        Pose palmPose;

        bool success = TryGetHandData(
            handType,
            out thumbTip,
            out indexTip,
            out palmPose
        );

        if (!success)
        {
            return false;
        }

        pinchDistance = Vector3.Distance(thumbTip, indexTip);

        return true;
    }

    // 对 TryGetPinchDistance 的进一步封装。
    // 调用方只需要给一个阈值，就能直接得到“当前是否算 pinch”。
    public bool IsPinching(
        HandType handType,
        float customThreshold)
    {
        float distance;

        bool success = TryGetPinchDistance(
            handType,
            out distance
        );

        if (!success)
        {
            return false;
        }

        return distance <= customThreshold;
    }
}
