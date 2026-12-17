using System;

namespace TheEmptying.Modules.Fog
{
    /// <summary>R31: one square of the fog grid (placeholder setting.fog.square_size_meters across). X/Z match the ground plane's own axes.</summary>
    public readonly struct FogSquareCoord : IEquatable<FogSquareCoord>
    {
        public int X { get; }
        public int Z { get; }

        public FogSquareCoord(int x, int z)
        {
            X = x;
            Z = z;
        }

        public bool Equals(FogSquareCoord other) => X == other.X && Z == other.Z;
        public override bool Equals(object obj) => obj is FogSquareCoord other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (X * 397) ^ Z;
            }
        }

        public static bool operator ==(FogSquareCoord a, FogSquareCoord b) => a.Equals(b);
        public static bool operator !=(FogSquareCoord a, FogSquareCoord b) => !a.Equals(b);

        public override string ToString() => $"({X}, {Z})";
    }
}
