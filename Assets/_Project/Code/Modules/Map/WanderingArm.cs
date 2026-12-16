using System;
using System.Collections.Generic;
using TheEmptying.Core.Randomness;

namespace TheEmptying.Modules.Map
{
    /// <summary>
    /// R30: one arm of the section cross - a lateral offset that wanders a
    /// little (a handful of bends, deterministic from the seed) as it runs
    /// from the cross's center (offset always 0, so every arm meets there
    /// exactly) out to the map edge. A piecewise-linear function of the
    /// arm's own axis (world Z for the top/bottom arms, world X for the
    /// left/right arms): OffsetAt reads it at one point, OffsetRange reads
    /// the min and max it reaches over a span - used to find exactly where
    /// this arm's border band crosses a given chunk.
    /// </summary>
    public sealed class WanderingArm
    {
        private readonly (double Axis, double Offset)[] _points;

        public double AxisLow { get; }
        public double AxisHigh { get; }

        public WanderingArm(double centerAxis, double edgeAxis, int bendCount, double wanderMeters, SimRandom random)
        {
            int pointCount = Math.Max(bendCount, 0) + 2;
            var points = new (double Axis, double Offset)[pointCount];

            for (int i = 0; i < pointCount; i++)
            {
                double t = pointCount == 1 ? 0 : (double)i / (pointCount - 1);
                double axis = centerAxis + (edgeAxis - centerAxis) * t;
                double offset = i == 0 ? 0 : (random.NextFloat() * 2 - 1) * wanderMeters;
                points[i] = (axis, offset);
            }

            Array.Sort(points, (a, b) => a.Axis.CompareTo(b.Axis));
            _points = points;

            AxisLow = Math.Min(centerAxis, edgeAxis);
            AxisHigh = Math.Max(centerAxis, edgeAxis);
        }

        /// <summary>The arm's lateral offset at this exact axis value, clamped to the arm's own span and linearly interpolated between its bend points.</summary>
        public double OffsetAt(double axis)
        {
            double clamped = Math.Clamp(axis, AxisLow, AxisHigh);

            for (int i = 0; i < _points.Length - 1; i++)
            {
                (double axisA, double offsetA) = _points[i];
                (double axisB, double offsetB) = _points[i + 1];

                if (clamped >= axisA && clamped <= axisB)
                {
                    if (axisB <= axisA)
                    {
                        return offsetA;
                    }

                    double t = (clamped - axisA) / (axisB - axisA);
                    return offsetA + (offsetB - offsetA) * t;
                }
            }

            return _points[_points.Length - 1].Offset;
        }

        /// <summary>
        /// The lowest and highest offset this arm reaches over [axisA, axisB] (order doesn't matter), clipped
        /// to the arm's own span first. Exact, not sampled: a piecewise-linear function's extremes over a span
        /// can only occur at that span's own ends or at one of its bend points, so checking just those suffices.
        /// </summary>
        public (double Min, double Max) OffsetRange(double axisA, double axisB)
        {
            double lo = Math.Clamp(Math.Min(axisA, axisB), AxisLow, AxisHigh);
            double hi = Math.Clamp(Math.Max(axisA, axisB), AxisLow, AxisHigh);

            double min = Math.Min(OffsetAt(lo), OffsetAt(hi));
            double max = Math.Max(OffsetAt(lo), OffsetAt(hi));

            foreach ((double axis, double offset) in _points)
            {
                if (axis > lo && axis < hi)
                {
                    min = Math.Min(min, offset);
                    max = Math.Max(max, offset);
                }
            }

            return (min, max);
        }
    }
}
