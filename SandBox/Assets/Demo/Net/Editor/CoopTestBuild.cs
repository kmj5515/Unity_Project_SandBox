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
    /// Windows 빌드 두 가지. 빌드 설정의 씬 중 실제로 있는 것만 넣고(마을 씬이 없는 PC 대비),
    /// Addressables(옷·사운드뱅크)를 먼저 빌드한다. 결과 폴더 SandBox/Builds/는 git에서 제외된다.
    /// - 같이 하기 시험 빌드(개발 빌드, F1/F2/F9 디버그 키 있음): Builds/CoopTest/SandBox.exe
    ///   Tools/Demo/같이 하기 시험 빌드, 또는 -executeMethod Demo.Net.Editor.CoopTestBuild.Build
    ///   실행 예: SandBox.exe -coopHost -gameScene CoopTest / SandBox.exe -coopJoin 127.0.0.1
    /// - 릴리스 빌드(배포본과 같다. F1/F9 디버그 키 없음, F2 날씨 관리자는 혼자·호스트만): Builds/Release/SandBox.exe
    ///   Tools/Demo/릴리스 빌드, 또는 -executeMethod Demo.Net.Editor.CoopTestBuild.BuildRelease
    /// </summary>
    public static class CoopTestBuild
    {
        public const string OutputPath = "Builds/CoopTest/SandBox.exe";
        public const string ReleaseOutputPath = "Builds/Release/SandBox.exe";

        [MenuItem("Tools/Demo/같이 하기 시험 빌드")]
        public static void Build() => BuildWindows(OutputPath, BuildOptions.Development, "시험 빌드");

        [MenuItem("Tools/Demo/릴리스 빌드")]
        public static void BuildRelease() => BuildWindows(ReleaseOutputPath, BuildOptions.None, "릴리스 빌드");

        private static void BuildWindows(string outputPath, BuildOptions buildOptions, string label)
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
                locationPathName = outputPath,
                target = BuildTarget.StandaloneWindows64,
                options = buildOptions,
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Fail($"{label} 실패: {report.summary.result} (오류 {report.summary.totalErrors}개)");
                return;
            }
            Debug.Log($"[Build] {label} 완료: {Path.GetFullPath(outputPath)} (씬: {string.Join(", ", scenes.Select(Path.GetFileNameWithoutExtension))})");
        }

        private static void Fail(string message)
        {
            Debug.LogError("[Build] " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
