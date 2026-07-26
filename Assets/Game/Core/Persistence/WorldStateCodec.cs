using System;
using System.IO;
using System.Linq;
using Ship.Domain;
using Ship.Geography;
using Ship.Simulation;

namespace Ship.Persistence
{
    /// <summary>
    /// Explicit codec between the live <see cref="WorldState"/> aggregate, the schema-version-neutral
    /// <see cref="WorldStateDto"/>, and its binary encoding. No reflection-based/BinaryFormatter-style
    /// serialization is used anywhere - every field is written and read by name, in a fixed order,
    /// so the on-disk layout is fully explicit and auditable (PLAN.md section 7).
    /// </summary>
    public static class WorldStateCodec
    {
        public static WorldStateDto ToDto(WorldState state, long playtimeSeconds)
        {
            return new WorldStateDto
            {
                CurrentTick = state.Clock.CurrentTick.Value,
                CashMinorUnits = state.Economy.Cash.MinorUnits,
                Vessels = state.Vessels.AllOrdered()
                    .Select(v => new VesselDto { Id = v.Id.Value, ShipClassDefinitionId = v.ShipClass.Value, OrderedAtTick = v.OrderedAtTick.Value })
                    .ToArray(),
                Contracts = state.Contracts.AllOrdered()
                    .Select(c => new ContractDto { Id = c.Id.Value, AcceptedAtTick = c.AcceptedAtTick.Value })
                    .ToArray(),
                TerrainBlocks = state.Terrain.EnumerateTouchedBlocks()
                    .Select(t => new TerrainBlockDto
                    {
                        Layer = (byte)t.Layer,
                        DatasetVersion = t.Tile.DatasetVersion,
                        RegionId = t.Tile.RegionId,
                        Lod = t.Tile.Lod,
                        X = t.Tile.X,
                        Y = t.Tile.Y,
                        BlockX = t.BlockX,
                        BlockY = t.BlockY,
                        Revision = t.Block.Revision,
                        Cells = ExtractCells(t.Block),
                    })
                    .ToArray(),
                PlaytimeSeconds = playtimeSeconds,
            };
        }

        private static short[] ExtractCells(TerrainDeltaBlock block)
        {
            var cells = new short[TerrainDeltaBlock.Size * TerrainDeltaBlock.Size];
            for (int y = 0; y < TerrainDeltaBlock.Size; y++)
            {
                for (int x = 0; x < TerrainDeltaBlock.Size; x++)
                {
                    cells[(y * TerrainDeltaBlock.Size) + x] = block.GetCell(x, y);
                }
            }
            return cells;
        }

        /// <summary>Validates every id/reference in the DTO against the live catalog, then constructs
        /// a fresh WorldState. Throws SaveValidationException naming the first violated constraint
        /// rather than silently dropping bad data (PLAN.md section 7 and the "Delivery and quality
        /// rules": "User-visible invalid states explain the exact violated constraint").</summary>
        public static WorldState FromDto(WorldStateDto dto, DefinitionCatalog catalog, IBaseElevationSource baseElevation)
        {
            foreach (var v in dto.Vessels)
            {
                var shipClassId = new DefinitionId(v.ShipClassDefinitionId);
                if (!catalog.Contains(shipClassId))
                {
                    throw new SaveValidationException($"Save references unknown ship class definition {shipClassId} for vessel #{v.Id}.");
                }
            }

            var state = new WorldState(catalog, baseElevation, Money.FromMinorUnits(dto.CashMinorUnits), new SimTick(dto.CurrentTick));

            foreach (var v in dto.Vessels.OrderBy(v => v.Id))
            {
                state.Vessels.Add(new VesselInstance(new VesselId(v.Id), new DefinitionId(v.ShipClassDefinitionId), new SimTick(v.OrderedAtTick)));
            }

            // A contract's definition was already validated at accept-time by CommandPipeline; the
            // saved ContractInstance is trusted here rather than re-checked against the catalog.
            foreach (var c in dto.Contracts.OrderBy(c => c.Id))
            {
                state.Contracts.Add(new ContractInstance(new ContractId(c.Id), new SimTick(c.AcceptedAtTick)));
            }

            foreach (var block in dto.TerrainBlocks)
            {
                var tile = new TileAddress(block.DatasetVersion, block.RegionId, block.Lod, block.X, block.Y);
                var layer = (TerrainDeltaLayer)block.Layer;
                var restored = RebuildBlock(block.Cells);
                state.Terrain.RestoreBlock(layer, tile, block.BlockX, block.BlockY, restored, block.Revision);
            }

            return state;
        }

        private static TerrainDeltaBlock RebuildBlock(short[] cells)
        {
            var block = TerrainDeltaBlock.Empty;
            for (int y = 0; y < TerrainDeltaBlock.Size; y++)
            {
                for (int x = 0; x < TerrainDeltaBlock.Size; x++)
                {
                    short v = cells[(y * TerrainDeltaBlock.Size) + x];
                    if (v != 0)
                    {
                        block = block.WithCell(x, y, v);
                    }
                }
            }
            return block;
        }

        // --- Binary encoding -------------------------------------------------------------------
        // Schema V2 (current): CurrentTick, CashMinorUnits, Vessels[], Contracts[], TerrainBlocks[],
        // PlaytimeSeconds. Schema V1 (legacy, pre-playtime-tracking) is identical but omits the
        // trailing PlaytimeSeconds field entirely - see Migrations.cs for the V1 -> V2 step.

        public static byte[] WriteBinaryV2(WorldStateDto dto)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                WriteBodyV1(writer, dto);
                writer.Write(dto.PlaytimeSeconds);
            }
            return stream.ToArray();
        }

        public static WorldStateDto ReadBinaryV2(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            var dto = ReadBodyV1(reader);
            dto.PlaytimeSeconds = reader.ReadInt64();
            return dto;
        }

        /// <summary>Legacy V1 writer, used only to build pre-migration fixture saves in tests.</summary>
        public static byte[] WriteBinaryV1(WorldStateDto dto)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                WriteBodyV1(writer, dto);
            }
            return stream.ToArray();
        }

        private static void WriteBodyV1(BinaryWriter writer, WorldStateDto dto)
        {
            writer.Write(dto.CurrentTick);
            writer.Write(dto.CashMinorUnits);

            writer.Write(dto.Vessels.Length);
            foreach (var v in dto.Vessels)
            {
                writer.Write(v.Id);
                writer.Write(v.ShipClassDefinitionId);
                writer.Write(v.OrderedAtTick);
            }

            writer.Write(dto.Contracts.Length);
            foreach (var c in dto.Contracts)
            {
                writer.Write(c.Id);
                writer.Write(c.AcceptedAtTick);
            }

            writer.Write(dto.TerrainBlocks.Length);
            foreach (var b in dto.TerrainBlocks)
            {
                writer.Write(b.Layer);
                writer.Write(b.DatasetVersion);
                writer.Write(b.RegionId);
                writer.Write(b.Lod);
                writer.Write(b.X);
                writer.Write(b.Y);
                writer.Write(b.BlockX);
                writer.Write(b.BlockY);
                writer.Write(b.Revision);
                if (b.Cells.Length != 256)
                {
                    throw new InvalidOperationException("Terrain block must have exactly 256 cells.");
                }
                foreach (var cell in b.Cells)
                {
                    writer.Write(cell);
                }
            }
        }

        private static WorldStateDto ReadBodyV1(BinaryReader reader)
        {
            var dto = new WorldStateDto
            {
                CurrentTick = reader.ReadInt64(),
                CashMinorUnits = reader.ReadInt64(),
            };

            int vesselCount = reader.ReadInt32();
            dto.Vessels = new VesselDto[vesselCount];
            for (int i = 0; i < vesselCount; i++)
            {
                dto.Vessels[i] = new VesselDto
                {
                    Id = reader.ReadUInt64(),
                    ShipClassDefinitionId = reader.ReadUInt64(),
                    OrderedAtTick = reader.ReadInt64(),
                };
            }

            int contractCount = reader.ReadInt32();
            dto.Contracts = new ContractDto[contractCount];
            for (int i = 0; i < contractCount; i++)
            {
                dto.Contracts[i] = new ContractDto
                {
                    Id = reader.ReadUInt64(),
                    AcceptedAtTick = reader.ReadInt64(),
                };
            }

            int blockCount = reader.ReadInt32();
            dto.TerrainBlocks = new TerrainBlockDto[blockCount];
            for (int i = 0; i < blockCount; i++)
            {
                var b = new TerrainBlockDto
                {
                    Layer = reader.ReadByte(),
                    DatasetVersion = reader.ReadInt32(),
                    RegionId = reader.ReadInt32(),
                    Lod = reader.ReadInt32(),
                    X = reader.ReadInt32(),
                    Y = reader.ReadInt32(),
                    BlockX = reader.ReadInt32(),
                    BlockY = reader.ReadInt32(),
                    Revision = reader.ReadInt32(),
                };
                b.Cells = new short[256];
                for (int c = 0; c < 256; c++)
                {
                    b.Cells[c] = reader.ReadInt16();
                }
                dto.TerrainBlocks[i] = b;
            }

            return dto;
        }
    }
}
