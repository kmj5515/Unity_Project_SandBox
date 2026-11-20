using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AvatarDress
{
    /// <summary>
    /// 아이템 메시의 본을 아바타 스켈레톤 본으로 이름 기반 재매핑한다.
    /// 스켈레톤에 없는 본(꼬리, 치마 본 등)은 가장 가까운 기존 조상 아래에 생성하고 참조 카운트로 관리한다.
    ///
    /// Bind 가 반환한 BindToken 이 "이 바인딩이 획득한 추가 본" 목록을 그대로 들고 있어 해제가 대칭이 된다.
    /// (해제할 때 renderer 의 본 이름을 다시 훑지 않으므로, 그사이 renderer 가 바뀌어도 카운트가 어긋나지 않는다.)
    /// </summary>
    public sealed class SkeletonBinder
    {
        private readonly Transform skeletonRoot;
        private readonly IAddedBoneHook hook;
        private readonly Dictionary<string, Transform> catalog = new(StringComparer.Ordinal);
        private readonly Dictionary<Transform, AddedBone> addedBones = new();

        public SkeletonBinder(Transform skeletonRoot, IAddedBoneHook hook = null)
        {
            this.skeletonRoot = skeletonRoot ? skeletonRoot : throw new ArgumentNullException(nameof(skeletonRoot));
            this.hook = hook;
            RebuildCatalog();
        }

        public Transform SkeletonRoot => skeletonRoot;

        /// <summary>현재 스켈레톤에 추가되어 있는 본(Transform) 수. 중첩 본도 각각 센다.</summary>
        public int AddedBoneCount => addedBones.Count;

        public Transform FindBone(string boneName)
        {
            return catalog.TryGetValue(boneName, out var t) && t != null ? t : null;
        }

        /// <summary>
        /// renderer.bones / rootBone 을 스켈레톤 본으로 교체한다.
        ///  - 같은 이름의 본이 스켈레톤에 있으면 그 본으로 바꾼다.
        ///  - 없으면 아이템 쪽 본의 부모를 올라가 스켈레톤에 있는 첫 조상(anchor)을 찾고, 그 아래로 빠진 체인을 새로 만든다.
        ///    로컬 위치·회전·스케일만 복사하고 컴포넌트는 복사하지 않는다(필요하면 hook 의 OnBoneSubtreeAdded 가 맡는다).
        ///  - 이 renderer 가 쓰는 추가 본과 그 추가 본 조상들의 참조 카운트를 올리고 token 에 기록한다.
        ///  - rootBone 도 같은 규칙으로 바꾼다.
        /// </summary>
        public BindToken Bind(SkinnedMeshRenderer renderer)
        {
            if (renderer == null) throw new ArgumentNullException(nameof(renderer));

            var token = new BindToken(renderer);
            var createdNow = new List<Transform>();

            var source = renderer.bones;
            var remapped = new Transform[source.Length];
            for (int i = 0; i < source.Length; i++)
                remapped[i] = Resolve(source[i], createdNow);
            renderer.bones = remapped;
            renderer.rootBone = Resolve(renderer.rootBone, createdNow);

            // 이 renderer 가 쓰는 추가 본 + 추가-본 조상을 중복 없이 획득
            var acquired = new HashSet<AddedBone>();
            foreach (var bone in remapped) Acquire(bone, acquired);
            Acquire(renderer.rootBone, acquired);
            foreach (var added in acquired)
            {
                added.RefCount++;
                token.Acquired.Add(added);
            }

            // 이번 Bind 에서 새로 만든 체인의 최상단마다 hook 1회
            if (hook != null)
            {
                foreach (var t in createdNow)
                {
                    if (!createdNow.Contains(t.parent)) hook.OnBoneSubtreeAdded(t);
                }
            }
            return token;
        }

        private Transform Resolve(Transform sourceBone, List<Transform> createdNow)
        {
            if (sourceBone == null) return null;
            if (catalog.TryGetValue(sourceBone.name, out var existing) && existing != null) return existing;

            // 원본 계층을 올라가며 catalog 에 있는 첫 조상(anchor)을 찾는다. 사이의 누락 본은 체인으로 기록.
            var missing = new Stack<Transform>();
            var cursor = sourceBone;
            Transform anchor = null;
            while (cursor != null)
            {
                if (catalog.TryGetValue(cursor.name, out var found) && found != null)
                {
                    anchor = found;
                    break;
                }
                missing.Push(cursor);
                cursor = cursor.parent;
            }

            if (anchor == null)
            {
                // 스켈레톤과 공통 조상이 없으면 본 자신만 스켈레톤 루트 아래에 만든다.
                missing.Clear();
                missing.Push(sourceBone);
                anchor = skeletonRoot;
            }

            var parent = anchor;
            while (missing.Count > 0)
            {
                var src = missing.Pop();
                var created = new GameObject(src.name).transform;
                created.SetParent(parent, false);
                created.localPosition = src.localPosition;
                created.localRotation = src.localRotation;
                created.localScale = src.localScale;

                addedBones.TryGetValue(parent, out var parentNode);
                addedBones[created] = new AddedBone
                {
                    Transform = created,
                    Parent = parentNode,
                    Depth = parentNode != null ? parentNode.Depth + 1 : 0,
                };
                catalog[created.name] = created;
                createdNow.Add(created);
                parent = created;
            }
            return parent;
        }

        private void Acquire(Transform bone, HashSet<AddedBone> acquired)
        {
            if (bone == null || !addedBones.TryGetValue(bone, out var node)) return;
            for (; node != null; node = node.Parent) acquired.Add(node);
        }

        /// <summary>
        /// Bind 의 역연산. 두 번 호출해도 안전해야 한다.
        /// token 이 획득한 추가 본의 참조 카운트를 내리고, 0 이 된 본은 깊은 것부터 제거한다.
        /// </summary>
        public void Unbind(BindToken token)
        {
            if (token == null || token.IsReleased) return;
            token.IsReleased = true;

            var dead = new List<AddedBone>();
            foreach (var node in token.Acquired)
            {
                if (--node.RefCount <= 0) dead.Add(node);
            }
            token.Acquired.Clear();

            dead.Sort((a, b) => b.Depth.CompareTo(a.Depth)); // 깊은 것부터
            foreach (var node in dead)
            {
                addedBones.Remove(node.Transform);
                if (node.Transform == null) continue;
                if (catalog.TryGetValue(node.Transform.name, out var t) && t == node.Transform)
                    catalog.Remove(node.Transform.name);
                node.Transform.SetParent(null, false); // play 모드 지연 Destroy 동안 계층에 남지 않도록
                DestroySafe(node.Transform.gameObject);
            }
        }

        public void RebuildCatalog()
        {
            catalog.Clear();
            foreach (var t in skeletonRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!catalog.TryAdd(t.name, t))
                    Debug.LogWarning($"[SkeletonBinder] 중복 본 이름 '{t.name}'. 첫 번째만 사용됩니다.", t);
            }
        }

        internal static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }

    /// <summary>Bind 1회의 결과. Unbind 에 그대로 돌려준다.</summary>
    public sealed class BindToken
    {
        internal BindToken(SkinnedMeshRenderer renderer)
        {
            Renderer = renderer;
        }

        public SkinnedMeshRenderer Renderer { get; }
        public bool IsReleased { get; internal set; }

        internal readonly List<AddedBone> Acquired = new();
    }

    internal sealed class AddedBone
    {
        public Transform Transform;
        public AddedBone Parent; // 부모도 추가 본이면 그 노드, 기존 스켈레톤 본이면 null
        public int RefCount;
        public int Depth;
    }

    /// <summary>
    /// 추가 본이 생겼을 때 외부 기능(예: 물리 꼬리, 스프링 본)을 붙이는 확장 지점.
    /// 유료 에셋 의존성을 모듈 밖으로 밀어내기 위한 용도. AvatarRig 와 같은 GameObject 에 두면 DressController 가 찾아 쓴다.
    /// </summary>
    public interface IAddedBoneHook
    {
        void OnBoneSubtreeAdded(Transform subtreeRoot);
    }
}
