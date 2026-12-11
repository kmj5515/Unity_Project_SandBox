using Demo.Pasture;
using NUnit.Framework;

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

        [TestCase("뭉게", "와")]
        [TestCase("곰", "과")]
        [TestCase("Bob", "와")]
        [TestCase("", "와")]
        public void Josa_WaGwa(string word, string expected) => Assert.AreEqual(expected, Josa.WaGwa(word));
    }
}
