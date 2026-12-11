using Demo.Pasture;
using NUnit.Framework;
using Weather;

namespace Demo.Tests
{
    public class NpcConversationTests
    {
        [Test]
        public void FirstTalk_ShowsGreetingInOrder_ThenCloses()
        {
            var c = new NpcConversation(new[] { "안녕", "반가워" }, new[] { "잡담" });
            Assert.IsTrue(c.Begin());
            Assert.AreEqual("안녕", c.Current);
            Assert.IsFalse(c.IsLastPage);
            Assert.IsTrue(c.Advance());
            Assert.AreEqual("반가워", c.Current);
            Assert.IsTrue(c.IsLastPage);
            Assert.IsFalse(c.Advance());
            Assert.IsFalse(c.IsOpen);
        }

        [Test]
        public void LaterTalks_ShowOneChatterLine()
        {
            var c = new NpcConversation(new[] { "안녕" }, new[] { "a", "b", "c" }, new System.Random(1));
            c.Begin(); c.Advance();
            Assert.IsTrue(c.Begin());
            Assert.AreEqual(1, c.PageCount);
            StringAssert.IsMatch("^[abc]$", c.Current);
        }

        [Test]
        public void Chatter_NeverRepeatsPreviousLine()
        {
            var c = new NpcConversation(null, new[] { "a", "b", "c" }, new System.Random(7));
            string last = null;
            for (int i = 0; i < 200; i++)
            {
                Assert.IsTrue(c.Begin());
                Assert.AreNotEqual(last, c.Current);
                last = c.Current;
                c.End();
            }
        }

        [Test]
        public void NoLines_DoesNotOpen()
        {
            var c = new NpcConversation(null, null);
            Assert.IsFalse(c.Begin());
            Assert.IsFalse(c.IsOpen);
        }

        [Test]
        public void OnlyGreeting_RepeatsGreeting()
        {
            var c = new NpcConversation(new[] { "안녕" }, null);
            c.Begin(); c.Advance();
            Assert.IsTrue(c.Begin());
            Assert.AreEqual("안녕", c.Current);
        }

        [Test]
        public void Lead_GoesBeforeGreeting_ThenReplacesChatter()
        {
            var c = new NpcConversation(new[] { "안녕" }, new[] { "잡담" });
            Assert.IsTrue(c.Begin("비 오네", null));
            Assert.AreEqual("비 오네", c.Current);
            Assert.IsTrue(c.Advance());
            Assert.AreEqual("안녕", c.Current);
            Assert.IsFalse(c.Advance());

            Assert.IsTrue(c.Begin("또 비", null));
            Assert.AreEqual(1, c.PageCount);
            Assert.AreEqual("또 비", c.Current);
        }

        [Test]
        public void Tail_IsAlwaysLastPage()
        {
            var c = new NpcConversation(new[] { "안녕", "반가워" }, new[] { "잡담" });
            c.Begin(null, "옷 볼래?");
            Assert.AreEqual(3, c.PageCount);
            c.Advance(); c.Advance();
            Assert.IsTrue(c.IsLastPage);
            Assert.AreEqual("옷 볼래?", c.Current);
            c.End();

            c.Begin("비 오네", "옷 볼래?");
            Assert.AreEqual(2, c.PageCount);
        }

        [Test]
        public void WeatherLine_OncePerWeatherChange()
        {
            var rng = new System.Random(1);
            string[] rain = { "비" }, storm = { }, snow = { "눈" };
            var said = WeatherKind.Clear;

            Assert.IsNull(NpcTalker.PickWeatherLine(WeatherKind.Clear, ref said, rain, storm, snow, rng));
            Assert.AreEqual("비", NpcTalker.PickWeatherLine(WeatherKind.Rain, ref said, rain, storm, snow, rng));
            Assert.IsNull(NpcTalker.PickWeatherLine(WeatherKind.Rain, ref said, rain, storm, snow, rng), "같은 비에 두 번 말하지 않는다");
            Assert.AreEqual("비", NpcTalker.PickWeatherLine(WeatherKind.Storm, ref said, rain, storm, snow, rng), "폭풍 대사가 없으면 비 대사");
            Assert.AreEqual("눈", NpcTalker.PickWeatherLine(WeatherKind.Snow, ref said, rain, storm, snow, rng));
            Assert.IsNull(NpcTalker.PickWeatherLine(WeatherKind.Clear, ref said, rain, storm, snow, rng));
            Assert.AreEqual("눈", NpcTalker.PickWeatherLine(WeatherKind.Snow, ref said, rain, storm, snow, rng), "맑았다가 다시 오면 또 말한다");
        }

        [Test]
        public void WeatherLine_NoLines_SaysNothingAndKeepsWaiting()
        {
            var said = WeatherKind.Clear;
            Assert.IsNull(NpcTalker.PickWeatherLine(WeatherKind.Snow, ref said, new string[0], new string[0], new string[0], new System.Random(1)));
            Assert.AreEqual(WeatherKind.Clear, said);
        }

        [TestCase("뭉게", "와")]
        [TestCase("곰", "과")]
        [TestCase("Bob", "와")]
        [TestCase("", "와")]
        public void Josa_WaGwa(string word, string expected) => Assert.AreEqual(expected, Josa.WaGwa(word));
    }
}
