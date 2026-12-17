using System;

namespace TheEmptying.Modules.Map
{
    /// <summary>TEMPORARY (R6b): one random tree or stone placed in a chunk when it was first created.</summary>
    public readonly struct ChunkPlacement : IEquatable<ChunkPlacement>
    {
        public PlacementKind Kind { get; }
        public CellCoord Cell { get; }

        public ChunkPlacement(PlacementKind kind, CellCoord cell)
        {
            Kind = kind;
            Cell = cell;
        }

        /// <summary>R31: identity for the fog ghost tracker (TemporaryChunkDecorations) - two placements of the same kind at the same cell are the same placement.</summary>
        public bool Equals(ChunkPlacement other) => Kind == other.Kind && Cell.Equals(other.Cell);
        public override bool Equals(object obj) => obj is ChunkPlacement other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)Kind * 397) ^ Cell.GetHashCode();
            }
        }

        public static bool operator ==(ChunkPlacement a, ChunkPlacement b) => a.Equals(b);
        public static bool operator !=(ChunkPlacement a, ChunkPlacement b) => !a.Equals(b);
    }
}
