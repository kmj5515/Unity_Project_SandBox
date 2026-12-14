using System;
using System.Linq;
using Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Weather.UI;

namespace Weather.Tests
{
    public sealed class WeatherAdminViewTests
    {
        private const string UxmlPath = "Assets/Weather/UI/WeatherAdminScreen.uxml";

        private sealed class NullAudio : IAudioService
        {
            private uint id = 1;
            public AudioPlayback PostEvent(string eventName, GameObject emitter) => new(id++);
            public void Stop(AudioPlayback playback, int fadeOutMs = 0) { }
            public void StopAll(GameObject emitter) { }
            public void SetSwitch(string group, string value, GameObject emitter) { }
            public void SetState(string group, string value) { }
            public void SetRtpc(string name, float value, GameObject emitter = null) { }
            public void SetAuxSend(string bus, float level, GameObject emitter) { }
        }

        private static VisualElement LoadScreen()
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            Assert.IsNotNull(uxml, UxmlPath);
            return uxml.CloneTree();
        }

        private static WeatherSystem MakeWeather() => new(new WeatherSettings(), Season.Spring, WeatherKind.Clear, 10f, 1);

        [Test]
        public void BuildsCardsButtonsAndMeters()
        {
            var root = LoadScreen();
            var view = new WeatherAdminView(root);

            Assert.AreEqual(4, root.Q("season-cards").childCount);
            Assert.AreEqual(4, root.Q("weather-cards").childCount);
            Assert.AreEqual(WeatherAdminView.SpeedLabels.Length, root.Q("speed-buttons").childCount);
            Assert.AreEqual(5, root.Q("meters").childCount);
            Assert.IsNotNull(root.Q<SkyTimeBar>("time-bar"));
            Assert.AreEqual(4, root.Q("weather-cards").Query<WeatherIconElement>().ToList().Count);
            Assert.IsFalse(view.IsOpen, "처음엔 닫혀 있어야 한다");
        }

        [Test]
        public void MissingElementThrowsWithName()
        {
            var ex = Assert.Throws<InvalidOperationException>(() => new WeatherAdminView(new VisualElement()));
            StringAssert.Contains("panel", ex.Message);
        }

        [Test]
        public void OpenCloseTogglesClasses()
        {
            var root = LoadScreen();
            var view = new WeatherAdminView(root);
            var panel = root.Q("panel");
            var open = root.Q("open-button");

            Assert.IsTrue(panel.ClassListContains("wa-panel--hidden"));
            Assert.IsFalse(open.ClassListContains("wa-open--hidden"));

            view.Toggle();
            Assert.IsTrue(view.IsOpen);
            Assert.IsFalse(panel.ClassListContains("wa-panel--hidden"));
            Assert.IsTrue(open.ClassListContains("wa-open--hidden"));

            view.SetOpenButtonVisible(false);
            Assert.AreEqual(DisplayStyle.None, open.style.display.value);
        }

        [Test]
        public void SelectionChangesStateAndHighlightsCards()
        {
            var root = LoadScreen();
            var view = new WeatherAdminView(root);
            var system = MakeWeather();
            view.Bind(system);

            view.SelectSeason(Season.Winter);
            view.SelectWeather(WeatherKind.Snow);
            view.SetSpeed(3);
            view.Refresh(null, 0f);

            Assert.AreEqual(Season.Winter, system.Season);
            Assert.AreEqual(WeatherKind.Snow, system.Weather);
            Assert.AreEqual(1f, system.HoursPerSecond);

            var seasons = root.Q("season-cards").Children().ToList();
            var weathers = root.Q("weather-cards").Children().ToList();
            var speeds = root.Q("speed-buttons").Children().ToList();
            CollectionAssert.AreEqual(new[] { false, false, false, true }, seasons.Select(c => c.ClassListContains("wa-selected")));
            CollectionAssert.AreEqual(new[] { false, false, false, true }, weathers.Select(c => c.ClassListContains("wa-selected")));
            CollectionAssert.AreEqual(new[] { false, false, false, true }, speeds.Select(c => c.ClassListContains("wa-selected")));

            StringAssert.Contains(WeatherLabels.Of(Season.Winter), root.Q<Label>("summary").text);
            StringAssert.Contains(WeatherLabels.Of(WeatherKind.Snow), root.Q<Label>("summary").text);
            Assert.AreEqual(WeatherLabels.Clock(10f), root.Q<Label>("clock").text);
        }

        [Test]
        public void SpeedIndexMatchesKnownSpeedsOnly()
        {
            Assert.AreEqual(0, WeatherAdminView.SpeedIndex(0f));
            Assert.AreEqual(2, WeatherAdminView.SpeedIndex(10f / 60f));
            Assert.AreEqual(-1, WeatherAdminView.SpeedIndex(0.37f));
        }

        [Test]
        public void TimeBarDragSetsTimeOfDay()
        {
            var root = LoadScreen();
            var view = new WeatherAdminView(root);
            var system = MakeWeather();
            view.Bind(system);

            Assert.AreEqual(0f, SkyTimeBar.HourAt(-5f, 100f));
            Assert.AreEqual(12f * 23.99f / 24f, SkyTimeBar.HourAt(50f, 100f), 0.01f);
            Assert.AreEqual(23.99f, SkyTimeBar.HourAt(500f, 100f), 0.001f);

            var night = SkyTimeBar.SkyColor(0f, Season.Summer);
            var noon = SkyTimeBar.SkyColor(12f, Season.Summer);
            Assert.Greater(noon.grayscale, night.grayscale, "낮 하늘이 밤보다 밝아야 한다");
        }

        [Test]
        public void LightningToastCountsDownThenHides()
        {
            var root = LoadScreen();
            var view = new WeatherAdminView(root);
            view.Bind(MakeWeather());
            var toast = root.Q<Label>("lightning-toast");

            view.Refresh(null, 0f);
            view.OnLightning(new LightningStrike(LightningStrike.SpeedOfSoundKmPerSecond * 10f)); // 천둥까지 10초
            view.Refresh(null, 0f);
            Assert.IsFalse(toast.ClassListContains("wa-toast--hidden"));
            StringAssert.Contains("천둥까지", toast.text);

            view.Refresh(null, 11f);
            StringAssert.Contains("천둥 도착", toast.text);
            Assert.IsTrue(toast.ClassListContains("wa-toast--arrived"));

            view.Refresh(null, 10f + WeatherAdminView.LightningToastSeconds + 1f);
            Assert.IsTrue(toast.ClassListContains("wa-toast--hidden"));
        }

        [Test]
        public void SoundSectionWarnsWithoutAudio()
        {
            var root = LoadScreen();
            var view = new WeatherAdminView(root);
            view.Bind(MakeWeather());
            view.Refresh(null, 0f);

            Assert.IsTrue(root.Q("sound-status").ClassListContains("wa-warn"));
            Assert.AreEqual(DisplayStyle.None, root.Q("sound-rtpcs").style.display.value);
        }

        [Test]
        public void RtpcRowsAppearAndFlashWhenValueChanges()
        {
            var root = LoadScreen();
            var view = new WeatherAdminView(root);
            var system = MakeWeather();
            view.Bind(system);
            using var audio = new WeatherAudio(new NullAudio(), null, new WeatherAudioNames(), null);

            audio.Update(system, 0f);
            view.Refresh(audio, 0f);
            var rows = root.Q("sound-rtpcs").Children().ToList();
            Assert.AreEqual(audio.SentRtpcs.Count, rows.Count);
            Assert.IsTrue(rows.All(r => r.ClassListContains("wa-meter--rtpc")));
            Assert.IsFalse(rows.Any(r => r.ClassListContains("wa-sent")), "처음 그릴 때는 빛나지 않는다");
            var seasonChip = (Label)root.Q("sound-states").Children().First();
            Assert.AreEqual($"{audio.Names.SeasonState} = {audio.SentSeason}", seasonChip.text);

            system.SetTimeOfDay(14f);
            audio.Update(system, 0f);
            view.Refresh(audio, 1f);
            var timeRow = rows.First(r => r.Q<Label>(className: "wa-meter__name").text == new WeatherAudioNames().TimeRtpc);
            Assert.IsTrue(timeRow.ClassListContains("wa-sent"), "보낸 값이 바뀌면 잠깐 빛난다");

            view.Refresh(audio, 1f + WeatherAdminView.SentFlashSeconds + 0.1f);
            Assert.IsFalse(timeRow.ClassListContains("wa-sent"));
        }

        [Test]
        public void ZonesButtonTogglesDebugDraw()
        {
            AudioZoneDebugDraw.Visible = false;
            try
            {
                var root = LoadScreen();
                var view = new WeatherAdminView(root);
                var button = root.Q<Button>("zones-button");
                Assert.IsFalse(button.ClassListContains("wa-selected"));

                view.ToggleZones();
                Assert.IsTrue(AudioZoneDebugDraw.Visible);
                Assert.IsTrue(button.ClassListContains("wa-selected"));
                StringAssert.Contains("끄기", button.text);

                // 다른 곳에서 꺼도 다시 열 때 맞춘다.
                AudioZoneDebugDraw.Visible = false;
                view.SetOpen(true);
                Assert.IsFalse(button.ClassListContains("wa-selected"));
            }
            finally
            {
                AudioZoneDebugDraw.Visible = false;
            }
        }

        [Test]
        public void AdminPanel_HideForFollower_OnlyFollowerInReleaseBuild()
        {
            Assert.IsTrue(WeatherAdminPanel.HideForFollower(isFollower: true, isDebugBuild: false), "정식 빌드 참가자: 숨김");
            Assert.IsFalse(WeatherAdminPanel.HideForFollower(isFollower: true, isDebugBuild: true), "개발 빌드 참가자: 읽기 전용으로 보임");
            Assert.IsFalse(WeatherAdminPanel.HideForFollower(isFollower: false, isDebugBuild: false), "정식 빌드 혼자·호스트: 보임");
            Assert.IsFalse(WeatherAdminPanel.HideForFollower(isFollower: false, isDebugBuild: true));
        }
    }
}
