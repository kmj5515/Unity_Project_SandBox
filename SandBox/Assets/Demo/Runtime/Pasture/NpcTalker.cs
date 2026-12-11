using System.Collections.Generic;
using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>
    /// 말을 걸 수 있는 NPC. 플레이어가 radius 안에 들어오면 문과 같은 안내("[E] 뭉게와 이야기하기")가 뜨고,
    /// E를 누르면 <see cref="NpcDialogueView"/>에 대사를 띄운다. 이야기하는 동안은 말 건 사람 쪽으로 돌아본다.
    /// 안내·키 처리는 플레이어의 <see cref="DoorInteractor"/>가 문과 함께 맡는다(같은 E, 같은 안내).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcTalker : MonoBehaviour
    {
        private static readonly List<NpcTalker> active = new();

        [SerializeField] private string displayName = "뭉게";
        [Tooltip("이 거리(m) 안에서 말을 걸 수 있다.")]
        [SerializeField, Min(0.5f)] private float radius = 2.4f;
        [Tooltip("처음 말을 걸 때 차례로 하는 말")]
        [SerializeField, TextArea] private string[] greeting =
        {
            "어서 와! 우리 목장에 온 걸 환영해. 나는 목장지기 뭉게야.",
            "양들은 겁이 많아서 가까이 가면 슬금슬금 도망가. 천천히 다가가 봐.",
        };
        [Tooltip("그다음부터 한 줄씩 고르는 말(바로 앞에 한 말은 다시 안 한다)")]
        [SerializeField, TextArea] private string[] chatter =
        {
            "이 스웨터? 내 털로 직접 짰어. 따뜻해 보이지?",
            "하얀 애가 솜이, 까만 애가 콩이야. 염소는… 자기가 양인 줄 알아.",
            "옷 갈아입기로 멋 좀 내 봐. 나도 목도리는 매일 바꿔.",
            "해가 좋은 날엔 양들이 풀을 더 많이 뜯어.",
            "비 오는 날엔 털이 무거워져서 다들 꼼짝도 안 해.",
            "마을 큰길을 따라 쭉 오면 바로 여기야. 또 놀러 와!",
        };
        [Tooltip("말 걸 때 돌아보는 속도(도/초)")]
        [SerializeField] private float turnSpeed = 360f;
        [Tooltip("대화가 끝나면 처음 보던 방향으로 돌아간다. 돌아다니는 NPC는 끈다(방향은 VillagerWander가 정한다).")]
        [SerializeField] private bool returnToHomeYaw = true;
        [SerializeField] private NpcDialogueView dialogue;

        private NpcConversation conversation;
        private Transform listener;
        private float homeYaw;
        private bool talking;
        private int closedFrame = -1;

        public string DisplayName => displayName;
        public float Radius => radius;
        public bool IsTalking => talking;
        public string Prompt => $"{displayName}{Josa.WaGwa(displayName)} 이야기하기";

        public void Configure(string newName, NpcDialogueView view)
        {
            if (!string.IsNullOrEmpty(newName)) displayName = newName;
            dialogue = view;
        }

        /// <summary>이름·대화창과 함께 대사도 바꾼다(배치 도구용). 빈 배열이면 그 대사는 그대로 둔다.</summary>
        public void Configure(string newName, NpcDialogueView view, string[] newGreeting, string[] newChatter)
        {
            Configure(newName, view);
            if (newGreeting != null && newGreeting.Length > 0) greeting = newGreeting;
            if (newChatter != null && newChatter.Length > 0) chatter = newChatter;
        }

        private void Awake()
        {
            conversation = new NpcConversation(greeting, chatter);
            homeYaw = transform.eulerAngles.y;
        }

        private void OnEnable() => active.Add(this);
        private void OnDisable()
        {
            active.Remove(this);
            if (talking && dialogue != null && dialogue.Speaker == this) dialogue.Close();
        }

        /// <summary>position에서 말을 걸 수 있는 가장 가까운 NPC. 없으면 null.</summary>
        public static NpcTalker FindNearest(Vector3 position)
        {
            NpcTalker best = null;
            float bestSq = float.PositiveInfinity;
            foreach (var t in active)
            {
                if (t == null || t.talking) continue;
                var d = t.transform.position - position;
                if (Mathf.Abs(d.y) > 2.5f) continue; // 다른 층
                d.y = 0f;
                float sq = d.sqrMagnitude;
                if (sq <= t.radius * t.radius && sq < bestSq)
                {
                    bestSq = sq;
                    best = t;
                }
            }
            return best;
        }

        /// <summary>who가 말을 건다. 대화창이 없거나 이미 다른 창이 떠 있으면 false.</summary>
        public bool Talk(Transform who)
        {
            // 마지막 줄을 닫은 그 E로 다시 말을 걸지 않게 한다.
            if (talking || Time.frameCount == closedFrame) return false;
            if (dialogue == null) dialogue = FindAnyObjectByType<NpcDialogueView>();
            if (dialogue == null)
            {
                Debug.LogWarning($"[NpcTalker] 대화창(NpcDialogueView)이 씬에 없어 {displayName}이(가) 말을 못 합니다.", this);
                return false;
            }
            listener = who;
            talking = true;
            if (dialogue.Show(this, conversation)) return true;
            talking = false;
            listener = null;
            return false;
        }

        internal void OnDialogueClosed()
        {
            talking = false;
            listener = null;
            closedFrame = Time.frameCount;
        }

        /// <summary>대화가 끝나면 처음 방향으로 돌아갈지. 끄면 대화 중에만 돌아본다.</summary>
        public bool ReturnToHomeYaw
        {
            get => returnToHomeYaw;
            set => returnToHomeYaw = value;
        }

        private void Update()
        {
            if (!talking && !returnToHomeYaw) return;
            float want = homeYaw;
            if (talking && listener != null)
            {
                var d = listener.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.01f) want = Quaternion.LookRotation(d).eulerAngles.y;
            }
            float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, want, turnSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => active.Clear();
    }

    /// <summary>한국어 조사.</summary>
    public static class Josa
    {
        /// <summary>앞 글자에 받침이 있으면 "과", 없으면 "와". 한글이 아니면 "와".</summary>
        public static string WaGwa(string word)
        {
            if (string.IsNullOrEmpty(word)) return "와";
            char c = word[word.Length - 1];
            if (c < '가' || c > '힣') return "와";
            return (c - 0xAC00) % 28 != 0 ? "과" : "와";
        }
    }
}
