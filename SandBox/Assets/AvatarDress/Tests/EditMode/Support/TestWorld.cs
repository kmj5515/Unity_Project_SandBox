using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress.Tests
{
    /// <summary>테스트용 오브젝트 생성 + TearDown 일괄 정리.</summary>
    internal sealed class TestWorld
    {
        private readonly List<Object> created = new();

        public T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        public SlotDefinition Slot(string name)
        {
            var slot = Track(ScriptableObject.CreateInstance<SlotDefinition>());
            slot.name = name;
            return slot;
        }

        public DressItemDefinition Item(string id, SlotDefinition slot, params string[] tags)
            => Track(DressItemDefinition.CreateForTest(id, slot, tags));

        public SlotRuleSet Rules(params SlotRuleSet.SlotRule[] rules)
        {
            var set = Track(ScriptableObject.CreateInstance<SlotRuleSet>());
            set.SetForTest(new List<SlotRuleSet.SlotRule>(rules));
            return set;
        }

        /// <summary>"Hips/Spine" 같은 경로들로 root 아래 계층을 만든다. 반환: root.</summary>
        public Transform Skeleton(string rootName, params string[] paths)
        {
            var root = Track(new GameObject(rootName)).transform;
            foreach (var path in paths) GetOrCreate(root, path);
            return root;
        }

        /// <summary>
        /// 아이템 프리팹 대용 오브젝트. Armature 아래에 bonePaths 계층을 만들고,
        /// 각 경로의 말단 Transform 을 순서대로 renderer.bones 에 넣는다. rootBone = 첫 번째 본.
        /// </summary>
        public DressPiece Piece(string name, params string[] bonePaths)
        {
            var go = Track(new GameObject(name));
            var armature = new GameObject("Armature").transform;
            armature.SetParent(go.transform, false);

            var bones = new Transform[bonePaths.Length];
            for (int i = 0; i < bonePaths.Length; i++) bones[i] = GetOrCreate(armature, bonePaths[i]);

            var meshGo = new GameObject("Mesh");
            meshGo.transform.SetParent(go.transform, false);
            var smr = meshGo.AddComponent<SkinnedMeshRenderer>();
            smr.bones = bones;
            smr.rootBone = bones.Length > 0 ? bones[0] : null;

            var piece = go.AddComponent<DressPiece>();
            piece.ConfigureForTest(new[] { smr });
            return piece;
        }

        public static Transform GetOrCreate(Transform root, string path)
        {
            var current = root;
            foreach (var part in path.Split('/'))
            {
                var next = current.Find(part);
                if (next == null)
                {
                    next = new GameObject(part).transform;
                    next.SetParent(current, false);
                }
                current = next;
            }
            return current;
        }

        public void DestroyAll()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }
    }
}
