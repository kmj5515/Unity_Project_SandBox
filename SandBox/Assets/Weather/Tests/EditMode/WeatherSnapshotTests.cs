using NUnit.Framework;
using UnityEngine;

namespace Weather.Tests
{
    public sealed class WeatherSnapshotTests
    {
        private static WeatherSystem Make(Season season, WeatherKind weather, float time) =>
            new(new WeatherSettings(), season, weather, time, 1);

        [Test]
        public void CaptureRestore_RoundTripsThroughJson()
        {
            var source = Make(Season.Winter, WeatherKind.Snow, 21.25f);
            var json = JsonUtility.ToJson(source.Capture());

            var target = Make(Season.Summer, WeatherKind.Clear, 6f);
            int changed = 0;
            target.Changed += () => changed++;
            target.Restore(JsonUtility.FromJson<WeatherSnapshot>(json));

            Assert.AreEqual(Season.Winter, target.Season);
            Assert.AreEqual(WeatherKind.Snow, target.Weather);
            Assert.AreEqual(21.25f, target.TimeOfDay, 1e-4f);
            Assert.AreEqual(source.SnowCover, target.SnowCover);
            Assert.AreEqual(source.Precipitation, target.Precipitation);
            Assert.AreEqual(1, changed);
        }

        [Test]
        public void Restore_SameSeasonAndWeather_NoChangedEvent()
        {
            var system = Make(Season.Spring, WeatherKind.Rain, 10f);
            int changed = 0;
            system.Changed += () => changed++;
            system.Restore(system.Capture());
            Assert.AreEqual(0, changed);
        }

        [Test]
        public void Restore_UnknownNames_KeepCurrent_AndClampValues()
        {
            var system = Make(Season.Autumn, WeatherKind.Clear, 10f);
            system.Restore(new WeatherSnapshot
            {
                Season = "Monsoon",
                Weather = "99",
                TimeOfDay = 27f,
                Precipitation = 2f,
                Wind = -1f,
            });

            Assert.AreEqual(Season.Autumn, system.Season);
            Assert.AreEqual(WeatherKind.Clear, system.Weather);
            Assert.AreEqual(3f, system.TimeOfDay, 1e-4f);
            Assert.AreEqual(1f, system.Precipitation);
            Assert.AreEqual(0f, system.Wind);
        }
    }
}
