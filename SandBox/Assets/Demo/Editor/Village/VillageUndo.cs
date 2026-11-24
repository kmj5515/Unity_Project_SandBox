using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Demo.Editor
{
    /// <summary>
    /// 씬 고치기 메뉴의 Undo 보조. 메뉴 하나가 Undo 한 번으로 되돌아가게 묶고,
    /// Undo 를 쓰지 않는 외부 코드(패키지·다른 생성기)가 만든 것도 등록한다.
    /// 에셋 파일 변경(프리팹·메시·설정 에셋)은 Undo 대상이 아니다.
    /// </summary>
    internal static class VillageUndo
    {
        internal const string Name = "마을 데모";

        /// <summary>새 Undo 그룹을 연다. 끝나면 <see cref="End"/> 에 돌려준 값을 넘긴다.</summary>
        internal static int Begin(string name)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(name);
            return Undo.GetCurrentGroup();
        }

        internal static void End(int group) => Undo.CollapseUndoOperations(group);

        /// <summary>없을 때만 Undo 에 남기며 붙인다.</summary>
        internal static T Ensure<T>(GameObject go) where T : Component =>
            go.TryGetComponent<T>(out var existing) ? existing : Undo.AddComponent<T>(go);

        /// <summary>
        /// Undo 를 쓰지 않는 코드를 실행하고, 그동안 씬에 새로 생긴 루트 오브젝트와
        /// 기존 루트에 새로 붙은 컴포넌트를 생성으로 등록한다. 기존 값 변경은 잡지 못한다.
        /// </summary>
        internal static T TrackCreated<T>(Scene scene, Func<T> action)
        {
            var roots = new HashSet<GameObject>(scene.GetRootGameObjects());
            var components = new HashSet<Component>(roots.SelectMany(r => r.GetComponents<Component>()).Where(c => c != null));

            var result = action();

            foreach (var root in scene.GetRootGameObjects())
            {
                if (!roots.Contains(root))
                {
                    Undo.RegisterCreatedObjectUndo(root, Name);
                    continue;
                }
                foreach (var component in root.GetComponents<Component>())
                    if (component != null && !components.Contains(component))
                        Undo.RegisterCreatedObjectUndo(component, Name);
            }
            return result;
        }

        internal static void TrackCreated(Scene scene, Action action) => TrackCreated(scene, () => { action(); return 0; });
    }
}
