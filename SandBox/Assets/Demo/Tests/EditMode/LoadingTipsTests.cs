using System.Linq;
using NUnit.Framework;

namespace Demo.Tests
{
    public class LoadingTipsTests
    {
        [Test]
        public void Tips_AreNotEmpty_AndUnique()
        {
            Assert.That(LoadingTips.All.Length, Is.GreaterThanOrEqualTo(8));
            Assert.That(LoadingTips.All.All(t => !string.IsNullOrWhiteSpace(t)));
            CollectionAssert.AllItemsAreUnique(LoadingTips.All);
        }

        [Test]
        public void Tips_FitOneLine()
        {
            foreach (var tip in LoadingTips.All)
                Assert.That(tip.Length, Is.LessThanOrEqualTo(LoadingTips.MaxLength), tip);
        }

        [Test]
        public void Next_NeverRepeatsPrevious()
        {
            string last = null;
            for (int i = 0; i < 100; i++)
            {
                string next = LoadingTips.Next();
                Assert.IsNotNull(next);
                Assert.AreNotEqual(last, next);
                last = next;
            }
        }
    }
}
