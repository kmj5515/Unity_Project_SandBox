namespace Demo
{
    /// <summary>
    /// 로딩 화면 아래쪽 팁 문장. 키 이름은 키보드 기준으로 적는다(로딩 중에는 입력 장치가 바뀌지 않는다).
    /// 한 줄에 들어가게 <see cref="MaxLength"/>자 이하로 쓴다. 바로 앞에 보여 준 팁은 다시 고르지 않는다.
    /// </summary>
    public static class LoadingTips
    {
        public const int MaxLength = 60;

        public static readonly string[] All =
        {
            "C 키나 오른쪽 아래 옷장 버튼으로 언제든 옷을 갈아입을 수 있어요.",
            "로즈에게 말을 걸면 옷장을 열어 줘요. 옷 고르는 걸 도와준대요.",
            "옷장의 '랜덤 코디'를 누르면 아무렇게나 골라 줘요. 의외로 잘 어울려요!",
            "마음에 드는 차림은 '내 코디'에 저장해 두고 언제든 다시 입을 수 있어요.",
            "E 키로 마을 사람에게 말을 걸거나 집 문을 열 수 있어요.",
            "비나 눈이 오는 날엔 마을 사람들이 날씨 이야기를 먼저 꺼내요.",
            "F2 키로 날씨 관리자를 열어 계절·날씨·시간을 바꿀 수 있어요.",
            "같이 하기에서는 방을 연 사람의 날씨와 시간을 모두가 함께 봐요.",
            "양들은 겁이 많아요. 가까이 가면 슬금슬금 도망가니 천천히 다가가 보세요.",
            "Esc 키로 메뉴를 열면 소리 크기를 바꾸거나 저장할 수 있어요.",
            "같이 하기는 최대 4명까지! 같은 PC에서는 주소 127.0.0.1로 참가해요.",
            "목장지기 뭉게는 털 깎는 날마다 할머니에게 스웨터를 떠 달라고 조른대요.",
            "길마다 발소리가 달라요. 돌길과 풀밭을 번갈아 걸어 보세요.",
        };

        private static readonly System.Random rng = new();
        private static int last = -1;

        /// <summary>다음 팁. 바로 앞 팁은 피한다.</summary>
        public static string Next()
        {
            int index = LoadingArt.Pick(All.Length, last, rng);
            if (index < 0) return null;
            last = index;
            return All[index];
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => last = -1;
    }
}
