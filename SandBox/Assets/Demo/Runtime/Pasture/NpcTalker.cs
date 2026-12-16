using System.Collections;
using System.Collections.Generic;
using AvatarDress.UI;
using UnityEngine;
using Weather;

namespace Demo.Pasture
{
    /// <summary>
    /// 말을 걸 수 있는 NPC. 플레이어가 radius 안에 들어오면 문과 같은 안내("[F] 뭉게와 이야기하기")가 뜨고,
    /// F를 누르면 <see cref="NpcDialogueView"/>에 대사를 띄운다. 이야기하는 동안은 말 건 사람 쪽으로 돌아본다.
    /// 안내·키 처리는 플레이어의 <see cref="DoorInteractor"/>가 문과 함께 맡는다(같은 E, 같은 안내).
    /// 비·폭풍·눈이면 날씨 대사 한 줄을 먼저 한다(날씨가 바뀐 뒤 처음 말 걸 때 한 번).
    /// 옷장 권유(wardrobeOffer)가 있으면 늘 마지막 줄로 붙이고, 그 줄에서 넘기면 꾸미기 화면을 연다.
    /// 같이 하기: 다른 사람이 이 NPC와 이야기 중이면(<see cref="SetRemoteListener"/>) 내 화면에서도 그 사람을 돌아보고 바쁨(IsBusy)이 된다.
    /// 대사는 사람마다 따로 본다(여럿이 동시에 같은 NPC와 이야기할 수 있다).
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
        [Header("날씨 대사(비우면 날씨 이야기를 안 한다. 폭풍이 비어 있으면 비 대사). 기본값은 뭉게 것")]
        [SerializeField, TextArea] private string[] rainLines =
        {
            "비가 오네. 양들 털이 젖으면 무거워서 다들 꼼짝을 안 해.",
            "우비 입고 나왔어? 목장 흙길은 비 오면 미끄러우니까 조심해.",
        };
        [SerializeField, TextArea] private string[] stormLines =
        {
            "천둥 치면 양들이 한데 모여서 덜덜 떨어. 나도 사실 좀 무서워.",
        };
        [SerializeField, TextArea] private string[] snowLines =
        {
            "눈이다! 양들은 털옷이 있어서 끄떡없어. 나도 스웨터 있고!",
        };
        [Tooltip("비우지 않으면 대화 마지막 줄로 붙이고, 그 줄을 넘기면 꾸미기 화면(옷장)을 연다.")]
        [SerializeField, TextArea] private string wardrobeOffer = "";
        [Tooltip("말 걸 때 돌아보는 속도(도/초)")]
        [SerializeField] private float turnSpeed = 360f;
        [Tooltip("대화가 끝나면 처음 보던 방향으로 돌아간다. 돌아다니는 NPC는 끈다(방향은 VillagerWander가 정한다).")]
        [SerializeField] private bool returnToHomeYaw = true;
        [SerializeField] private NpcDialogueView dialogue;
        [Header("목소리")]
        [Tooltip("켜면 아래 높이를 쓴다. 끄면 이름으로 정한 기본 높이(DefaultVoiceSemitones)")]
        [SerializeField] private bool overrideVoice;
        [Tooltip("대사 소리 높이(반음, -12~12). 0이 기본, 낮을수록 굵은 목소리")]
        [SerializeField, Range(-12f, 12f)] private float voiceSemitones;

        private NpcConversation conversation;
        private Transform listener;
        private float homeYaw;
        private bool talking;
        private int closedFrame = -1;
        private WeatherKind lastWeatherSaid = WeatherKind.Clear;
        private bool offeredWardrobe;
        private static WeatherDirector weather;
        private readonly Dictionary<object, Transform> remoteListeners = new();

        /// <summary>이 PC의 플레이어가 지금 이야기 중인 NPC(없으면 null).</summary>
        public static NpcTalker LocalTalking { get; private set; }

        /// <summary>LocalTalking이 바뀔 때.</summary>
        public static event System.Action LocalTalkingChanged;

        public string DisplayName => displayName;

        /// <summary>대사 소리 높이(반음).</summary>
        public float VoiceSemitones => overrideVoice ? voiceSemitones : DefaultVoiceSemitones(displayName);

        /// <summary>마을 사람 이름별 기본 목소리 높이(반음). 모르는 이름은 0. 씬을 다시 만들지 않아도 적용되게 코드에 둔다.</summary>
        public static float DefaultVoiceSemitones(string name) => name switch
        {
            "순덕 할머니" => -3f,
            "덕배 아저씨" => -5f,
            "뭉게" => -1f,
            "로즈" => 3f,
            "준" => 1f,
            "콩이" => 6f,
            _ => 0f,
        };

        /// <summary>목소리 높이를 직접 정한다(배치 도구·테스트용).</summary>
        public void SetVoice(float semitones)
        {
            overrideVoice = true;
            voiceSemitones = Mathf.Clamp(semitones, -12f, 12f);
        }
        public float Radius => radius;
        /// <summary>이 PC의 플레이어와 이야기 중.</summary>
        public bool IsTalking => talking;

        /// <summary>누구든(나 또는 같이 하는 다른 사람) 이야기 중.</summary>
        public bool IsBusy => talking || remoteListeners.Count > 0;

        /// <summary>모든 PC에서 같은 순서인 NPC 목록 안 번호(같이 하기에서 "어느 NPC"를 주고받을 때). 없으면 -1.</summary>
        public static int IndexOf(NpcTalker npc) => npc == null ? -1 : Ordered().IndexOf(npc);

        public static NpcTalker ByIndex(int index)
        {
            var list = Ordered();
            return index >= 0 && index < list.Count ? list[index] : null;
        }

        private static List<NpcTalker> Ordered()
        {
            var list = new List<NpcTalker>(active);
            list.RemoveAll(t => t == null);
            list.Sort((a, b) => string.CompareOrdinal(AmbientSync.StableKey(a.transform), AmbientSync.StableKey(b.transform)));
            return list;
        }

        /// <summary>같이 하는 다른 사람(key)이 이 NPC와 이야기를 시작(who) 또는 끝냄(who = null).</summary>
        public void SetRemoteListener(object key, Transform who)
        {
            if (key == null) return;
            if (who != null) remoteListeners[key] = who;
            else remoteListeners.Remove(key);
        }
        public string Prompt => $"{displayName}{Josa.WaGwa(displayName)} 이야기하기";

        /// <summary>마지막 줄 안내 문구("닫기" 또는 "옷장 열기").</summary>
        public string LastPageAction => string.IsNullOrEmpty(wardrobeOffer) ? "닫기" : "옷장 열기";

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

        /// <summary>날씨 대사·옷장 권유를 바꾼다(배치 도구용). null은 그대로 둔다.</summary>
        public void ConfigureExtras(string[] rain, string[] storm, string[] snow, string offer)
        {
            if (rain != null) rainLines = rain;
            if (storm != null) stormLines = storm;
            if (snow != null) snowLines = snow;
            if (offer != null) wardrobeOffer = offer;
        }

        /// <summary>
        /// 지금 날씨에 맞는 앞말. 맑음이거나, 이 날씨 이야기를 이미 했거나, 대사가 없으면 null.
        /// said는 마지막으로 이야기한 날씨(맑음이면 다음 궂은 날씨에 다시 말한다).
        /// </summary>
        public static string PickWeatherLine(WeatherKind now, ref WeatherKind said,
            string[] rain, string[] storm, string[] snow, System.Random rng)
        {
            if (now == WeatherKind.Clear)
            {
                said = WeatherKind.Clear;
                return null;
            }
            if (now == said) return null;
            var lines = now switch
            {
                WeatherKind.Snow => snow,
                WeatherKind.Storm => storm != null && storm.Length > 0 ? storm : rain,
                _ => rain,
            };
            if (lines == null || lines.Length == 0) return null;
            said = now;
            return lines[rng.Next(lines.Length)];
        }

        private static readonly System.Random weatherRng = new();

        private string WeatherLead()
        {
            if (weather == null) weather = FindAnyObjectByType<WeatherDirector>();
            if (weather == null || weather.State == null) return null;
            return PickWeatherLine(weather.State.Weather, ref lastWeatherSaid, rainLines, stormLines, snowLines, weatherRng);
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
            // 마지막 줄을 닫은 그 F로 다시 말을 걸지 않게 한다.
            if (talking || Time.frameCount == closedFrame) return false;
            if (dialogue == null) dialogue = FindAnyObjectByType<NpcDialogueView>();
            if (dialogue == null)
            {
                Debug.LogWarning($"[NpcTalker] 대화창(NpcDialogueView)이 씬에 없어 {displayName}이(가) 말을 못 합니다.", this);
                return false;
            }
            listener = who;
            talking = true;
            var saidBefore = lastWeatherSaid;
            string lead = WeatherLead();
            offeredWardrobe = !string.IsNullOrEmpty(wardrobeOffer);
            if (dialogue.Show(this, conversation, lead, wardrobeOffer))
            {
                SetLocalTalking(this);
                return true;
            }
            lastWeatherSaid = saidBefore; // 못 열었으면 날씨 이야기는 다음에
            talking = false;
            listener = null;
            return false;
        }

        /// <param name="finished">마지막 줄을 넘겨 닫혔는지(Esc·강제로 닫으면 false).</param>
        internal void OnDialogueClosed(bool finished = false)
        {
            talking = false;
            listener = null;
            closedFrame = Time.frameCount;
            if (LocalTalking == this) SetLocalTalking(null);
            if (finished && offeredWardrobe && isActiveAndEnabled) StartCoroutine(OpenWardrobeNextFrame());
            offeredWardrobe = false;
        }

        private static void SetLocalTalking(NpcTalker npc)
        {
            if (LocalTalking == npc) return;
            LocalTalking = npc;
            LocalTalkingChanged?.Invoke();
        }

        // 대화창이 UI 스택에서 빠진 다음 프레임에 연다(그 프레임엔 아직 입력이 막혀 있다).
        private IEnumerator OpenWardrobeNextFrame()
        {
            yield return null;
            var screen = FindAnyObjectByType<DressCustomizeScreen>();
            if (screen != null && !screen.IsOpen) screen.Open();
        }

        /// <summary>대화가 끝나면 처음 방향으로 돌아갈지. 끄면 대화 중에만 돌아본다.</summary>
        public bool ReturnToHomeYaw
        {
            get => returnToHomeYaw;
            set => returnToHomeYaw = value;
        }

        private void Update()
        {
            // 돌아다니는 NPC를 참가자 화면에서 볼 때 방향은 호스트가 정한다(VillagerWander가 따라간다). 내가 말 거는 중만 예외.
            bool followsHost = AmbientSync.IsFollower && TryGetComponent<VillagerWander>(out _);
            if (followsHost && !talking) return;

            var face = talking ? listener : NearestRemoteListener();
            if (face == null && !returnToHomeYaw) return;
            float want = homeYaw;
            if (face != null)
            {
                var d = face.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.01f) want = Quaternion.LookRotation(d).eulerAngles.y;
            }
            float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, want, turnSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private Transform NearestRemoteListener()
        {
            if (remoteListeners.Count == 0) return null;
            Transform best = null;
            float bestSq = float.PositiveInfinity;
            List<object> gone = null;
            foreach (var pair in remoteListeners)
            {
                if (pair.Value == null)
                {
                    (gone ??= new List<object>()).Add(pair.Key);
                    continue;
                }
                float sq = (pair.Value.position - transform.position).sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = pair.Value;
                }
            }
            if (gone != null) foreach (var k in gone) remoteListeners.Remove(k);
            return best;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            active.Clear();
            weather = null;
            LocalTalking = null;
            LocalTalkingChanged = null;
        }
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
