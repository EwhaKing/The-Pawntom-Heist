using System.Collections.Generic;
using NUnit.Framework;

namespace Pawntom.Lobby.Tests
{
    public class RoomNameRuleTests
    {
        [Test]
        public void NameAt_First_IsTheOriginalName()
        {
            Assert.AreEqual("TestRoom", RoomNameRule.NameAt("TestRoom", 0));
        }

        [Test]
        public void NameAt_AfterClosedRoom_UsesTheNextNumber()
        {
            Assert.AreEqual("TestRoom_2", RoomNameRule.NameAt("TestRoom", 1));
            Assert.AreEqual("TestRoom_3", RoomNameRule.NameAt("TestRoom", 2));
        }

        [Test]
        public void EveryCandidate_IsDifferent_AndTheSearchEnds()
        {
            var names = new HashSet<string>();
            int index = 0;
            names.Add(RoomNameRule.NameAt("TestRoom", index));

            while (RoomNameRule.HasNext(index))
            {
                index++;
                Assert.IsTrue(names.Add(RoomNameRule.NameAt("TestRoom", index)), "같은 이름을 두 번 써 보면 또 막힌다");
            }

            Assert.AreEqual(RoomNameRule.MaxRooms, names.Count);
        }
    }
}
