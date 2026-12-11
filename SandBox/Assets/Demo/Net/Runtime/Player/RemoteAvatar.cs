using System;
using System.Linq;
using System.Threading;
using AssetLoader;
using Audio;
using AvatarDress;
using AvatarDress.Demo;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Demo.Net
{
    /// <summary>
    /// 다른 사람의 모습. <see cref="NetPlayer"/>(받은 위치를 NetPlayer가 따라간다) 아래에 붙는 보여 주기 전용 오브젝트다.
    ///   모델: 내 씬 플레이어의 맨몸 모델 복제(<see cref="CoopScene.AvatarTemplate"/>)에 자기 로더로 옷을 입힌다. 없으면 색 캡슐.
    ///   옷: 받은 DressPreset JSON을 DressPresets.ApplyAsync로 입힌다. 바뀌면 이전 로딩을 취소하고 다시 입힌다. 비었으면 기본 구성.
    ///       처음 다 입을 때까지는 모델을 숨긴다(맨몸이 잠깐 보이지 않게). 너무 오래 걸리면 <see cref="RevealTimeout"/> 뒤에 그냥 보인다.
    ///   걷기: 받은 속도(0~1)를 부드럽게 따라 Animator "Speed"에 넣는다. Animator가 없으면 PlayerMover처럼 위아래로 흔든다.
    ///   발소리: 모델에 FootstepEvents가 있으면 이 오브젝트에 FootstepAudio를 붙여(설정은 내 플레이어 것을 베낀다) 걸음마다 여기서 소리를 낸다.
    ///   이름표: 머리 위에 <see cref="NameTagOverlay"/>로 단다.
    /// 이동·입력·충돌·카메라·문·저장 컴포넌트는 없다(CoopScene.StripGameplay).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RemoteAvatar : MonoBehaviour
    {
        private const string SpeedParameter = "Speed";
        private const float SpeedFollow = 4f;      // 받은 속도를 따라가는 빠르기(1/초)
        private const float BobHeight = 0.07f;
        private const float StepsPerSecond = 3.2f;
        private const float LeanAngle = 7f;

        /// <summary>처음 옷 입히기를 이만큼(초) 기다려도 안 끝나면 그냥 보인다.</summary>
        public const float RevealTimeout = 5f;

        private Func<float> speedSource;
        private Transform visual;
        private Vector3 visualRestPosition;
        private Quaternion visualRestRotation;
        private Animator animator;
        private int speedHash;
        private bool useAnimator;
        private float shownSpeed;
        private float stepPhase;

        private DressController dress;
        private AvatarAppearance appearance;
        private DressDemoSettings settings;
        private AddressablesAssetProvider provider;
        private CancellationTokenSource outfitCts;
        private string outfitJson;
        private bool outfitApplied;
        private bool hidden;
        private float hiddenSince;
        private Vector3 visualRestScale;

        private FootstepAudio footsteps;
        private NameTagOverlay.Tag nameTag;
        private Material fallbackMaterial;

        /// <summary>옷을 입힐 수 있는 모델인지(아니면 캡슐).</summary>
        public bool IsDressable => dress != null && provider != null;

        /// <summary>처음 옷을 다 입기 전이라 모델을 숨기고 있는지.</summary>
        public bool IsHidden => hidden;

        /// <summary>이름표 글자(테스트·진단용).</summary>
        public string NameTagText => nameTag?.Text;

        /// <summary>parent 아래에 다른 사람의 모습을 만든다. speed는 매 프레임 읽을 속도(0~1).</summary>
        public static RemoteAvatar Create(Transform parent, int slot, Func<float> speed)
        {
            var go = new GameObject($"RemoteAvatar ({PlayerSync.NameTagText(slot)})");
            go.transform.SetParent(parent, false);
            var avatar = go.AddComponent<RemoteAvatar>();
            avatar.speedSource = speed;
            avatar.Build(slot);
            return avatar;
        }

        private void Build(int slot)
        {
            var template = CoopScene.AvatarTemplate;
            if (template != null)
            {
                visual = Instantiate(template, transform, false).transform;
                visual.name = template.name;
                visual.gameObject.SetActive(true);
                SetupDress();
            }
            else
            {
                visual = CreateCapsule(slot);
            }

            visualRestPosition = visual.localPosition;
            visualRestRotation = visual.localRotation;
            visualRestScale = visual.localScale;
            ResolveAnimator();
            SetupFootsteps();
            nameTag = NameTagOverlay.Add(transform, PlayerSync.NameTagText(slot), PlayerSync.SlotColor(slot), MeasureHeight());
            if (IsDressable) Hide(); // 이름표 높이를 잰 뒤에 숨긴다
        }

        // 끄지 않고 크기만 0으로 줄인다(꺼 두면 옷 입히기·애니메이터가 멈춘다).
        private void Hide()
        {
            hidden = true;
            hiddenSince = Time.unscaledTime;
            visual.localScale = Vector3.zero;
        }

        private void Reveal()
        {
            if (!hidden || visual == null) return;
            hidden = false;
            visual.localScale = visualRestScale;
        }

        private void SetupDress()
        {
            settings = CoopScene.Outfit != null ? CoopScene.Outfit.Settings : null;
            dress = visual.GetComponentInChildren<DressController>(true);
            if (dress == null || settings == null || settings.Catalog == null) return; // 설정이 없으면 맨몸으로 둔다
            appearance = dress.GetComponent<AvatarAppearance>();
            provider = new AddressablesAssetProvider();
            dress.Initialize(provider, settings.SlotRules);
            // 옷은 만든 쪽(NetPlayer)이 곧바로 SetOutfit으로 넘긴다.
        }

        // 걷기 클립 이벤트(OnFootstep)를 받는 FootstepEvents가 모델에 있을 때만 붙인다. 소리 서비스는 CoopAudioRelay가 준다.
        private void SetupFootsteps()
        {
            var events = visual.GetComponentInChildren<FootstepEvents>(true);
            if (events == null) return;
            footsteps = gameObject.AddComponent<FootstepAudio>();
            if (CoopScene.Footsteps != null)
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(CoopScene.Footsteps), footsteps); // 이벤트·스위치·뱅크 이름을 맞춘다
            events.Sound = footsteps; // 복제본은 내 플레이어의 발소리를 가리키고 있다
            CoopAudioRelay.Connect(footsteps);
        }

        /// <summary>옷차림 JSON을 바꾼다. 같으면 무시. null/빈 값이면 기본 구성.</summary>
        public void SetOutfit(string json)
        {
            if (string.IsNullOrEmpty(json)) json = null;
            if (outfitApplied && json == outfitJson) return;
            outfitJson = json;
            if (IsDressable) ApplyOutfit();
        }

        private void ApplyOutfit()
        {
            outfitApplied = true;
            outfitCts?.Cancel(); // 입히던 이전 모습은 버린다
            outfitCts?.Dispose();
            outfitCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            ApplyOutfitAsync(outfitJson, outfitCts.Token).Forget();
        }

        private async UniTaskVoid ApplyOutfitAsync(string json, CancellationToken ct)
        {
            try
            {
                if (DressPreset.TryParse(json, out var preset))
                    await DressPresets.ApplyAsync(preset, settings.Catalog, dress, appearance, ct);
                else
                    await dress.EquipManyAsync(settings.DefaultLoadout.Where(i => i != null), ct);
            }
            catch (OperationCanceledException)
            {
                // 더 새 모습이 왔거나 사라졌다.
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
            }
            if (!ct.IsCancellationRequested) Reveal(); // 실패해도 입힐 수 있는 만큼 입었으면 보인다
        }

        private void Update()
        {
            provider?.Tick();
            if (hidden && Time.unscaledTime - hiddenSince > RevealTimeout) Reveal();
        }

        private void LateUpdate()
        {
            float target = speedSource != null ? speedSource() : 0f;
            shownSpeed = Mathf.MoveTowards(shownSpeed, target, SpeedFollow * Time.deltaTime);
            if (useAnimator) animator.SetFloat(speedHash, shownSpeed);
            else Bob(shownSpeed);
        }

        // PlayerMover의 걷기 연출과 같은 모양(한 걸음에 한 번 튀고, 속도만큼 앞으로 기운다).
        private void Bob(float speed01)
        {
            if (visual == null) return;
            stepPhase += StepsPerSecond * Mathf.PI * Time.deltaTime * Mathf.Max(speed01, 0.25f);
            if (stepPhase > Mathf.PI * 2f) stepPhase -= Mathf.PI * 2f;
            float bob = Mathf.Abs(Mathf.Sin(stepPhase)) * BobHeight * speed01;
            visual.localPosition = visualRestPosition + Vector3.up * bob;
            visual.localRotation = visualRestRotation * Quaternion.Euler(LeanAngle * speed01, 0f, 0f);
        }

        private void ResolveAnimator()
        {
            useAnimator = false;
            animator = visual.GetComponentInChildren<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null) return;
            animator.applyRootMotion = false; // 위치는 네트워크가 옮긴다
            speedHash = Animator.StringToHash(SpeedParameter);
            foreach (var p in animator.parameters)
            {
                if (p.nameHash == speedHash && p.type == AnimatorControllerParameterType.Float)
                {
                    useAnimator = true;
                    return;
                }
            }
        }

        private Transform CreateCapsule(int slot)
        {
            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "Visual (Capsule)";
            DestroyImmediate(capsule.GetComponent<Collider>()); // 다른 사람과는 부딪히지 않는다(내 PC의 충돌은 내 플레이어만)
            capsule.transform.SetParent(transform, false);
            capsule.transform.localPosition = new Vector3(0f, 1f, 0f);

            var renderer = capsule.GetComponent<Renderer>();
            var source = CoopScene.Mover != null ? CoopScene.Mover.GetComponentInChildren<Renderer>() : null;
            var shared = source != null && source.sharedMaterial != null ? source.sharedMaterial : renderer.sharedMaterial;
            if (shared != null)
            {
                fallbackMaterial = new Material(shared) { name = "RemoteAvatar (Capsule)" };
                var color = PlayerSync.SlotColor(slot);
                if (fallbackMaterial.HasProperty("_BaseColor")) fallbackMaterial.SetColor("_BaseColor", color);
                if (fallbackMaterial.HasProperty("_Color")) fallbackMaterial.SetColor("_Color", color);
                renderer.sharedMaterial = fallbackMaterial;
            }
            return capsule.transform;
        }

        // 이름표 높이: 모델 렌더러 위끝 + 여유. 렌더러가 없으면 기본값.
        private float MeasureHeight()
        {
            const float fallback = 2.1f;
            var renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return fallback;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            float height = bounds.max.y - transform.position.y;
            return height > 0.3f && height < 5f ? height + 0.35f : fallback;
        }

        private void OnDestroy()
        {
            NameTagOverlay.Remove(nameTag);
            nameTag = null;
            outfitCts?.Cancel();
            outfitCts?.Dispose();
            outfitCts = null;
            // 옷 조각 핸들은 DressController.OnDestroy가 놓는다. 로더는 해제 뒤 들어온 요청을 무시한다(PlayerOutfit과 같은 정리 순서).
            provider?.Dispose();
            provider = null;
            if (fallbackMaterial != null) Destroy(fallbackMaterial);
        }
    }
}
