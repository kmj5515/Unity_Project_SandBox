using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Audio.Validation;
using Audio.Wwise.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weather;

namespace Demo.Editor
{
    /// <summary>
    /// 오디오 패키지의 이름 검사(Tools/Audio/Wwise 이름 검사)가 모르는, 이 프로젝트만 쓰는 Wwise 이름을 검사한다.
    ///   날씨: WeatherDirector의 뱅크·이벤트·RTPC, 그리고 State 그룹과 값(계절·날씨 enum 이름)
    ///   일시정지: PauseMenu의 덕킹 RTPC
    ///   메뉴: UiSounds의 UI 뱅크·이벤트, TitleMenu의 배경 환경음 뱅크·이벤트
    ///   실내: ShelterAudio의 실내 RTPC
    ///   문: DoorInteractor가 붙이는 DoorSounds의 뱅크·여닫는 이벤트
    ///   NPC 대사: NpcDialogueView가 붙이는 NpcVoice의 뱅크·이벤트·목소리 높이 RTPC
    ///   목장: PastureArea가 붙이는 PastureSounds의 뱅크·양 울음 이벤트(씬에 목장이 있을 때만)
    /// 패키지 검증기는 State를 모르므로 State는 SoundbanksInfo.json을 직접 읽어 본다.
    /// 심각도는 패키지 규칙을 따른다: 이벤트·뱅크가 없으면 오류(빌드 실패), RTPC·State가 없으면 경고.
    /// </summary>
    public static class ProjectAudioNameCheck
    {
        public const string MenuPath = "Tools/Audio/날씨·일시정지 이름 검사";

        public sealed class Result
        {
            public readonly List<AudioNameIssue> Issues = new();
            public readonly List<string> StateWarnings = new();
            public int ReferenceCount;
            public bool HasErrors => Issues.Any(i => i.IsError);
            public bool IsClean => Issues.Count == 0 && StateWarnings.Count == 0;

            public string Format()
            {
                var lines = new List<string> { WwiseNameAudit.Format(Issues, ReferenceCount) };
                lines.AddRange(StateWarnings.Select(w => "  " + w));
                return string.Join("\n", lines);
            }
        }

        public static IEnumerable<AudioNameReference> FromWeather(WeatherAudioNames names, string source)
        {
            if (names == null) yield break;
            if (!string.IsNullOrEmpty(names.Bank)) yield return new AudioNameReference(AudioNameKind.Bank, names.Bank, source);
            foreach (var e in new[] { names.LoopEvent, names.ThunderEvent })
                if (!string.IsNullOrEmpty(e)) yield return new AudioNameReference(AudioNameKind.Event, e, source);
            foreach (var r in new[] { names.RainRtpc, names.WindRtpc, names.WetnessRtpc, names.SnowRtpc, names.TimeRtpc, names.ThunderDistanceRtpc })
                if (!string.IsNullOrEmpty(r)) yield return new AudioNameReference(AudioNameKind.Rtpc, r, source);
        }

        /// <summary>WeatherAudio가 보내는 State: 그룹 이름 → enum 값 이름들.</summary>
        public static IEnumerable<(string Group, string[] Values, string Source)> WeatherStates(WeatherAudioNames names, string source)
        {
            if (names == null) yield break;
            if (!string.IsNullOrEmpty(names.SeasonState)) yield return (names.SeasonState, Enum.GetNames(typeof(Season)), source);
            if (!string.IsNullOrEmpty(names.WeatherState)) yield return (names.WeatherState, Enum.GetNames(typeof(WeatherKind)), source);
        }

        public static Result Check(AudioNameCatalog catalog, IReadOnlyDictionary<string, HashSet<string>> stateGroups,
            IEnumerable<AudioNameReference> references, IEnumerable<(string Group, string[] Values, string Source)> states)
        {
            var refs = references.ToList();
            var result = new Result { ReferenceCount = refs.Count };
            result.Issues.AddRange(AudioNameValidator.Validate(catalog, refs));
            foreach (var (group, values, source) in states)
            {
                if (!stateGroups.TryGetValue(group, out var known))
                {
                    result.StateWarnings.Add($"[경고] State 그룹 '{group}'이 Wwise에 없음 — {source}");
                    continue;
                }
                foreach (var v in values.Where(v => !known.Contains(v)))
                    result.StateWarnings.Add($"[경고] State '{group}/{v}'가 Wwise에 없음 — {source}");
            }
            return result;
        }

        /// <summary>SoundbanksInfo.json들의 StateGroups. 대소문자는 구분하지 않는다(Wwise가 소문자로 해시).</summary>
        public static Dictionary<string, HashSet<string>> LoadStateGroups(IEnumerable<string> soundbanksInfoPaths)
        {
            var groups = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in soundbanksInfoPaths)
            {
                var root = JsonUtility.FromJson<Root>(File.ReadAllText(path));
                if (root?.SoundBanksInfo?.SoundBanks == null) continue;
                foreach (var bank in root.SoundBanksInfo.SoundBanks)
                {
                    if (bank?.StateGroups == null) continue;
                    foreach (var g in bank.StateGroups)
                    {
                        if (g == null || string.IsNullOrEmpty(g.Name)) continue;
                        if (!groups.TryGetValue(g.Name, out var set))
                            groups[g.Name] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        if (g.States != null) foreach (var s in g.States) if (s != null) set.Add(s.Name);
                    }
                }
            }
            return groups;
        }

        /// <summary>씬 안의 날씨·일시정지 컴포넌트에서 이름을 모은다.</summary>
        public static void CollectScene(Scene scene, List<AudioNameReference> refs, List<(string, string[], string)> states)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var weather in root.GetComponentsInChildren<WeatherDirector>(true))
                {
                    string where = $"{scene.path} › {weather.name} ({nameof(WeatherDirector)})";
                    refs.AddRange(FromWeather(weather.AudioNames, where));
                    states.AddRange(WeatherStates(weather.AudioNames, where));
                }
                foreach (var pause in root.GetComponentsInChildren<PauseMenu>(true))
                    if (!string.IsNullOrEmpty(pause.PausedRtpc))
                        refs.Add(new AudioNameReference(AudioNameKind.Rtpc, pause.PausedRtpc,
                            $"{scene.path} › {pause.name} ({nameof(PauseMenu)})"));
                foreach (var sounds in root.GetComponentsInChildren<UiSounds>(true))
                    refs.AddRange(sounds.AudioNames($"{scene.path} › {sounds.name} ({nameof(UiSounds)})"));
                foreach (var shelter in root.GetComponentsInChildren<ShelterAudio>(true))
                    if (!string.IsNullOrEmpty(shelter.IndoorRtpc))
                        refs.Add(new AudioNameReference(AudioNameKind.Rtpc, shelter.IndoorRtpc,
                            $"{scene.path} › {shelter.name} ({nameof(ShelterAudio)})"));
                // 문 소리는 DoorInteractor가 실행 중에 붙이므로, 붙어 있으면 그 값을, 없으면 기본 이름을 검사한다.
                foreach (var door in root.GetComponentsInChildren<DoorInteractor>(true))
                {
                    string where = $"{scene.path} › {door.name} ({nameof(DoorSounds)})";
                    if (door.TryGetComponent<DoorSounds>(out var sounds)) refs.AddRange(sounds.AudioNames(where));
                    else refs.AddRange(DefaultDoorNames(where));
                }
                foreach (var view in root.GetComponentsInChildren<Demo.Pasture.NpcDialogueView>(true))
                {
                    string where = $"{scene.path} › {view.name} ({nameof(Demo.Pasture.NpcVoice)})";
                    if (view.TryGetComponent<Demo.Pasture.NpcVoice>(out var voice)) refs.AddRange(voice.AudioNames(where));
                    else refs.AddRange(DefaultVoiceNames(where));
                }
                foreach (var title in root.GetComponentsInChildren<TitleMenu>(true))
                {
                    refs.AddRange(title.AudioNames($"{scene.path} › {title.name} ({nameof(TitleMenu)})"));
                    refs.AddRange(MusicNames(title.gameObject, BackgroundMusic.TitleEvent, scene));
                }
                // 배경음악은 TitleMenu·PauseMenu가 실행 중에 붙이므로, 붙어 있으면 그 값을, 없으면 붙을 이벤트를 검사한다.
                foreach (var pause in root.GetComponentsInChildren<PauseMenu>(true))
                    refs.AddRange(MusicNames(pause.gameObject, BackgroundMusic.VillageEvent, scene));
                // 목장 소리는 PastureArea가 실행 중에 붙이므로, 붙어 있으면 그 값을, 없으면 기본 이름을 검사한다.
                foreach (var pasture in root.GetComponentsInChildren<Demo.Pasture.PastureArea>(true))
                {
                    string where = $"{scene.path} › {pasture.name} ({nameof(Demo.Pasture.PastureSounds)})";
                    if (pasture.TryGetComponent<Demo.Pasture.PastureSounds>(out var sounds)) refs.AddRange(sounds.AudioNames(where));
                    else
                    {
                        refs.Add(new AudioNameReference(AudioNameKind.Bank, Demo.Pasture.PastureSounds.DefaultBank, where));
                        refs.Add(new AudioNameReference(AudioNameKind.Event, Demo.Pasture.PastureSounds.DefaultBleatEvent, where));
                        refs.Add(new AudioNameReference(AudioNameKind.Rtpc, Demo.Pasture.PastureSounds.DefaultPitchRtpc, where));
                    }
                }
            }
        }

        /// <summary>씬에 컴포넌트가 없을 때(데모 씬을 아직 안 만듦) 코드 기본값으로 검사한다.</summary>
        public static void CollectDefaults(List<AudioNameReference> refs, List<(string, string[], string)> states)
        {
            const string source = "코드 기본값";
            var names = new WeatherAudioNames();
            refs.AddRange(FromWeather(names, $"{source} ({nameof(WeatherAudioNames)})"));
            states.AddRange(WeatherStates(names, $"{source} ({nameof(WeatherAudioNames)})"));
            refs.Add(new AudioNameReference(AudioNameKind.Rtpc, PauseMenu.DefaultPausedRtpc, $"{source} ({nameof(PauseMenu)})"));

            // 컴포넌트 기본값은 임시 오브젝트에 붙여 읽는다.
            var temp = new GameObject("ProjectAudioNameCheck") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                refs.AddRange(temp.AddComponent<UiSounds>().AudioNames($"{source} ({nameof(UiSounds)})"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }
            refs.Add(new AudioNameReference(AudioNameKind.Bank, TitleMenu.DefaultAmbienceBank, $"{source} ({nameof(TitleMenu)})"));
            refs.Add(new AudioNameReference(AudioNameKind.Event, TitleMenu.DefaultAmbienceEvent, $"{source} ({nameof(TitleMenu)})"));
            refs.Add(new AudioNameReference(AudioNameKind.Rtpc, ShelterAudio.DefaultRtpc, $"{source} ({nameof(ShelterAudio)})"));
            refs.AddRange(DefaultDoorNames($"{source} ({nameof(DoorSounds)})"));
            refs.AddRange(DefaultVoiceNames($"{source} ({nameof(Demo.Pasture.NpcVoice)})"));
            refs.AddRange(DefaultMusicNames(BackgroundMusic.TitleEvent, $"{source} ({nameof(BackgroundMusic)})"));
            refs.AddRange(DefaultMusicNames(BackgroundMusic.VillageEvent, $"{source} ({nameof(BackgroundMusic)})"));
        }

        private static IEnumerable<AudioNameReference> MusicNames(GameObject go, string defaultEvent, Scene scene)
        {
            string where = $"{scene.path} › {go.name} ({nameof(BackgroundMusic)})";
            return go.TryGetComponent<BackgroundMusic>(out var music) ? music.AudioNames(where) : DefaultMusicNames(defaultEvent, where);
        }

        private static IEnumerable<AudioNameReference> DefaultMusicNames(string eventName, string where)
        {
            yield return new AudioNameReference(AudioNameKind.Bank, BackgroundMusic.DefaultBank, where);
            yield return new AudioNameReference(AudioNameKind.Event, eventName, where);
        }

        private static IEnumerable<AudioNameReference> DefaultVoiceNames(string where)
        {
            yield return new AudioNameReference(AudioNameKind.Bank, Demo.Pasture.NpcVoice.DefaultBank, where);
            yield return new AudioNameReference(AudioNameKind.Event, Demo.Pasture.NpcVoice.DefaultEvent, where);
            yield return new AudioNameReference(AudioNameKind.Rtpc, Demo.Pasture.NpcVoice.DefaultPitchRtpc, where);
        }

        private static IEnumerable<AudioNameReference> DefaultDoorNames(string where)
        {
            yield return new AudioNameReference(AudioNameKind.Bank, DoorSounds.DefaultBank, where);
            yield return new AudioNameReference(AudioNameKind.Event, DoorSounds.DefaultOpenEvent, where);
            yield return new AudioNameReference(AudioNameKind.Event, DoorSounds.DefaultCloseEvent, where);
        }

        /// <summary>열린 씬(없으면 코드 기본값)을 검사한다. 뱅크 정보가 없으면 null.</summary>
        public static Result RunOnOpenScenes()
        {
            var catalog = SoundbanksInfoReader.LoadFromProject(out var sources);
            if (catalog == null) return null;
            var refs = new List<AudioNameReference>();
            var states = new List<(string, string[], string)>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) CollectScene(scene, refs, states);
            }
            if (refs.Count == 0) CollectDefaults(refs, states);
            return Check(catalog, LoadStateGroups(sources), refs, states);
        }

        [MenuItem(MenuPath, priority = 31)]
        private static void RunFromMenu()
        {
            var result = RunOnOpenScenes();
            if (result == null)
            {
                Debug.LogWarning($"[Demo] {SoundbanksInfoReader.FileName}이 없어 검사할 수 없습니다. Wwise에서 사운드뱅크를 생성하세요.");
                return;
            }
            if (result.HasErrors) Debug.LogError(result.Format());
            else if (!result.IsClean) Debug.LogWarning(result.Format());
            else Debug.Log(result.Format());
        }

        /// <summary>빌드되는 씬마다 검사하고 오류가 있으면 빌드를 멈춘다(패키지 빌드 게이트와 같은 규칙).</summary>
        internal sealed class BuildGate : IPreprocessBuildWithReport, IProcessSceneWithReport
        {
            public int callbackOrder => -99;

            private static AudioNameCatalog catalog;
            private static Dictionary<string, HashSet<string>> stateGroups;

            public void OnPreprocessBuild(BuildReport report)
            {
                catalog = SoundbanksInfoReader.LoadFromProject(out var sources);
                stateGroups = catalog == null ? null : LoadStateGroups(sources);
            }

            public void OnProcessScene(Scene scene, BuildReport report)
            {
                if (report == null || catalog == null) return; // 플레이 모드 진입이거나 뱅크 정보 없음
                var refs = new List<AudioNameReference>();
                var states = new List<(string, string[], string)>();
                CollectScene(scene, refs, states);
                if (refs.Count == 0 && states.Count == 0) return;

                var result = Check(catalog, stateGroups, refs, states);
                if (result.IsClean) return;
                string message = $"{result.Format()}\n  범위: 씬 {scene.path}";
                if (!result.HasErrors)
                {
                    Debug.LogWarning(message);
                    return;
                }
                Debug.LogError(message);
                throw new BuildFailedException($"날씨·일시정지 Wwise 이름 오류({scene.path}). 콘솔 목록을 고친 뒤 다시 빌드하세요.");
            }
        }

        // JsonUtility는 필드 이름이 JSON 키와 같아야 한다.
#pragma warning disable 0649
        [Serializable] private sealed class Root { public Info SoundBanksInfo; }
        [Serializable] private sealed class Info { public Bank[] SoundBanks; }
        [Serializable] private sealed class Bank { public Group[] StateGroups; }
        [Serializable] private sealed class Group { public string Name; public Named[] States; }
        [Serializable] private sealed class Named { public string Name; }
#pragma warning restore 0649
    }
}
