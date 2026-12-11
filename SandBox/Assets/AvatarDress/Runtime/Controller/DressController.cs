using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AssetLoader;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 장착 상태의 단일 소유자.
    ///
    /// 설계:
    ///  - 아바타가 인스턴스화된 뒤에만 존재하므로 "아바타 로딩 대기" 상태를 두지 않는다.
    ///  - 슬롯별 대기 요청을 1개만 유지. 새 요청이 같은/충돌 슬롯의 대기 요청을 취소한다(해제 목록을 따로 들고 다니지 않는다).
    ///  - 새 아이템이 로드될 때까지 기존 아이템은 보인다. 적용은 한 프레임 안에서 원자적으로 일어난다.
    ///  - 기본 파트 표시 / HideMask / SlotInteraction 은 매 변경 후 전체 상태로부터 재계산한다.
    /// </summary>
    [RequireComponent(typeof(AvatarRig))]
    public sealed class DressController : MonoBehaviour, IDressState
    {
        private AvatarRig rig;
        private IAssetProvider provider;
        private SlotRuleSet rules;
        private SkeletonBinder binder;
        private CancellationTokenSource lifetimeCts;

        private readonly Dictionary<SlotDefinition, EquippedItem> equipped = new();
        private readonly Dictionary<SlotDefinition, PendingRequest> pending = new();

        /// <summary>슬롯 내용이 바뀌면 호출. item == null 이면 해제.</summary>
        public event Action<SlotDefinition, EquippedItem> SlotChanged;

        public bool IsInitialized => provider != null;
        public AvatarRig Rig => rig;
        public SkeletonBinder Binder => binder;
        public IReadOnlyCollection<SlotDefinition> OccupiedSlots => equipped.Keys;
        public int PendingCount => pending.Count;

        public void Initialize(IAssetProvider assetProvider, SlotRuleSet slotRules)
        {
            if (IsInitialized) throw new InvalidOperationException("DressController already initialized.");

            provider = assetProvider ?? throw new ArgumentNullException(nameof(assetProvider));
            rules = slotRules;
            rig = GetComponent<AvatarRig>();
            binder = new SkeletonBinder(rig.SkeletonRoot, GetComponent<IAddedBoneHook>());
            lifetimeCts = new CancellationTokenSource();
        }

        public bool TryGetEquipped(SlotDefinition slot, out EquippedItem item) => equipped.TryGetValue(slot, out item);

        /// <summary>
        /// 아이템을 로드해 장착한다.
        ///  - 같은 아이템이 이미 장착되어 있고 대기 요청이 없으면 AlreadyEquipped.
        ///  - 동기 구간에서 충돌 슬롯의 대기 요청을 Superseded 로 취소하고, 이 요청을 등록한 뒤 로드를 시작한다
        ///    (LoadAsync 는 첫 await 전에 호출된다 — 테스트가 이 순서에 의존).
        ///  - 로드 취소는 사유에 따라 Superseded / Cancelled, 그 밖의 예외는 LoadFailed.
        ///  - 로드가 끝났을 때 더 새 요청이 슬롯을 차지했으면 핸들을 놓고 Superseded.
        ///  - 적용은 await 없이 한 번에: 밀려나는 슬롯 해제 → 인스턴스화·본 연결 → 파생 상태 재계산 → OnEquipped·SlotChanged.
        /// </summary>
        public UniTask<EquipResult> EquipAsync(DressItemDefinition item, CancellationToken ct = default)
        {
            ThrowIfNotInitialized();
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (item.Slot == null) throw new ArgumentException($"Item '{item.name}' has no slot.", nameof(item));
            if (ct.IsCancellationRequested) return UniTask.FromResult(EquipResult.Cancelled);

            var slot = item.Slot;

            // 1. 가장 최근 요청이 이긴다: 같은/충돌 슬롯의 대기 요청을 밀어낸다.
            SupersedeConflicting(slot);

            // 0. 이미 장착된 아이템을 다시 고르면 대기 요청만 정리하고 끝.
            if (equipped.TryGetValue(slot, out var current) && current.Definition == item)
                return UniTask.FromResult(EquipResult.AlreadyEquipped);

            // 2. 등록 후 로드 시작(첫 await 이전).
            var request = new PendingRequest
            {
                Item = item,
                Cts = CancellationTokenSource.CreateLinkedTokenSource(lifetimeCts.Token, ct),
            };
            pending[slot] = request;

            UniTask<IAssetHandle<GameObject>> load;
            try
            {
                load = provider.LoadAsync<GameObject>(item.AssetKey, item.LoadPriority, request.Cts.Token);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Finish(request, slot);
                return UniTask.FromResult(EquipResult.LoadFailed);
            }
            return CompleteEquipAsync(request, slot, load);
        }

        private async UniTask<EquipResult> CompleteEquipAsync(
            PendingRequest request, SlotDefinition slot, UniTask<IAssetHandle<GameObject>> load)
        {
            IAssetHandle<GameObject> handle;
            try
            {
                handle = await load;
            }
            catch (OperationCanceledException)
            {
                Finish(request, slot);
                return CancelledResult(request);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Finish(request, slot);
                return EquipResult.LoadFailed;
            }

            // 4. 로드가 끝난 사이에 밀려났거나 취소되었으면 결과를 버린다.
            if (request.Cts.IsCancellationRequested || !pending.TryGetValue(slot, out var owner) || owner != request)
            {
                handle.Dispose();
                Finish(request, slot);
                return CancelledResult(request);
            }

            Finish(request, slot);
            return ApplyLoaded(request.Item, handle);
        }

        /// <summary>5. 원자적 적용. 이 안에서는 await 하지 않는다.</summary>
        private EquipResult ApplyLoaded(DressItemDefinition item, IAssetHandle<GameObject> handle)
        {
            var slot = item.Slot;
            var prefab = handle.Asset;
            if (prefab == null)
            {
                handle.Dispose();
                return EquipResult.LoadFailed;
            }

            // 검증을 먼저 해서 실패 시 기존 상태를 건드리지 않는다.
            var instance = Instantiate(prefab, transform, false);
            instance.name = prefab.name;
            if (!instance.TryGetComponent<DressPiece>(out var piece))
            {
                Debug.LogError($"[DressController] '{prefab.name}' 에 DressPiece 가 없습니다.", prefab);
                SkeletonBinder.DestroySafe(instance);
                handle.Dispose();
                return EquipResult.LoadFailed;
            }

            // 부착 본도 상태를 바꾸기 전에 모두 찾아 둔다. 하나라도 없으면 실패.
            var attachTargets = new List<(DressAttachment Attachment, Transform Bone)>();
            foreach (var attachment in piece.Attachments)
            {
                if (attachment == null) continue;
                var bone = string.IsNullOrEmpty(attachment.BoneName) ? null : binder.FindBone(attachment.BoneName);
                if (bone == null)
                {
                    Debug.LogError($"[DressController] '{prefab.name}' 의 '{attachment.name}' 을 붙일 본 '{attachment.BoneName}' 이 아바타에 없습니다.", prefab);
                    SkeletonBinder.DestroySafe(instance);
                    handle.Dispose();
                    return EquipResult.LoadFailed;
                }
                attachTargets.Add((attachment, bone));
            }

            foreach (var displaced in SlotRuleResolver.GetDisplaced(rules, slot, equipped.Keys.ToList()))
                RemoveEquipped(displaced);

            var entry = new EquippedItem(item, piece, handle);
            instance.GetComponentsInChildren(true, entry.renderers);
            ApplyColors(entry);
            foreach (var r in piece.Renderers)
            {
                if (r != null) entry.BindTokens.Add(binder.Bind(r));
            }
            // 로컬 값을 유지한 채 옮긴다 → 프리팹에 적힌 Transform 이 곧 본 기준 위치.
            foreach (var (attachment, bone) in attachTargets)
            {
                attachment.transform.SetParent(bone, false);
                entry.attached.Add(attachment.gameObject);
            }
            equipped[slot] = entry;

            RefreshDerivedState();
            NotifyExtensions(entry, equippedNow: true);
            SlotChanged?.Invoke(slot, entry);
            return EquipResult.Applied;
        }

        /// <summary>
        /// 장착 중인 아이템의 색 채널을 바꾼다. 아이템을 바꾸면 새 아이템의 기본색으로 돌아간다.
        /// 반환: 슬롯이 비었거나 채널이 범위 밖이면 false.
        /// </summary>
        public bool SetColor(SlotDefinition slot, int channel, Color color)
        {
            if (slot == null || !equipped.TryGetValue(slot, out var item)) return false;
            if (channel < 0 || channel >= item.colors.Length) return false;
            item.colors[channel] = color;
            ApplyColors(item);
            return true;
        }

        public bool TryGetColor(SlotDefinition slot, int channel, out Color color)
        {
            color = default;
            if (slot == null || !equipped.TryGetValue(slot, out var item)) return false;
            if (channel < 0 || channel >= item.colors.Length) return false;
            color = item.colors[channel];
            return true;
        }

        /// <summary>
        /// 장착 중인 아이템의 메인 색 영역에 무늬를 넣는다. pattern 이 null 이면 무늬를 지운다.
        /// 아이템을 바꾸면 무늬도 사라진다. 반환: 슬롯이 비었거나 무늬를 못 쓰는 아이템에 무늬를 넣으려 하면 false.
        /// </summary>
        public bool SetPattern(SlotDefinition slot, DressPattern pattern, Color color)
        {
            if (slot == null || !equipped.TryGetValue(slot, out var item)) return false;
            if (pattern != null && !item.Definition.SupportsPattern) return false;
            item.pattern = pattern;
            item.patternColor = color;
            ApplyColors(item);
            return true;
        }

        public bool TryGetPattern(SlotDefinition slot, out DressPattern pattern, out Color color)
        {
            pattern = null;
            color = DressPatterns.DefaultColor;
            if (slot == null || !equipped.TryGetValue(slot, out var item)) return false;
            pattern = item.pattern;
            color = item.patternColor;
            return true;
        }

        private MaterialPropertyBlock colorBlock;

        /// <summary>색 채널이 없는 아이템은 건드리지 않는다(PropertyBlock 을 쓰면 SRP Batcher 에서 빠진다).</summary>
        private void ApplyColors(EquippedItem item)
        {
            if (item.colors.Length == 0) return;
            colorBlock ??= new MaterialPropertyBlock();
            bool patterned = item.Definition.SupportsPattern;
            foreach (var r in item.renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(colorBlock);
                for (int i = 0; i < item.colors.Length; i++) colorBlock.SetColor(DressColors.PropertyId(i), item.colors[i]);
                if (patterned)
                {
                    colorBlock.SetVector(DressPatterns.PatternId, item.pattern != null ? item.pattern.ShaderValue : Vector4.zero);
                    colorBlock.SetColor(DressPatterns.ColorId, item.patternColor);
                }
                r.SetPropertyBlock(colorBlock);
            }
        }

        private void SupersedeConflicting(SlotDefinition incoming)
        {
            List<SlotDefinition> victims = null;
            foreach (var slot in pending.Keys)
            {
                if (SlotRuleResolver.Conflicts(rules, incoming, slot)) (victims ??= new()).Add(slot);
            }
            if (victims == null) return;
            foreach (var slot in victims)
            {
                var request = pending[slot];
                pending.Remove(slot); // 취소 콜백이 동기로 돌아도 상태가 일관되도록 먼저 제거
                request.Cancel(CancelReason.Superseded);
            }
        }

        private void Finish(PendingRequest request, SlotDefinition slot)
        {
            if (pending.TryGetValue(slot, out var owner) && owner == request) pending.Remove(slot);
            // 취소 콜백 안에서 자기 CTS 를 Dispose 하지 않도록, 취소되지 않은 경우에만 즉시 정리한다.
            // (취소된 linked CTS 는 lifetimeCts 가 Dispose 될 때 함께 해제된다)
            if (!request.Cts.IsCancellationRequested) request.Cts.Dispose();
        }

        private static EquipResult CancelledResult(PendingRequest request)
            => request.Reason == CancelReason.Superseded ? EquipResult.Superseded : EquipResult.Cancelled;

        private bool RemoveEquipped(SlotDefinition slot)
        {
            if (!equipped.Remove(slot, out var item)) return false;

            NotifyExtensions(item, equippedNow: false);
            if (item.Piece != null) item.Piece.gameObject.SetActive(false);
            foreach (var token in item.BindTokens) binder.Unbind(token);
            item.BindTokens.Clear();
            foreach (var go in item.attached)
            {
                if (go == null) continue; // 본 아래로 옮겨져 피스와 함께 지워지지 않는다
                go.SetActive(false);
                SkeletonBinder.DestroySafe(go);
            }
            item.attached.Clear();
            if (item.Piece != null) SkeletonBinder.DestroySafe(item.Piece.gameObject);
            item.Handle?.Dispose();

            SlotChanged?.Invoke(slot, null);
            return true;
        }

        private readonly List<IDressExtension> extensionBuffer = new();

        private void NotifyExtensions(EquippedItem item, bool equippedNow)
        {
            if (item.Piece == null) return;
            item.Piece.GetExtensions(extensionBuffer);
            var context = new DressContext(this, item);
            foreach (var ext in extensionBuffer)
            {
                try
                {
                    if (equippedNow) ext.OnEquipped(context);
                    else ext.OnUnequipped(context);
                }
                catch (Exception e)
                {
                    Debug.LogException(e, item.Piece);
                }
            }
            extensionBuffer.Clear();
        }

        /// <summary>여러 아이템을 병렬 로드. 같은 배치 안에서 충돌하면 뒤에 온 것이 이긴다.</summary>
        public async UniTask<EquipResult[]> EquipManyAsync(IEnumerable<DressItemDefinition> items, CancellationToken ct = default)
        {
            ThrowIfNotInitialized();
            return await UniTask.WhenAll(items.Select(i => EquipAsync(i, ct)));
        }

        /// <summary>해당 슬롯의 pending 요청 취소(Cancelled) + 장착 아이템 해제 + RefreshDerivedState.</summary>
        public void Unequip(SlotDefinition slot)
        {
            ThrowIfNotInitialized();
            if (slot == null) return;

            if (pending.Remove(slot, out var request)) request.Cancel(CancelReason.Cancelled);
            if (RemoveEquipped(slot)) RefreshDerivedState();
        }

        /// <summary>모든 pending 취소 + 모든 장착 해제. RefreshDerivedState 는 마지막에 한 번만.</summary>
        public void UnequipAll()
        {
            ThrowIfNotInitialized();

            var requests = pending.Values.ToList();
            pending.Clear();
            foreach (var request in requests) request.Cancel(CancelReason.Cancelled);

            bool changed = false;
            foreach (var slot in equipped.Keys.ToList()) changed |= RemoveEquipped(slot);
            if (changed) RefreshDerivedState();
        }

        /// <summary>
        /// 장착 상태로부터 파생되는 것들을 전부 다시 계산한다.
        ///  - 기본 파트 숨김: 슬롯 규칙 ∪ 아이템별 숨김
        ///  - HideMask: ContributesHideMask 인 슬롯의 마스크를 합성
        ///  - 슬롯 상호작용(rules.Interactions) 평가
        /// </summary>
        private void RefreshDerivedState()
        {
            rig.ApplyBaseVisibility(SlotRuleResolver.GetHiddenBaseParts(rules, equipped.Values.Select(e => e.Definition)));

            if (rig.HideMask != null && rig.HideMask.IsConfigured)
            {
                var masks = new List<Texture>();
                foreach (var pair in equipped)
                {
                    var rule = rules != null ? rules.GetRule(pair.Key) : null;
                    if (rule is { ContributesHideMask: true } && pair.Value.Piece != null && pair.Value.Piece.HideMask != null)
                        masks.Add(pair.Value.Piece.HideMask);
                }
                rig.HideMask.Apply(masks);
            }

            if (rules == null) return;
            foreach (var interaction in rules.Interactions)
            {
                if (interaction != null) interaction.Evaluate(this);
            }
        }

        private void ThrowIfNotInitialized()
        {
            if (!IsInitialized) throw new InvalidOperationException("Call DressController.Initialize first.");
        }

        private void OnDestroy()
        {
            if (lifetimeCts == null) return;
            pending.Clear();
            lifetimeCts.Cancel(); // 대기 중인 로드는 Cancelled 로 끝난다
            lifetimeCts.Dispose();
            lifetimeCts = null;

            // GameObject / 추가 본은 부모와 함께 파괴되므로 핸들만 반납한다.
            foreach (var item in equipped.Values) item.Handle?.Dispose();
            equipped.Clear();
        }

        private enum CancelReason { None, Superseded, Cancelled }

        private sealed class PendingRequest
        {
            public DressItemDefinition Item;
            public CancellationTokenSource Cts;
            public CancelReason Reason;

            public void Cancel(CancelReason reason)
            {
                if (Reason == CancelReason.None) Reason = reason;
                Cts.Cancel();
            }
        }
    }
}
