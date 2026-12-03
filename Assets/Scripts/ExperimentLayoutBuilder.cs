using Unity.VisualScripting;
using UnityEngine;

// 根据给定的行列数和间距，在场景里生成一整块实验目标网格。
// 这个脚本只负责“摆放目标”，不负责目标的交互逻辑。
public class ExperimentLayoutBuilder : MonoBehaviour
{
    [Header("Paper Parameters")]
    public int columns = 10;
    public int rows = 4;
    public float spacing = 1.0f;

    [Header("Prefab")]
    // 预制体
    public GameObject targetPrefab;

    [UnitHeaderInspectable("Opional Parent")]
    // 生成出来的目标物体的父物体
    // 如果没有手动指定，默认使用当前物体作为父物体
    public Transform targetParent;

    private void Start()
    {
        BuildTargets();
    }

    private void BuildTargets()
    {
        if(targetPrefab == null)
        {
            Debug.LogError("Target Prefab is missing.");
            return;
        }

        if(targetParent == null)
        {
            // 不单独指定父节点时，默认挂到当前物体下面，方便整体平移或缩放。
            targetParent = transform;
        }

        // 以中心为原点展开网格，保证不同列数 / 行数下布局仍然居中。
        float startX = -(columns - 1) * spacing / 2f;
        float startY = (rows - 1) * spacing / 2f;

        for(int r = 0; r < rows; r++)
        {
            for(int c = 0; c < columns; c++)
            {
                GameObject target = Instantiate(targetPrefab, targetParent);

                // 命名里保留行列索引，方便在 Hierarchy 里快速定位目标。
                target.name = $"Target_{r}_{c}";

                // 目标统一生成在局部坐标系下，方便整体移动整个实验面板。
                target.transform.localPosition = new Vector3(
                    startX + c * spacing,
                    startY - r * spacing,
                    -0.05f
                );

                target.transform.localRotation = Quaternion.identity;
                target.transform.localScale = Vector3.one;
            }
        }
    }
}
