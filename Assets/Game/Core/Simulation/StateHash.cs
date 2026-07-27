using System.Security.Cryptography;
using Ship.Domain;

namespace Ship.Simulation
{
    /// <summary>
    /// Canonical state-hash function used by determinism tests (PLAN.md section 3: "Cross-platform
    /// tests require the same decisions, event order, inventories, cash, and quantized spatial
    /// state"). Every field is visited in a fixed, sorted order so the hash never depends on
    /// dictionary iteration order, insertion order, or how many ticks were batched into a single
    /// AdvanceTicks call. Only integer/quantized authoritative fields are included - visual
    /// floating-point presentation state is explicitly out of scope and would never be hashed here.
    /// </summary>
    public static class StateHash
    {
        public static string Compute(WorldState state)
        {
            using var stream = new System.IO.MemoryStream();
            using (var writer = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(state.Clock.CurrentTick.Value);
                writer.Write(state.Economy.Cash.MinorUnits);

                foreach (var vessel in state.Vessels.AllOrdered())
                {
                    writer.Write((byte)1); // record marker
                    writer.Write(vessel.Id.Value);
                    writer.Write(vessel.ShipClass.Value);
                    writer.Write(vessel.OrderedAtTick.Value);
                }
                writer.Write((byte)0); // vessels terminator

                foreach (var contract in state.Contracts.AllOrdered())
                {
                    writer.Write((byte)1);
                    writer.Write(contract.Id.Value);
                    writer.Write(contract.AcceptedAtTick.Value);
                }
                writer.Write((byte)0); // contracts terminator

                writer.Write(state.Terrain.ComputeFingerprint());
            }

            // SHA256.HashData and Convert.ToHexString are .NET 5+ and absent from the
            // netstandard2.1 profile Unity compiles against (see ADR-0003). The instance
            // API and the manual hex loop below are available everywhere and produce
            // byte-for-byte identical output.
            using (var sha = SHA256.Create())
            {
                byte[] hashBytes = sha.ComputeHash(stream.ToArray());
                return ToUpperHex(hashBytes);
            }
        }

        /// <summary>
        /// Uppercase hex, matching <c>Convert.ToHexString</c> exactly so hashes remain
        /// comparable with any recorded before this code was made Unity-compatible.
        /// </summary>
        private static string ToUpperHex(byte[] bytes)
        {
            const string Digits = "0123456789ABCDEF";
            var chars = new char[bytes.Length * 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                chars[i * 2] = Digits[bytes[i] >> 4];
                chars[(i * 2) + 1] = Digits[bytes[i] & 0xF];
            }
            return new string(chars);
        }
    }
}
