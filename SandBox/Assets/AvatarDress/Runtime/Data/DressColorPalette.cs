using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 고를 수 있는 색 목록. 커스터마이징 화면의 스와치와 랜덤 코디가 같이 쓴다.
    /// 자유 피커 대신 팔레트로 두어 아트 톤이 깨지는 색 조합을 막는다.
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Color Palette", fileName = "DressColorPalette")]
    public sealed class DressColorPalette : ScriptableObject
    {
        [Tooltip("옷·헤어 색 채널에서 고를 수 있는 색")]
        [SerializeField] private List<Color> itemColors = new();

        [Tooltip("피부색 후보")]
        [SerializeField] private List<Color> skinColors = new();

        public IReadOnlyList<Color> ItemColors => itemColors;
        public IReadOnlyList<Color> SkinColors => skinColors;

        internal void SetForTest(List<Color> items, List<Color> skins)
        {
            itemColors = items ?? new List<Color>();
            skinColors = skins ?? new List<Color>();
        }
    }
}
