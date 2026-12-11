using UnityEditor;
using UnityEngine;

namespace Demo.Editor
{
    /// <summary>
    /// 마을 데모 생성 단계들이 함께 쓰는 경로·크기·이름.
    /// 맵 배치와 씬 꾸밈(흙길 바닥 등)이 같은 값을 봐야 하므로 한곳에 둔다.
    /// 라이선스 에셋이라 결과물은 LocalContent(깃 제외)에 둔다.
    /// </summary>
    internal static class VillageDemoConfig
    {
        public const string SourceRoot = "Assets/OccaSoftware/Low Poly Fantasy Village";
        public const string Root = "Assets/LocalContent/Village";
        public const string MapName = "VillageMap";
        public const string MapPath = Root + "/" + MapName + ".asset";
        public const string ScenePath = Root + "/Demo/VillageDemo.unity";

        public static readonly Vector3Int MapSize = new(64, 16, 64);

        /// <summary>패키지 바닥(ground) 메시가 쓰는 팔레트 칸. 같은 머티리얼로 같은 풀색을 낸다.</summary>
        public static readonly Vector2 GrassUv = new(0.92f, 0.84f);
        /// <summary>흙길 색(팔레트 #C6A484). 회색 길 돌이 그 위에서 포장석으로 읽힌다.</summary>
        public static readonly Vector2 DirtUv = new(0.69f, 0.56f);

        /// <summary>길(셀 단위). 남북 길 x 29~34, 동서 길 z 25~30. 맵 배치와 흙길 바닥이 같은 값을 쓴다.</summary>
        public static readonly RectInt RoadNorthSouth = new(29, 0, 5, 50);
        public static readonly RectInt RoadEastWest = new(4, 25, 55, 5);

        /// <summary>
        /// 길 돌 윗면이 원본에서 정확히 y=0이라 바닥과 같은 높이로 깜빡이고, 흙길 바닥을 깔면 묻힌다.
        /// 래퍼 안에서 이만큼 띄워 흙길(y=<see cref="RoadBedHeight"/>) 위로 올라오게 한다.
        /// </summary>
        public const float PathLift = 0.04f;
        public const float RoadBedHeight = 0.015f;

        // 씬 루트 오브젝트 이름. 여러 단계가 이 이름으로 서로의 결과물을 찾는다.
        public const string PlayerName = "Player";
        public const string BackdropName = "Backdrop";
        public const string RoadBedName = "RoadBed";
        public const string OutskirtsName = "Outskirts";

        // 발소리 바닥 재질
        public const string GrassSurface = "Grass";
        public const string DirtSurface = "Dirt";
        /// <summary>실내 나무 바닥.</summary>
        public const string WoodSurface = "Wood";

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
