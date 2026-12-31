using NUnit.Framework;

namespace Sweetory.Core.Tests
{
    // Çizim katmanının akıcı kayma için kullandığı "son hareket" kayıtları.
    public class BeltMovementRecordTests
    {
        private static Belt PlaceBelt(World world, int x)
        {
            var belt = new Belt(new GridPos(x, 0), Direction.Right);
            world.TryPlace(belt);
            return belt;
        }

        [Test]
        public void MovingItem_RecordsSourceCellAndTick()
        {
            var world = new World(2, 1);
            var first = PlaceBelt(world, 0);
            var second = PlaceBelt(world, 1);
            first.TryInsert(new Item("wheat"));

            world.Tick();

            Assert.AreEqual(first.Position, second.ItemFrom);
            Assert.AreEqual(world.TickCount, second.ItemArrivalTick);
        }

        [Test]
        public void WaitingItem_KeepsOldArrivalTick()
        {
            var world = new World(2, 1);
            var first = PlaceBelt(world, 0);
            var second = PlaceBelt(world, 1);
            first.TryInsert(new Item("wheat"));

            world.Tick();
            world.Tick(); // hattın sonu: eşya bekliyor

            Assert.IsNotNull(second.Item);
            Assert.AreEqual(1, second.ItemArrivalTick);
        }

        [Test]
        public void BuildingOutput_RecordsBuildingAsSource()
        {
            var world = new World(2, 1);
            var recipe = new Recipe("wheat", 1, null, new[] { new ItemAmount("wheat", 1) });
            world.TryPlace(new Building(new GridPos(0, 0), "field", recipe));
            var belt = PlaceBelt(world, 1);

            world.Tick();

            Assert.AreEqual(new GridPos(0, 0), belt.ItemFrom);
            Assert.AreEqual(1, belt.ItemArrivalTick);
        }

        [Test]
        public void Delivery_IsRecorded_OnlyWhenAccepted()
        {
            var world = new World(2, 1);
            var belt = PlaceBelt(world, 0);
            var recipe = new Recipe("flour", 1, new[] { new ItemAmount("wheat", 1) }, new[] { new ItemAmount("flour", 1) });
            world.TryPlace(new Building(new GridPos(1, 0), "mill", recipe));

            belt.TryInsert(new Item("sugar"));
            world.Tick();
            Assert.AreEqual(-1, belt.DeliveryTick);

            belt.TakeItem();
            belt.TryInsert(new Item("wheat"));
            world.Tick();
            Assert.AreEqual(2, belt.DeliveryTick);
            Assert.AreEqual("wheat", belt.DeliveredItem.TypeId);
        }
    }
}
