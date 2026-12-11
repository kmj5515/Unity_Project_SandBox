using System.Collections.Generic;
using System.Linq;
using AvatarDress;
using AvatarDress.Demo;
using Demo.Pasture;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Demo.Editor
{
    /// <summary>
    /// 마을 사람들(사람 모습 NPC)을 세운다. 한 명 = 이름·자리·방향·크기·옷차림·대사(·돌아다닐 구역).
    /// 모두 플레이어와 같은 꼬마 캐릭터 모델이고, 옷은 플레이할 때 입는다(<see cref="NpcOutfit"/>).
    /// 대기 동작은 플레이어 걷기 컨트롤러(Speed 0 = 서 있기), 말 걸기는 뭉게와 같은 <see cref="NpcTalker"/>.
    /// 문 바로 앞에 서면 E가 문에 먼저 가므로(문 반경 약 2.2m), 문 옆 자리는 문에서 3m 넘게 떨어뜨린다.
    /// 다시 실행하면 지우고 새로 만든다(예전 '순덕 할머니' 단독 루트도 지운다). 씬은 저장하지 않는다.
    /// </summary>
    internal static class VillageVillagers
    {
        internal const string RootName = "[NPC] 마을 사람들";
        private static readonly string[] OldRootNames = { "[NPC] 순덕 할머니" };
        private const float WalkSpeedFactor = 1f; // 걷기 빠르기 = 걷기 클립 빠르기 × 크기 × 이 값

        /// <summary>자리 정하기: 집 현관문 기준(문 밖에서 집을 볼 때 오른쪽 +side, 문 앞쪽 +out) 또는 고정 좌표.</summary>
        private sealed class Spot
        {
            public string House;   // 이름 앞부분(예: village.house_1). null이면 Fixed
            public float Side;
            public float Out;
            public Vector3 Fixed;
            public float Yaw;      // 바라보는 방향(도, 월드)
        }

        private sealed class Villager
        {
            public string Name;
            public Spot Spot;
            public float Scale = 0.9f;
            public (string id, string[] colors)[] Outfit;
            public string[] Greeting;
            public string[] Chatter;
            public Vector2 WanderHalf; // 0이면 제자리
            public string[] Rain;      // 비 올 때 먼저 하는 말(폭풍이 비면 이것)
            public string[] Storm;
            public string[] Snow;
            public string WardrobeOffer; // 비우지 않으면 마지막 줄로 붙이고 넘기면 옷장을 연다
        }

        private static (string, string[]) I(string id, params string[] colors) => (id, colors);

        private static readonly Villager[] Villagers =
        {
            new()
            {
                Name = "순덕 할머니",
                Spot = new Spot { House = "village.house_1", Side = 3f, Out = 1.3f, Yaw = 155f },
                Scale = 0.9f,
                Outfit = new[]
                {
                    I("chibi.hair.hairstyle_1", "#EDEDED"), // 흰 쪽머리
                    I("chibi.eyes.default"), I("chibi.eyebrows.default"), I("chibi.mouth.default"),
                    I("chibi.glasses.round"),
                    I("chibi.top.tshirt", "#B9A3DC", "#FFFFFF"), // 연보라
                    I("chibi.bottom.skirt"),                       // 기본 남색
                    I("chibi.socks.socks"), I("chibi.shoes.shoes"),
                },
                Greeting = new[]
                {
                    "아이고, 우리 강아지 왔구나! 나는 이 집 사는 순덕이 할미란다.",
                    "먼 길 오느라 고생했지? 천천히 쉬었다 가렴. 할미는 늘 여기 있으니까.",
                },
                Chatter = new[]
                {
                    "밥은 잘 챙겨 먹고 다니니? 배고프면 언제든 들르렴.",
                    "목장 뭉게 녀석, 털 깎을 때마다 할미한테 스웨터 떠 달라고 조른단다.",
                    "오늘 옷이 참 곱구나. 누가 골라 줬니?",
                    "할미 젊었을 적엔 저 큰길이 전부 흙길이었단다.",
                    "비 오기 전날엔 무릎이 쑤셔서 금방 안단다. 호호.",
                    "바람이 차다. 감기 들지 않게 따뜻하게 입고 다니렴.",
                    "양들이 울타리 밖으로 나오면 뭉게한테 꼭 알려 주렴.",
                },
                Rain = new[]
                {
                    "아이고, 비 오는데 우산은 챙겼니? 감기 들라, 얼른 처마 밑으로 오렴.",
                    "거봐라, 할미 무릎이 어제부터 쑤시더라니. 비 맞지 말고 다니렴.",
                },
                Storm = new[] { "어이쿠, 천둥 치는 것 좀 봐라. 이런 날은 집에 꼭 붙어 있어야 한다." },
                Snow = new[]
                {
                    "눈이 소복이 오는구나. 손 시리지? 할미가 호호 불어 줄까.",
                    "눈길 미끄러우니 천천히 다니렴. 넘어지면 할미 마음이 아프단다.",
                },
            },
            new()
            {
                Name = "덕배 아저씨",
                // house_3 현관(서쪽 날개, 남향) 앞 왼쪽. 동쪽은 본채 벽이라 서쪽(등불 쪽)으로 비켜 선다.
                Spot = new Spot { House = "village.house_3", Side = -2.4f, Out = 2.3f, Yaw = 150f },
                Scale = 0.95f,
                Outfit = new[]
                {
                    I("chibi.hair.hairstyle_2", "#3B2A1E"),
                    I("chibi.eyes.default"), I("chibi.eyebrows.default"), I("chibi.mouth.default"),
                    I("chibi.hat.cap", "#D94141", "#F4F4F4"),
                    I("chibi.top.tshirt", "#5BB55B", "#F4F4F4"),   // 초록
                    I("chibi.bottom.shorts", "#6B4A2E", "#4A3424"), // 흙색
                    I("chibi.socks.socks"), I("chibi.shoes.shoes"),
                },
                Greeting = new[]
                {
                    "어이, 처음 보는 얼굴이구먼! 나는 이 마을 농사꾼 덕배여.",
                    "밭일하다 잠깐 쉬는 참이었지. 반가워, 반가워!",
                },
                Chatter = new[]
                {
                    "올해는 비가 알맞게 와서 감자가 아주 실하게 컸어.",
                    "해 뜨면 일어나고 해 지면 쉬는 게 농사꾼 사는 법이여.",
                    "비 오는 날엔 밭에 못 나가니께 집에서 낮잠이나 자는 거지, 허허.",
                    "목장 양들 털 깎는 날엔 나도 가서 거들어. 뭉게 혼자선 어림없거든.",
                    "순덕 할머니네 김치는 마을에서 최고여. 꼭 한번 얻어먹어 봐.",
                    "눈 오는 겨울엔 밭도 쉬어야 내년에 또 잘 자라는 법이여.",
                    "배고프면 말해. 갓 캔 고구마 구워 줄게!",
                },
                Rain = new[]
                {
                    "단비가 오는구먼! 밭이 아주 좋아하겄어.",
                    "비 오는 날엔 밭일 쉬는 날이여. 허허, 오늘은 나도 놀아야겄다.",
                },
                Storm = new[] { "이크, 바람 한번 사납네! 비닐하우스 날아갈까 걱정이여." },
                Snow = new[] { "눈 덮인 밭은 쉬는 중이여. 이불 덮고 내년 봄을 기다리는 거지." },
            },
            new()
            {
                Name = "로즈",
                // house_2 현관 옆(등불 반대쪽), 큰길(서쪽)을 보고 선다.
                Spot = new Spot { House = "village.house_2", Side = 3f, Out = 1.6f, Yaw = 210f },
                Scale = 0.9f,
                Outfit = new[]
                {
                    I("chibi.hair.hairstyle_2", "#D9735B"),
                    I("chibi.eyes.default"), I("chibi.eyebrows.default"), I("chibi.mouth.default"),
                    I("chibi.hat.beret", "#D94141"),
                    I("chibi.top.hoodie", "#EFA3C8", "#FFFFFF", "#D94141"), // 분홍
                    I("chibi.bottom.skirt", "#2A2A2E", "#FFFFFF"),
                    I("chibi.socks.socks"), I("chibi.shoes.shoes", "#D94141"),
                },
                Greeting = new[]
                {
                    "어머, 어서 와요! 나는 옷 만드는 로즈예요.",
                    "옷은 그날 기분을 바꿔 주는 마법이죠. 오늘은 어떤 기분이에요?",
                },
                Chatter = new[]
                {
                    "C 키나 오른쪽 아래 버튼을 누르면 언제든 옷을 갈아입을 수 있어요.",
                    "모자 하나만 바꿔도 분위기가 확 달라져요. 베레모는 내 최애고요.",
                    "색을 고를 땐 두 가지는 맞추고, 하나만 살짝 튀게 해 봐요.",
                    "주사위 버튼을 누르면 아무렇게나 골라 줘요. 의외로 잘 어울릴 때가 많다니까요.",
                    "마음에 드는 차림은 저장해 두세요. 다음에 바로 꺼내 입을 수 있어요.",
                    "콩이 고양이 귀 머리띠, 그거 내가 만들어 준 거예요. 귀엽죠?",
                    "비 오는 날엔 일부러 밝은 옷을 입어요. 기분까지 젖으면 안 되니까요.",
                },
                Rain = new[]
                {
                    "비 오는 날엔 노란 옷 어때요? 우중충한 날일수록 밝게!",
                    "어머, 옷 젖었어요? 마침 잘 왔어요. 새 옷으로 갈아입으면 되죠!",
                },
                Storm = new[] { "이런 날씨엔 멋보다 따뜻한 게 먼저예요. 후드 모자 꼭 써요!" },
                Snow = new[] { "눈 오는 날엔 빨간 색이 제일 예뻐 보여요. 하얀 배경이잖아요." },
                WardrobeOffer = "옷 한번 골라 볼래요? 내가 옆에서 봐 줄게요!",
            },
            new()
            {
                Name = "준",
                // 사거리 북서쪽 벤치(25, 31.5) 동쪽 끝, 큰길을 보고 선다.
                Spot = new Spot { Fixed = new Vector3(26.7f, 0f, 31.2f), Yaw = 180f },
                Scale = 0.95f,
                Outfit = new[]
                {
                    I("chibi.hair.hairstyle_2", "#2A2A2E"),
                    I("chibi.eyes.default"), I("chibi.eyebrows.default"), I("chibi.mouth.default"),
                    I("chibi.accessory.headphone", "#5AA9E6", "#2A2A2E", "#F4F4F4"),
                    I("chibi.top.tshirt", "#2B3F7A", "#F4F4F4"), // 남색
                    I("chibi.bottom.shorts", "#8C8C8C", "#5A5A5A"),
                    I("chibi.socks.socks"), I("chibi.shoes.shoes"),
                },
                Greeting = new[]
                {
                    "어, 안녕… 음악 듣고 있었어.",
                    "이 벤치가 마을 소리 듣기엔 제일 좋은 자리야. 잠깐 쉬었다 가.",
                },
                Chatter = new[]
                {
                    "가만히 있어 봐. 바람 소리, 양 울음소리… 이 마을은 그 자체가 노래야.",
                    "비 오는 날엔 빗소리가 제일 좋아. 헤드폰을 벗고 듣게 되더라.",
                    "발소리도 길마다 달라. 돌길이랑 풀밭은 소리가 완전 다르거든.",
                    "요즘 곡 하나 만드는 중인데, 제목은 '양 세기'야. 들으면 졸릴걸.",
                    "콩이가 또 뛰어다니네. 걔 발소리는 박자가 딱딱 맞아.",
                    "Esc를 누르면 소리 크기도 바꿀 수 있어. 내 추천은 음악 조금 크게.",
                    "급할 거 없어. 천천히 걸어 다녀야 마을이 잘 들려.",
                },
                Rain = new[]
                {
                    "들려? 빗소리. 지붕마다 소리가 달라. 오늘은 헤드폰 벗었어.",
                    "비 오는 날 벤치는 좀 축축하지만… 이 소리 때문에 못 일어나겠어.",
                },
                Storm = new[] { "천둥 소리, 저음이 장난 아니야. 녹음해 두고 싶다." },
                Snow = new[] { "눈 오는 날은 조용해. 소리가 눈에 다 먹히거든. 이것도 좋아." },
            },
            new()
            {
                Name = "콩이",
                // 사거리 가로길 위를 돌아다닌다(가운데 31.5, 27.5 / 가로 18m, 세로 3m).
                Spot = new Spot { Fixed = new Vector3(31.5f, 0f, 27.5f), Yaw = 90f },
                Scale = 0.75f,
                Outfit = new[]
                {
                    I("chibi.hair.hairstyle_1", "#6B4A2E"),
                    I("chibi.eyes.default"), I("chibi.eyebrows.default"), I("chibi.mouth.default"),
                    I("chibi.hat.catears", "#3A3A3A", "#F4A3C0"),
                    I("chibi.top.hoodie", "#F2D24B", "#FFFFFF", "#E0A030"), // 노랑
                    I("chibi.bottom.shorts", "#5AA9E6", "#3B7FB8"),
                    I("chibi.socks.socks"), I("chibi.shoes.shoes"),
                },
                Greeting = new[]
                {
                    "잡았다! 아니, 안 잡았다… 헤헤. 나는 콩이야!",
                    "나 이 마을에서 제일 빨라. 같이 뛸래?",
                },
                Chatter = new[]
                {
                    "있잖아, 뭉게 아저씨는 사실 양이다? 비밀이야!",
                    "순덕 할머니가 사탕 주셨는데 벌써 다 먹었어.",
                    "덕배 아저씨네 밭에 두더지가 산대! 나 오늘 꼭 찾을 거야.",
                    "로즈 언니가 고양이 귀 만들어 줬어. 야옹!",
                    "비 오는 날엔 웅덩이 밟는 게 제일 재밌어!",
                    "준 오빠 헤드폰 몰래 써 봤는데 아무 소리도 안 났어. 이상해.",
                    "술래잡기 하자! …아, 지금은 바쁘구나. 다음에!",
                },
                Rain = new[]
                {
                    "비다 비! 웅덩이 첨벙첨벙 하러 가자!",
                    "엄마가 비 오면 들어오랬는데… 조금만 더 놀래!",
                },
                Storm = new[] { "천둥 무서워… 아, 아니야! 안 무서워! 하나도!" },
                Snow = new[]
                {
                    "눈이다! 눈사람 만들자, 눈사람! 코는 당근으로!",
                    "혀 내밀면 눈 받아먹을 수 있어. 해 봐, 해 봐!",
                },
                WanderHalf = new Vector2(9f, 1.5f),
            },
        };

        [MenuItem("Tools/Demo/마을 사람들 배치", priority = 16)]
        private static void PlaceMenu()
        {
            const string title = "마을 사람들 배치";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagePlayerSetup.AvatarPrefabPath) == null
                || AssetDatabase.LoadAssetAtPath<DressDemoSettings>(VillagePlayerSetup.DressSettingsPath) == null)
            {
                EditorUtility.DisplayDialog(title, "꼬마 캐릭터 모델이나 옷 설정이 없습니다.\n"
                    + VillagePlayerSetup.AvatarPrefabPath + "\n" + VillagePlayerSetup.DressSettingsPath
                    + "\n\n메뉴 Tools/AvatarDress/Chibi 콘텐츠 생성 을 먼저 실행하세요.", "확인");
                return;
            }
            if (!VillageDemoMenu.TryOpenDemoScene(title, out var scene)) return;

            int group = VillageUndo.Begin(title);
            var root = Build(scene, out string summary);
            VillageUndo.End(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            Debug.Log($"[VillageDemo] 마을 사람들 배치 완료(저장 안 함)\n{summary}");
        }

        internal static GameObject Build(Scene scene, out string summary)
        {
            foreach (var old in scene.GetRootGameObjects().Where(r => r.name == RootName || OldRootNames.Contains(r.name)))
                Undo.DestroyObjectImmediate(old);

            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, VillageUndo.Name);

            var settings = AssetDatabase.LoadAssetAtPath<DressDemoSettings>(VillagePlayerSetup.DressSettingsPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VillagePlayerSetup.AvatarPrefabPath);
            var locomotion = VillagePlayerSetup.EnsureLocomotionController();
            // 대화창은 목장 것을 같이 쓴다. 없으면 여기 만든다.
            var dialogue = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<NpcDialogueView>(true)).FirstOrDefault()
                           ?? VillagePasture.BuildDialogue(root.transform, scene);

            var lines = new List<string>();
            int index = 0;
            foreach (var v in Villagers)
            {
                index++;
                var (position, yaw, where) = Resolve(scene, v.Spot);
                var go = BuildOne(root.transform, v, prefab, locomotion, settings, dialogue, position, yaw, index, out float height);
                lines.Add($"  {v.Name}: {where}, 위치 {go.transform.position}, 키 {height:F2}m{(v.WanderHalf != Vector2.zero ? ", 돌아다님" : "")}");
            }
            summary = string.Join("\n", lines);
            return root;
        }

        private static GameObject BuildOne(Transform parent, Villager v, GameObject prefab, RuntimeAnimatorController locomotion,
            DressDemoSettings settings, NpcDialogueView dialogue, Vector3 position, float yaw, int index, out float height)
        {
            var go = new GameObject("NPC " + v.Name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, go.transform);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one * v.Scale;
            var animator = visual.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                if (locomotion != null) animator.runtimeAnimatorController = locomotion;
                animator.applyRootMotion = false;
                // 걷기 클립의 OnFootstep 이벤트 받는 곳. 없으면 걸을 때마다 오류가 찍힌다(소리는 안 낸다).
                if (animator.GetComponent<FootstepEvents>() == null) animator.gameObject.AddComponent<FootstepEvents>();
            }

            // 플레이어가 뚫고 지나가지 않게(맨몸 기준 키).
            height = VillagePlayerSetup.MeasureHeight(visual.transform, 1.1f);
            var col = go.AddComponent<CapsuleCollider>();
            col.height = height;
            col.radius = Mathf.Clamp(height * 0.2f, 0.2f, 0.4f);
            col.center = new Vector3(0f, height * 0.5f, 0f);

            go.AddComponent<NpcOutfit>().Configure(settings, visual.GetComponentInChildren<DressController>(), OutfitJson(v.Outfit));
            var talker = go.AddComponent<NpcTalker>();
            talker.Configure(v.Name, dialogue, v.Greeting, v.Chatter);
            talker.ConfigureExtras(v.Rain ?? new string[0], v.Storm ?? new string[0], v.Snow ?? new string[0], v.WardrobeOffer ?? "");

            if (v.WanderHalf != Vector2.zero)
            {
                talker.ReturnToHomeYaw = false;
                var center = position;
                go.AddComponent<VillagerWander>().Configure(center, v.WanderHalf,
                    VillagerWalk.NaturalWalkSpeed(v.Scale) * WalkSpeedFactor, v.Scale, animator, 0);
            }
            return go;
        }

        /// <summary>집 현관문 기준 자리(문 밖에서 집을 볼 때 오른쪽 +Side, 문 앞쪽 +Out). 문을 못 찾으면 집 앞, 집도 없으면 원점.</summary>
        private static (Vector3 position, float yaw, string where) Resolve(Scene scene, Spot spot)
        {
            if (spot.House == null)
            {
                var p = spot.Fixed;
                p.y = GroundY(p);
                return (p, spot.Yaw, "고정 자리");
            }

            var house = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name.StartsWith(spot.House));
            var door = house == null
                ? null
                : scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DoorPortal>(true))
                    .Where(d => d.name == "Door_Outside")
                    .Where(d => (d.transform.position - house.position).sqrMagnitude < 15f * 15f)
                    .OrderBy(d => (d.transform.position - house.position).sqrMagnitude)
                    .FirstOrDefault();
            if (door == null)
            {
                var fallback = house != null ? house.position : Vector3.zero;
                Debug.LogWarning($"[VillageDemo] {spot.House}의 현관문을 못 찾아 집 위치에 세웁니다. 자리를 손봐 주세요.");
                fallback.y = GroundY(fallback);
                return (fallback, spot.Yaw, $"{spot.House} 문 못 찾음");
            }

            var t = door.transform;
            var forward = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
            var right = Vector3.Cross(forward, Vector3.up); // 문 밖에서 집을 볼 때 오른쪽
            var position = t.position + right * spot.Side + forward * spot.Out;
            position.y = GroundY(position);
            return (position, spot.Yaw, $"{house.name.Split('#')[0]} 현관 옆");
        }

        private static string OutfitJson((string id, string[] colors)[] items)
        {
            var preset = new DressPreset();
            foreach (var (id, colors) in items)
                preset.items.Add(new DressPreset.Item { itemId = id, colors = colors.ToList() });
            return preset.ToJson(true);
        }

        private static float GroundY(Vector3 p)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, 50f, p.z), Vector3.down, 100f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<NpcTalker>() != null) continue;
                if (h.point.y < 5f && h.point.y > best) best = h.point.y;
            }
            return float.IsNegativeInfinity(best) ? 0f : best;
        }
    }
}
