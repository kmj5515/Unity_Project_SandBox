using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Demo.Net.Editor
{
    /// <summary>
    /// 같이 하기를 이 PC에서 창 여러 개로 시험할 Windows 빌드(Tools/Demo/같이 하기 시험 빌드, 또는
    /// -executeMethod Demo.Net.Editor.CoopTestBuild.Build). 빌드 설정의 씬 중 실제로 있는 것만 넣는다(마을 씬이 없는 PC 대비).
    /// Addressables(옷·사운드뱅크)를 먼저 빌드한다. 결과: SandBox/Builds/CoopTest/SandBox.exe (git에서 제외됨)
    /// 실행 예: SandBox.exe -coopHost -gameScene CoopTest / SandBox.exe -coopJoin 127.0.0.1
    /// </summary>
    public static class CoopTestBuild
    {
        public const string OutputPath = "Builds/CoopTest/SandBox.exe";

        [MenuItem("Tools/Demo/같이 하기 시험 빌드")]
        public static void Build()
        {
            var scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled && File.Exists(s.path))
                .Select(s => s.path)
                .ToArray();
            if (scenes.Length == 0)
            {
                Fail("빌드할 씬이 없습니다(빌드 설정 확인).");
                return;
            }

            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings != null)
            {
                AddressableAssetSettings.BuildPlayerContent(out var content);
                if (!string.IsNullOrEmpty(content.Error))
                {
                    Fail($"Addressables 빌드 실패: {content.Error}");
                    return;
                }
            }

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Fail($"빌드 실패: {report.summary.result} (오류 {report.summary.totalErrors}개)");
                return;
            }
            Debug.Log($"[Coop] 시험 빌드 완료: {Path.GetFullPath(OutputPath)} (씬: {string.Join(", ", scenes.Select(Path.GetFileNameWithoutExtension))})");
        }

        private static void Fail(string message)
        {
            Debug.LogError("[Coop] " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
