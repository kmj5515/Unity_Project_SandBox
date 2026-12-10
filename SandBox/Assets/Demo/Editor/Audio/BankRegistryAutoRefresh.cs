using System;
using System.Linq;
using AK.Wwise.Unity.WwiseAddressables;
using Audio.Wwise;
using Audio.Wwise.Editor;
using UnityEditor;
using UnityEngine;

namespace Demo.Editor
{
    /// <summary>
    /// Wwise 뱅크 에셋(WwiseAddressableSoundBank)이 생기거나 지워지면 프로젝트의 모든 WwiseBankRegistry를 다시 채운다.
    /// 예전에는 '마을 데모 오디오 배치' 메뉴를 다시 눌러야 새 뱅크(예: Weather)가 등록됐고,
    /// 지운 뱅크는 레지스트리에 빈 칸으로 남았다. 목록이 실제로 바뀔 때만 저장한다.
    /// </summary>
    internal sealed class BankRegistryAutoRefresh : AssetPostprocessor
    {
        private static bool scheduled;

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (scheduled) return;
            bool touched = imported.Any(IsBankAsset) || moved.Any(IsBankAsset) || deleted.Any(IsCandidate) || movedFrom.Any(IsCandidate);
            if (!touched) return;

            // 가져오기 도중에는 다른 에셋을 고치지 않는다. 한 번에 모아 다음 에디터 틱에 처리한다.
            scheduled = true;
            EditorApplication.delayCall += () => Refresh();
        }

        private static bool IsBankAsset(string path) =>
            IsCandidate(path) && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(WwiseAddressableSoundBank);

        // 지워진 경로는 타입을 알 수 없으므로 .asset 확장자만 본다.
        private static bool IsCandidate(string path) => path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase);

        internal static int Refresh()
        {
            scheduled = false;
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets($"t:{nameof(WwiseBankRegistry)}"))
            {
                var registry = AssetDatabase.LoadAssetAtPath<WwiseBankRegistry>(AssetDatabase.GUIDToAssetPath(guid));
                if (registry == null) continue;
                var before = registry.Banks.Select(b => b != null ? b.name : null).ToList();
                WwiseBankRegistryEditor.Collect(registry);
                if (before.SequenceEqual(registry.Banks.Select(b => b != null ? b.name : null))) continue;
                AssetDatabase.SaveAssetIfDirty(registry);
                changed++;
                Debug.Log($"[Demo] 뱅크 레지스트리 갱신: {string.Join(", ", registry.Banks.Select(b => b.name))}", registry);
            }
            return changed;
        }
    }
}
