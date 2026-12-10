using System.Collections.Generic;
using System.IO;
using System.Linq;
using Audio.Validation;
using Audio.Wwise.Editor;
using Demo.Editor;
using NUnit.Framework;
using Weather;

namespace Demo.Tests
{
    public class ProjectAudioNameCheckTests
    {
        private static (List<AudioNameReference> Refs, List<(string, string[], string)> States) Defaults()
        {
            var refs = new List<AudioNameReference>();
            var states = new List<(string, string[], string)>();
            ProjectAudioNameCheck.CollectDefaults(refs, states);
            return (refs, states);
        }

        [Test]
        public void RealBanks_HaveEveryWeatherAndPauseName()
        {
            var catalog = SoundbanksInfoReader.LoadFromProject(out var sources);
            if (catalog == null) Assert.Ignore("SoundbanksInfo.json이 없어 건너뜀");

            var (refs, states) = Defaults();
            var result = ProjectAudioNameCheck.Check(catalog, ProjectAudioNameCheck.LoadStateGroups(sources), refs, states);

            Assert.That(result.IsClean, Is.True, result.Format());
            Assert.That(result.ReferenceCount, Is.EqualTo(10)); // 뱅크 1 + 이벤트 2 + 날씨 RTPC 6 + 일시정지 RTPC 1
        }

        [Test]
        public void MissingNames_EventIsError_RtpcAndStateAreWarnings()
        {
            var catalog = new AudioNameCatalog();
            catalog.Add(AudioNameKind.Bank, "Weather");
            var groups = new Dictionary<string, HashSet<string>>
            {
                ["Season"] = new() { "Spring", "Summer", "Autumn" }, // Winter 없음
            };

            var (refs, states) = Defaults();
            var result = ProjectAudioNameCheck.Check(catalog, groups, refs, states);

            Assert.That(result.HasErrors, Is.True);
            Assert.That(result.Issues.Count(i => i.IsError), Is.EqualTo(2), result.Format()); // Play_Weather, Play_Thunder
            Assert.That(result.Issues.Count(i => !i.IsError), Is.EqualTo(7), result.Format()); // RTPC 7개
            Assert.That(result.StateWarnings, Has.Count.EqualTo(2));
            Assert.That(result.StateWarnings, Has.Some.Contains("Season/Winter"));
            Assert.That(result.StateWarnings, Has.Some.Contains("'Weather'"));
        }

        [Test]
        public void EmptyNames_AreNotChecked()
        {
            var names = new WeatherAudioNames { Bank = "", LoopEvent = "", RainRtpc = "", WeatherState = "" };
            var refs = ProjectAudioNameCheck.FromWeather(names, "t").ToList();
            var states = ProjectAudioNameCheck.WeatherStates(names, "t").ToList();

            Assert.That(refs.Select(r => r.Name), Has.No.Member("").And.No.Member("Play_Weather").And.No.Member("Rain_Intensity"));
            Assert.That(refs, Has.Count.EqualTo(6)); // 천둥 이벤트 + RTPC 5개
            Assert.That(states.Select(s => s.Group), Is.EqualTo(new[] { "Season" }));
        }

        [Test]
        public void LoadStateGroups_MergesBanks_IgnoringCase()
        {
            string path = Path.Combine(Path.GetTempPath(), $"sbinfo_{System.Guid.NewGuid():N}.json");
            File.WriteAllText(path,
                "{\"SoundBanksInfo\":{\"SoundBanks\":[" +
                "{\"StateGroups\":[{\"Name\":\"Weather\",\"States\":[{\"Name\":\"Rain\"}]}]}," +
                "{\"StateGroups\":[{\"Name\":\"weather\",\"States\":[{\"Name\":\"Snow\"}]}]}," +
                "{}]}}");
            try
            {
                var groups = ProjectAudioNameCheck.LoadStateGroups(new[] { path });
                Assert.That(groups.Keys, Has.Count.EqualTo(1));
                Assert.That(groups["WEATHER"].Contains("rain") && groups["Weather"].Contains("Snow"), Is.True);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
