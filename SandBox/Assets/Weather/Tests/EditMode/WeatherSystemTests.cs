using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Weather.Tests
{
    public sealed class WeatherSystemTests
    {
        private static WeatherSystem Make(WeatherKind weather = WeatherKind.Clear, float time = 10f, int seed = 1)
            => new(new WeatherSettings(), Season.Spring, weather, time, seed);

        private static void Run(WeatherSystem system, float seconds, float step = 0.1f)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += step) system.Tick(step);
        }

        [Test]
        public void StartsAtTargetsWithoutTransition()
        {
            var storm = Make(WeatherKind.Storm);
            Assert.AreEqual(1f, storm.Precipitation);
            Assert.AreEqual(1f, storm.Wetness);
            Assert.AreEqual(0f, storm.SnowCover);

            var snow = Make(WeatherKind.Snow);
            Assert.AreEqual(1f, snow.SnowCover);
            Assert.AreEqual(0f, snow.Wetness);
        }

        [Test]
        public void WeatherChangeMovesValuesOverTransition()
        {
            var system = Make();
            system.SetWeather(WeatherKind.Rain);

            Run(system, 3f); // 6초 전환의 절반
            Assert.That(system.Precipitation, Is.EqualTo(0.5f).Within(0.02f));

            Run(system, 4f);
            Assert.AreEqual(WeatherTargets.Of(WeatherKind.Rain).Precipitation, system.Precipitation, 1e-4f);
            Assert.AreEqual(WeatherTargets.Of(WeatherKind.Rain).Cloudiness, system.Cloudiness, 1e-4f);
        }

        [Test]
        public void GroundWetsFastAndDriesSlowly()
        {
            var system = Make(WeatherKind.Rain);
            float wet = system.Wetness;
            Assert.Greater(wet, 0f);

            system.SetWeather(WeatherKind.Clear);
            Run(system, 20f);
            Assert.That(system.Wetness, Is.LessThan(wet).And.GreaterThan(0f), "20초로는 다 마르지 않는다");

            Run(system, 90f);
            Assert.AreEqual(0f, system.Wetness);
        }

        [Test]
        public void SnowAccumulatesWhileSnowingAndMeltsAfter()
        {
            var system = Make();
            system.SetWeather(WeatherKind.Snow);
            Run(system, 30f);
            float cover = system.SnowCover;
            Assert.Greater(cover, 0.1f);
            Assert.AreEqual(0f, system.Wetness, "눈은 땅을 적시지 않는다");

            system.SetWeather(WeatherKind.Clear);
            Run(system, 10f);
            Assert.Less(system.SnowCover, cover);
        }

        [Test]
        public void TimeFlowsAndWrapsAtMidnight()
        {
            var system = Make(time: 23.5f);
            system.Tick(1f);
            Assert.AreEqual(23.5f, system.TimeOfDay, "HoursPerSecond 0이면 멈춤");

            system.HoursPerSecond = 1f;
            system.Tick(1f);
            Assert.AreEqual(0.5f, system.TimeOfDay, 1e-4f);

            system.SetTimeOfDay(-1f);
            Assert.AreEqual(23f, system.TimeOfDay, 1e-4f);
        }

        [Test]
        public void ChangedFiresOnlyOnRealChange()
        {
            var system = Make();
            int count = 0;
            system.Changed += () => count++;

            system.SetWeather(WeatherKind.Clear);
            system.SetSeason(Season.Spring);
            Assert.AreEqual(0, count);

            system.SetWeather(WeatherKind.Rain);
            system.SetSeason(Season.Winter);
            Assert.AreEqual(2, count);
        }

        [Test]
        public void LightningOnlyInStorm()
        {
            var strikes = new List<LightningStrike>();

            var rain = Make(WeatherKind.Rain);
            rain.Lightning += strikes.Add;
            Run(rain, 60f);
            Assert.IsEmpty(strikes);

            var storm = Make(WeatherKind.Storm);
            storm.Lightning += strikes.Add;
            Run(storm, 60f);
            Assert.That(strikes.Count, Is.InRange(3, 12), "5~15초 간격이면 60초에 3~12번");

            var range = new WeatherSettings().LightningDistanceKm;
            foreach (var s in strikes) Assert.That(s.DistanceKm, Is.InRange(range.x, range.y));
        }

        [Test]
        public void SameSeedGivesSameLightning()
        {
            List<float> Record(int seed)
            {
                var list = new List<float>();
                var system = Make(WeatherKind.Storm, seed: seed);
                system.Lightning += s => list.Add(s.DistanceKm);
                Run(system, 40f);
                return list;
            }

            CollectionAssert.AreEqual(Record(7), Record(7));
        }

        [Test]
        public void ThunderDelayFollowsSpeedOfSound()
        {
            Assert.AreEqual(1f / 0.343f, new LightningStrike(1f).ThunderDelaySeconds, 1e-4f);
            Assert.AreEqual(0f, new LightningStrike(-2f).DistanceKm);
        }

        [Test]
        public void ClockFormatsHoursAndMinutes()
        {
            Assert.AreEqual("14:30", WeatherLabels.Clock(14.5f));
            Assert.AreEqual("00:15", WeatherLabels.Clock(24.25f));
        }
    }

    public sealed class SkyModelTests
    {
        [Test]
        public void SunRisesAtSixAndPeaksAtNoonBySeason()
        {
            Assert.AreEqual(0f, SkyModel.SunElevation(6f, Season.Summer), 1e-3f);
            Assert.AreEqual(70f, SkyModel.SunElevation(12f, Season.Summer), 1e-3f);
            Assert.AreEqual(35f, SkyModel.SunElevation(12f, Season.Winter), 1e-3f);
            Assert.Less(SkyModel.SunElevation(0f, Season.Spring), 0f);
        }

        [Test]
        public void NightIsDarkerThanNoonAndCloudsDim()
        {
            var noon = SkyModel.Evaluate(12f, Season.Summer, 0f, 0f);
            var night = SkyModel.Evaluate(0f, Season.Summer, 0f, 0f);
            var cloudy = SkyModel.Evaluate(12f, Season.Summer, 1f, 1f);

            Assert.Greater(noon.LightIntensity, night.LightIntensity * 4f);
            Assert.Less(cloudy.LightIntensity, noon.LightIntensity * 0.5f);
            Assert.Greater(cloudy.FogDensity, noon.FogDensity);
            Assert.Greater(noon.Ambient.grayscale, night.Ambient.grayscale);
        }

        [Test]
        public void LightAlwaysPointsDownward()
        {
            for (float h = 0f; h < 24f; h += 0.5f)
            {
                var sky = SkyModel.Evaluate(h, Season.Winter, 0.3f, 0f);
                Assert.Less((sky.Rotation * Vector3.forward).y, 0f, $"{h}시");
            }
        }
    }
}
