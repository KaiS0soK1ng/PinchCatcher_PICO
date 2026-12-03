using UnityEngine;

// 挂在每个可选目标上的显示控制脚本。
// 它不负责决定“该不该被选中”，只负责把外部传入的 hover / selected 状态转成材质表现。
public class PinchTarget : MonoBehaviour
{
    [Header("References")]
    public Renderer visualRenderer;

    [Header("Materials")]
    public Material normalMat;
    public Material hoverMat;
    public Material selectedMat;

    public bool IsHovered{ get; private set;}
    public bool IsSelected{ get; private set;}

    private void Awake()
    {
        // 启动时主动刷新一次材质，保证实例化后就处于可预期状态。
        Refresh();
    }

    // 由 gaze 命中逻辑调用，用来更新 hover 状态。
    public void SteHovered(bool hovered)
    {
        IsHovered = hovered;
        Refresh();
    }

    // 由具体 technique 触发调用，用来在已选 / 未选之间切换。
    public void ToggleSelected()
    {
        IsSelected = !IsSelected;
        Refresh();
    }

    // FullRelease 时统一调用，清除所有目标的选中状态。
    public void ClearSelected()
    {
        IsSelected = false;
        Refresh();
    }

    private void Refresh()
    {
        // 如果未绑定 Renderer，直接返回，避免运行时报空引用。
        if(visualRenderer == null)return;

        // 选中优先级高于 hover：
        // 一个目标如果已经被选中，即使 gaze 仍然停留在它上面，也继续显示 selectedMat。
        if (IsSelected)
        {
            visualRenderer.material = selectedMat;
        }
        else if (IsHovered)
        {
            visualRenderer.material = hoverMat;
        }
        else
        {
            visualRenderer.material = normalMat;
        }
    }
}
