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
    ///   Wwise는 Release 엔진을 넣는다(프로파일러 포트를 열지 않아 방화벽 창이 뜨지 않는다). 시험 빌드는 Profile 그대로다.
    /// </summary>
    public static class CoopTestBuild
    {
        public const string OutputPath = "Builds/CoopTest/SandBox.exe";
        public const string ReleaseOutputPath = "Builds/Release/SandBox.exe";

        [MenuItem("Tools/Demo/같이 하기 시험 빌드")]
        public static void Build() => BuildWindows(OutputPath, BuildOptions.Development, "시험 빌드");

        /// <summary>
        /// 릴리스 빌드는 Wwise Release 엔진을 넣는다. 기본값인 Profile 엔진은 프로파일러 연결 포트
        /// (UDP 24024, TCP)를 열어서 첫 실행 때 Windows 방화벽 허용 창이 뜨고, 같은 네트워크에서 프로파일러로 붙을 수 있다.
        /// </summary>
        [MenuItem("Tools/Demo/릴리스 빌드")]
        public static void BuildRelease()
        {
            using (new WwisePluginConfigScope(AkPluginActivatorConstants.CONFIG_RELEASE))
            {
                BuildWindows(ReleaseOutputPath, BuildOptions.None, "릴리스 빌드");
            }
        }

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

        /// <summary>
        /// 빌드 동안만 Wwise 엔진 구성(Debug/Profile/Release)을 바꾸고 끝나면 되돌린다.
        /// Wwise 빌드 전처리(AkBuildPreprocessor)가 이 값으로 넣을 AkUnitySoundEngine.dll을 고른다.
        /// 값은 에디터 메모리에만 있어서(Assets/Wwise/Activate Plugins 메뉴와 같은 값) 되돌리지 않으면 이 세션의 다음 빌드까지 바뀐다.
        /// </summary>
        private readonly struct WwisePluginConfigScope : System.IDisposable
        {
            private readonly string _previous;

            public WwisePluginConfigScope(string config)
            {
                var data = AkWwiseProjectInfo.GetData();
                _previous = data.CurrentPluginConfig;
                data.CurrentPluginConfig = config;
                Debug.Log($"[Build] Wwise 엔진 구성: {config}");
            }

            public void Dispose() => AkWwiseProjectInfo.GetData().CurrentPluginConfig = _previous;
        }

        private static void Fail(string message)
        {
            Debug.LogError("[Build] " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
