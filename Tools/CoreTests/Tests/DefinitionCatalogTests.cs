using System;
using Ship.CoreTests.Framework;
using Ship.Domain;

namespace Ship.CoreTests.Tests
{
    public sealed class DefinitionCatalogTests
    {
        private static ShipClassDefinition Ship(ulong id, string code) =>
            new(new DefinitionId(id), code, 1, new Mass(1000), new Volume(2000), Money.FromMinorUnits(3000));

        [Fact]
        public void ContentVersionHash_IsIndependentOfConstructionOrder()
        {
            var a = Ship(1, "a");
            var b = Ship(2, "b");
            var catalog1 = new DefinitionCatalog(new DefinitionBase[] { a, b });
            var catalog2 = new DefinitionCatalog(new DefinitionBase[] { b, a });
            Assert.Equal(catalog1.ContentVersionHash, catalog2.ContentVersionHash);
        }

        [Fact]
        public void ContentVersionHash_ChangesWhenADefinitionChanges()
        {
            var catalog1 = new DefinitionCatalog(new DefinitionBase[] { Ship(1, "a") });
            var changed = new ShipClassDefinition(new DefinitionId(1), "a", 1, new Mass(9999), new Volume(2000), Money.FromMinorUnits(3000));
            var catalog2 = new DefinitionCatalog(new DefinitionBase[] { changed });
            Assert.NotEqual(catalog1.ContentVersionHash, catalog2.ContentVersionHash);
        }

        [Fact]
        public void DuplicateDefinitionId_Throws()
        {
            Assert.Throws<ArgumentException>(() =>
            {
                var _ = new DefinitionCatalog(new DefinitionBase[] { Ship(1, "a"), Ship(1, "b") });
            });
        }

        [Fact]
        public void ZeroDefinitionId_Throws()
        {
            Assert.Throws<ArgumentException>(() =>
            {
                var _ = new DefinitionCatalog(new DefinitionBase[] { Ship(0, "invalid") });
            });
        }

        [Fact]
        public void TryGet_WrongDefinitionType_ReturnsFalse()
        {
            var contractId = new DefinitionId(500);
            var catalog = new DefinitionCatalog(new DefinitionBase[]
            {
                new ContractDefinition(contractId, "c", 1, Money.FromMinorUnits(100), new Mass(50)),
            });

            Assert.False(catalog.TryGet<ShipClassDefinition>(contractId, out _));
            Assert.True(catalog.TryGet<ContractDefinition>(contractId, out _));
        }

        [Fact]
        public void TryGet_MissingId_ReturnsFalse()
        {
            var catalog = new DefinitionCatalog(Array.Empty<DefinitionBase>());
            Assert.False(catalog.TryGet<ShipClassDefinition>(new DefinitionId(1), out _));
        }
    }
}
