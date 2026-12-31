using NUnit.Framework;

namespace Sweetory.Core.Tests
{
    public class StorageTests
    {
        [Test]
        public void NewStorage_IsEmpty()
        {
            var depot = new Storage(new GridPos(0, 0), "depot");

            Assert.AreEqual(0, depot.GetStoredCount("bread"));
            Assert.AreEqual(0, depot.Contents.Count);
        }

        [Test]
        public void CountsEachItemTypeSeparately()
        {
            var depot = new Storage(new GridPos(0, 0), "depot");
            depot.TryInsert(new Item("bread"));
            depot.TryInsert(new Item("bread"));
            depot.TryInsert(new Item("flour"));

            Assert.AreEqual(2, depot.GetStoredCount("bread"));
            Assert.AreEqual(1, depot.GetStoredCount("flour"));
        }

        [Test]
        public void Belt_DeliversIntoStorage_WithoutBlocking()
        {
            // tarla → bant → depo: normal binanın deposu 2'de dolardı, bu hiç dolmamalı.
            var recipe = new Recipe("wheat", 1, null, new[] { new ItemAmount("wheat", 1) });
            var world = new World(3, 1);
            var depot = new Storage(new GridPos(2, 0), "depot");
            world.TryPlace(new Building(new GridPos(0, 0), "field", recipe));
            world.TryPlace(new Belt(new GridPos(1, 0), Direction.Right));
            world.TryPlace(depot);

            for (int i = 0; i < 101; i++) world.Tick();

            // İlk tick'te üretilen buğday ikinci tick'te teslim edilir; sonra her tick bir tane.
            Assert.AreEqual(100, depot.GetStoredCount("wheat"));
        }

        [Test]
        public void Storage_DoesNotPushItemsOut()
        {
            var world = new World(2, 1);
            var depot = new Storage(new GridPos(0, 0), "depot");
            var belt = new Belt(new GridPos(1, 0), Direction.Right);
            world.TryPlace(depot);
            world.TryPlace(belt);
            depot.TryInsert(new Item("bread"));

            world.Tick();

            Assert.IsNull(belt.Item);
            Assert.AreEqual(1, depot.GetStoredCount("bread"));
        }

        [Test]
        public void GameData_StorageFlag_CreatesStorage()
        {
            var data = GameData.FromJson("{ 'buildings': [ { 'id': 'depot', 'storage': true }, { 'id': 'decoration' } ] }");

            Assert.IsInstanceOf<Storage>(data.BuildingTypes["depot"].CreateAt(new GridPos(0, 0)));
            Assert.IsNotInstanceOf<Storage>(data.BuildingTypes["decoration"].CreateAt(new GridPos(0, 0)));
        }
    }
}
