using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine;

namespace AvatarDress.Editor
{
    /// <summary>
    /// "AvatarDress/Dress Lit" 머티리얼 인스펙터. URP Lit 과 같은 화면에 "옷 색" 접이식 영역을 더한다.
    /// (URP 의 LitShader GUI 는 internal 이라 상속할 수 없어 같은 구성을 BaseShaderGUI 위에 다시 만든다. 디테일 맵 영역은 뺐다.)
    /// </summary>
    internal sealed class DressLitShaderGUI : BaseShaderGUI
    {
        private const uint DressColorsFoldout = 1u << 8;

        private static readonly GUIContent DressHeader = new("옷 색 (Dress Colors)");
        private static readonly GUIContent MaskLabel = new("색 마스크",
            "R·G·B 가 색 채널 1·2·3 의 영역. 검정인 곳은 텍스처 그대로.\nChibi 는 생성기가 자동으로 만든다.");
        private static readonly GUIContent SourceLabel = new("원래색", "텍스처에서 이 영역의 대표색. 이 색인 텍셀이 정확히 '보일 색'이 된다.");
        private static readonly GUIContent ColorLabel = new("보일 색", "머티리얼 미리보기용. 게임에서는 아이템 정의의 기본색/DressController.SetColor 가 덮어쓴다.");
        private static readonly GUIContent ResetLabel = new("원래대로", "보일 색 = 원래색 (텍스처 그대로)");

        private static readonly string[] WorkflowModeNames = System.Enum.GetNames(typeof(LitGUI.WorkflowMode));

        private LitGUI.LitProperties litProperties;
        private MaterialProperty mask;
        private readonly MaterialProperty[] sources = new MaterialProperty[DressColors.MaxChannels];
        private readonly MaterialProperty[] colors = new MaterialProperty[DressColors.MaxChannels];

        public override void FindProperties(MaterialProperty[] properties)
        {
            base.FindProperties(properties);
            litProperties = new LitGUI.LitProperties(properties);
            mask = FindProperty("_DressMask", properties, false);
            for (int i = 0; i < DressColors.MaxChannels; i++)
            {
                sources[i] = FindProperty($"_DressSource{i + 1}", properties, false);
                colors[i] = FindProperty(DressColors.PropertyName(i), properties, false);
            }
            patternPos = FindProperty(DressPatterns.PositionMapName, properties, false);
            patternNormal = FindProperty(DressPatterns.NormalMapName, properties, false);
            pattern = FindProperty("_DressPattern", properties, false);
            patternColor = FindProperty("_DressPatternColor", properties, false);
        }

        private MaterialProperty patternPos, patternNormal, pattern, patternColor;

        public override void FillAdditionalFoldouts(MaterialHeaderScopeList materialScopesList)
        {
            materialScopesList.RegisterHeaderScope(DressHeader, DressColorsFoldout, DrawDressColors);
        }

        public override void ValidateMaterial(Material material)
        {
            SetMaterialKeywords(material, LitGUI.SetMaterialKeywords);
        }

        public override void DrawSurfaceOptions(Material material)
        {
            EditorGUIUtility.labelWidth = 0f;
            if (litProperties.workflowMode != null)
                DoPopup(LitGUI.Styles.workflowModeText, litProperties.workflowMode, WorkflowModeNames);
            base.DrawSurfaceOptions(material);
        }

        public override void DrawSurfaceInputs(Material material)
        {
            base.DrawSurfaceInputs(material);
            LitGUI.Inputs(litProperties, materialEditor, material);
            DrawEmissionProperties(material, true);
            DrawTileOffset(materialEditor, baseMapProp);
        }

        public override void DrawAdvancedOptions(Material material)
        {
            if (litProperties.reflections != null && litProperties.highlights != null)
            {
                materialEditor.ShaderProperty(litProperties.highlights, LitGUI.Styles.highlightsText);
                materialEditor.ShaderProperty(litProperties.reflections, LitGUI.Styles.reflectionsText);
            }
            base.DrawAdvancedOptions(material);
        }

        private void DrawDressColors(Material material)
        {
            if (mask == null) return;
            materialEditor.TexturePropertySingleLine(MaskLabel, mask);
            if (mask.textureValue == null)
            {
                EditorGUILayout.HelpBox("마스크가 없으면 색이 바뀌지 않습니다.", MessageType.Info);
                return;
            }

            for (int i = 0; i < DressColors.MaxChannels; i++)
            {
                if (sources[i] == null || colors[i] == null) continue;
                EditorGUILayout.Space(2f);
                EditorGUILayout.LabelField($"채널 {i + 1} ({"RGB"[i]})", EditorStyles.boldLabel);
                using (new EditorGUI.IndentLevelScope())
                {
                    materialEditor.ColorProperty(sources[i], SourceLabel.text);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        materialEditor.ColorProperty(colors[i], ColorLabel.text);
                        if (GUILayout.Button(ResetLabel, EditorStyles.miniButton, GUILayout.Width(64f)))
                            colors[i].colorValue = sources[i].colorValue;
                    }
                }
            }

            if (patternPos == null) return;
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("무늬 (채널 1 영역)", EditorStyles.boldLabel);
            using (new EditorGUI.IndentLevelScope())
            {
                materialEditor.TexturePropertySingleLine(new GUIContent("위치 맵", "DressPatternMapBuilder 가 굽는다"), patternPos);
                if (patternNormal != null) materialEditor.TexturePropertySingleLine(new GUIContent("법선 맵"), patternNormal);
                if (patternPos.textureValue == null)
                {
                    EditorGUILayout.HelpBox("위치 맵이 없으면 무늬를 쓸 수 없습니다.", MessageType.Info);
                    return;
                }
                if (pattern != null)
                    materialEditor.VectorProperty(pattern, "모양·밀도·크기 (미리보기)");
                if (patternColor != null) materialEditor.ColorProperty(patternColor, "무늬 색 (미리보기)");
            }
        }
    }
}
