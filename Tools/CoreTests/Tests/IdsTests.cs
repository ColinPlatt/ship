using Ship.CoreTests.Framework;
using Ship.Domain;
using Ship.Geography;

namespace Ship.CoreTests.Tests
{
    public sealed class IdsTests
    {
        [Fact]
        public void Empty_Ids_AreInvalid()
        {
            Assert.False(VesselId.Empty.IsValid);
            Assert.False(BerthId.Empty.IsValid);
            Assert.False(ContractId.Empty.IsValid);
            Assert.False(TileId.Empty.IsValid);
            Assert.False(DefinitionId.Empty.IsValid);
        }

        [Fact]
        public void NonZero_Ids_AreValid()
        {
            Assert.True(new VesselId(1).IsValid);
        }

        [Fact]
        public void Ids_AreDistinctTypes_ButEqualByValue()
        {
            var a = new VesselId(42);
            var b = new VesselId(42);
            var c = new VesselId(43);
            Assert.Equal(a, b);
            Assert.NotEqual(a, c);
        }

        [Fact]
        public void VesselId_CompareTo_OrdersByValue()
        {
            Assert.True(new VesselId(1).CompareTo(new VesselId(2)) < 0);
            Assert.True(new VesselId(2).CompareTo(new VesselId(1)) > 0);
            Assert.Equal(0, new VesselId(5).CompareTo(new VesselId(5)));
        }

        [Fact]
        public void TileAddress_ToTileId_IsDeterministic()
        {
            var address = new TileAddress(1, 7, 0, 3, 4);
            var idA = address.ToTileId();
            var idB = address.ToTileId();
            Assert.Equal(idA, idB);
            Assert.True(idA.IsValid);
        }

        [Fact]
        public void TileAddress_ToTileId_DiffersForDifferentAddresses()
        {
            var a = new TileAddress(1, 7, 0, 3, 4).ToTileId();
            var b = new TileAddress(1, 7, 0, 3, 5).ToTileId();
            var c = new TileAddress(1, 7, 0, 4, 4).ToTileId();
            var d = new TileAddress(1, 8, 0, 3, 4).ToTileId();
            Assert.NotEqual(a, b);
            Assert.NotEqual(a, c);
            Assert.NotEqual(a, d);
        }
    }
}
