using UnityEngine;

// 菜单按钮脚本。
// 它有两项职责：
// 1. 在被确认时通知 PinchCatcherManager 切换 technique
// 2. 在运行时为按钮补一个简单的文本标签，减少场景手工配置
public class TechniqueButton : MonoBehaviour
{
    public PinchCatcherManager manager;
    public int techniqueIndex;

    public Material normalMat;
    public Material selectedMat;

    private Renderer rend;
    private TextMesh labelText;

    [Header("Label")]
    // 如果场景里没有手动填写标题，会根据 techniqueIndex 自动生成默认文案。
    public string displayTitle;
    public Vector3 labelOffset = new Vector3(0f, 0f, -0.03f);
    public int labelFontSize = 48;
    public float labelCharacterSize = 0.015f;
    public Color labelColor = Color.white;

    private void Awake()
    {
        rend = GetComponent<Renderer>();

        // 按钮文字默认根据 techniqueIndex 自动推断，避免场景里重复手填。
        // 这样只要 techniqueIndex 正确，按钮文字和行为就会保持一致。
        ApplyDefaultLabelIfNeeded();
        EnsureLabel();
        RefreshLabel();
        SetSelected(false);
    }

    public void Activate()
    {
        if(manager != null)
        {
            // 具体的 technique 切换仍然交给 PinchCatcherManager 统一处理。
            manager.SetTechnique(techniqueIndex);
        }
    }

    public void SetSelected(bool selected)
    {
        if(rend == null)return;

        // 这里的 selected 表示“按钮当前被 gaze 命中”，不是当前 technique 已被确认。
        if (selected)
        {
            rend.material = selectedMat;
        }
        else
        {
            rend.material = normalMat;
        }
    }

    private void ApplyDefaultLabelIfNeeded()
    {
        if(!string.IsNullOrWhiteSpace(displayTitle))
        {
            return;
        }

        // 让按钮标题和 techniqueIndex 建立固定映射，便于菜单脚本自动生成。
        switch (techniqueIndex)
        {
            case 0:
                displayTitle = "Dwell";
                break;
            case 1:
                displayTitle = "Swipe";
                break;
            case 2:
                displayTitle = "Tilt";
                break;
            case 3:
                displayTitle = "NDH";
                break;
        }
    }

    private void EnsureLabel()
    {
        string labelName = gameObject.name + "_Label";
        Transform labelParent = transform.parent != null ? transform.parent : transform;
        Transform existingLabel = labelParent.Find(labelName);

        if(existingLabel == null)
        {
            // 文字对象在运行时动态创建，这样按钮 prefab / 场景结构更简单。
            GameObject labelObject = new GameObject(labelName);
            labelObject.layer = gameObject.layer;

            Transform labelTransform = labelObject.transform;
            labelTransform.SetParent(labelParent, false);
            labelTransform.localPosition = transform.localPosition + labelOffset;
            labelTransform.localRotation = transform.localRotation;
            labelTransform.localScale = Vector3.one;

            labelText = labelObject.AddComponent<TextMesh>();
        }
        else
        {
            // 如果场景里已经存在同名标签，就直接复用，避免重复创建多个文本。
            labelText = existingLabel.GetComponent<TextMesh>();

            if(labelText == null)
            {
                labelText = existingLabel.gameObject.AddComponent<TextMesh>();
            }
        }

        ConfigureLabel();
    }

    private void ConfigureLabel()
    {
        if(labelText == null)
        {
            return;
        }

        // 这里用内置 TextMesh，足够满足简短标签展示，不需要额外 UI 画布。
        // 对这种 3D 菜单而言，直接跟随物体变换也更直观。
        labelText.anchor = TextAnchor.MiddleCenter;
        labelText.alignment = TextAlignment.Center;
        labelText.fontSize = labelFontSize;
        labelText.characterSize = labelCharacterSize;
        labelText.color = labelColor;
        labelText.richText = true;

        Font arialFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
        labelText.font = arialFont;

        MeshRenderer labelRenderer = labelText.GetComponent<MeshRenderer>();
        if(labelRenderer != null && arialFont != null)
        {
            // 标签只是辅助说明，不参与阴影可以减少视觉噪音。
            labelRenderer.sharedMaterial = arialFont.material;
            labelRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            labelRenderer.receiveShadows = false;
        }
    }

    private void RefreshLabel()
    {
        if(labelText == null)
        {
            return;
        }

        labelText.text = displayTitle;

        // 标签位置跟随按钮的局部坐标，便于整体移动菜单。
        // 只要菜单父物体一起移动，文字和按钮仍然会保持对齐。
        Transform labelTransform = labelText.transform;
        labelTransform.localPosition = transform.localPosition + labelOffset;
        labelTransform.localRotation = transform.localRotation;
    }
}
