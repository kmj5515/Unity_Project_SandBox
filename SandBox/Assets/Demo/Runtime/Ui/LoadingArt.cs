using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 씬 전환(로딩) 화면에 까는 마을 그림. Resources/LoadingScreens/loading_1..N(마을 장면 스크린샷)에서
    /// 한 장을 무작위로 고르되 바로 앞에 보여 준 그림은 다시 고르지 않는다. 쓰는 그림 하나만 메모리에 둔다.
    /// </summary>
    public static class LoadingArt
    {
        public const string Folder = "LoadingScreens";
        public const string Prefix = "loading_";
        public const int Count = 5;

        private static readonly System.Random rng = new();
        private static int last = -1;
        private static Texture2D current;

        /// <summary>0..count-1 중 하나. last(바로 앞 번호)는 count가 2 이상이면 피한다. count가 0이면 -1.</summary>
        public static int Pick(int count, int lastIndex, System.Random random)
        {
            if (count <= 0) return -1;
            if (count == 1) return 0;
            if (lastIndex < 0 || lastIndex >= count) return random.Next(count);
            int i = random.Next(count - 1);
            return i >= lastIndex ? i + 1 : i;
        }

        /// <summary>다음 그림을 불러온다. 그림이 없으면 null(검은 화면만 쓴다). 앞 그림은 메모리에서 내린다.</summary>
        public static Texture2D Next()
        {
            int index = Pick(Count, last, rng);
            if (index < 0) return null;
            var texture = Resources.Load<Texture2D>($"{Folder}/{Prefix}{index + 1}");
            if (texture == null) return null;
            if (current != null && current != texture) Resources.UnloadAsset(current);
            current = texture;
            last = index;
            return texture;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            last = -1;
            current = null;
        }
    }
}
