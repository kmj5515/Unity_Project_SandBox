using System;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace UiKit.Tests
{
    public class IconButtonsTests
    {
        [Test]
        public void Decorate_MovesTextToLabelAndTooltip()
        {
            var button = new Button { text = "완료" };
            IconButtons.Decorate(button, UiIconKind.Check);

            Assert.AreEqual("", button.text);
            Assert.AreEqual("완료", button.tooltip);
            Assert.AreEqual("완료", IconButtons.LabelOf(button));
            Assert.IsTrue(button.ClassListContains(IconButtons.ButtonClass));
            Assert.IsFalse(button.ClassListContains(IconButtons.StackedClass));
            Assert.AreEqual(UiIconKind.Check, button.Q<UiIconElement>(className: IconButtons.IconClass).Kind);
        }

        [Test]
        public void Decorate_Twice_KeepsSingleIconAndLabel()
        {
            var button = IconButtons.Create(UiIconKind.Save, "저장", null);
            IconButtons.Decorate(button, UiIconKind.Trash, "지우기", stacked: true);

            Assert.AreEqual(1, button.Query<UiIconElement>(className: IconButtons.IconClass).ToList().Count);
            Assert.AreEqual(1, button.Query<Label>(className: IconButtons.LabelClass).ToList().Count);
            Assert.AreEqual("지우기", IconButtons.LabelOf(button));
            Assert.IsTrue(button.ClassListContains(IconButtons.StackedClass));
        }

        [Test]
        public void Decorate_EmptyLabel_IconOnly()
        {
            var button = IconButtons.Create(UiIconKind.Back, "", null);
            Assert.IsNull(IconButtons.LabelOf(button));
            Assert.IsNotNull(button.Q<UiIconElement>());
        }

        [TestCase("Hat", UiIconKind.Hat)]
        [TestCase(" eyebrow ", UiIconKind.Eyebrow)]
        [TestCase("", UiIconKind.Shirt)]
        [TestCase(null, UiIconKind.Shirt)]
        [TestCase("NoSuchIcon", UiIconKind.Shirt)]
        public void Parse_FallsBackForUnknown(string id, UiIconKind expected)
        {
            Assert.AreEqual(expected, IconButtons.Parse(id, UiIconKind.Shirt));
        }

        [Test]
        public void EveryKind_HasDistinctName()
        {
            foreach (UiIconKind kind in Enum.GetValues(typeof(UiIconKind)))
                Assert.AreEqual(kind, IconButtons.Parse(kind.ToString()));
        }
    }
}
