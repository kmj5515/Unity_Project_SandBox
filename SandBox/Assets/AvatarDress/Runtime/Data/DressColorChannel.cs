using System;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 아이템의 색 채널 하나. 실제로 어느 부분이 바뀌는지는 아이템 머티리얼(재색칠 셰이더의 마스크)이 정한다.
    /// 채널 i 의 색은 MaterialPropertyBlock 의 DressColors.PropertyId(i) 로 아이템의 모든 렌더러에 들어간다.
    /// </summary>
    [Serializable]
    public sealed class DressColorChannel
    {
        [Tooltip("UI 에 보일 이름. 예: 메인, 포인트")]
        public string Name;
        [Tooltip("장착할 때의 색. 머티리얼의 원래색과 같으면 텍스처 그대로 보인다.\n같은 프리팹으로 기본색만 다른 아이템(파란 티셔츠 등)을 만들 때 여기만 바꾼다.")]
        public Color DefaultColor = Color.white;
    }

    /// <summary>재색칠 셰이더와의 약속: 채널 i(0부터) → 셰이더 속성 _DressColor{i+1}.</summary>
    public static class DressColors
    {
        /// <summary>마스크 텍스처의 R·G·B 채널 수.</summary>
        public const int MaxChannels = 3;

        private static readonly string[] Names = { "_DressColor1", "_DressColor2", "_DressColor3" };
        private static readonly int[] Ids =
        {
            Shader.PropertyToID(Names[0]), Shader.PropertyToID(Names[1]), Shader.PropertyToID(Names[2]),
        };

        public static string PropertyName(int channel) => Names[channel];
        public static int PropertyId(int channel) => Ids[channel];
    }
}
