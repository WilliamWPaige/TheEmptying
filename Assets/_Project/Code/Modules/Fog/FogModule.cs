using System;
using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Scheduling;
using TheEmptying.Modules.Map;

namespace TheEmptying.Modules.Fog
{
    /// <summary>
    /// R31: fog of war - a grid of squares (placeholder setting.fog.square_size_meters
    /// across) that are Unexplored, Explored (seen before, not in sight now)
    /// or Visible (in someone's sight now). Explored is permanent once set;
    /// Visible is recomputed periodically from whoever is currently looking.
    /// Depends only on Map, never People directly - a person's sight feeds in
    /// through SightSourceProvider, a delegate GameBootstrap's ModuleCatalog
    /// wires up after both this and PeopleModule exist, so Fog and People
    /// never need to depend on each other and no cycle is possible (People
    /// already depends on Zones, and Zones depends on Fog for its paint
    /// check).
    /// </summary>
    public sealed class FogModule : IModule, ISaveableModule
    {
        public const string ModuleId = "module.fog";

        public const string SquareSizeMetersSettingId = "setting.fog.square_size_meters";
        public const string SightRadiusMetersSettingId = "setting.fog.sight_radius_meters";
        public const string StartingRevealRadiusMetersSettingId = "setting.fog.starting_reveal_radius_meters";
        public const string UpdateIntervalTicksSettingId = "setting.fog.update_interval_ticks";

        private const string VisibilitySystemId = "fog.visibility";

        private readonly MapModule _mapModule;
        private readonly HashSet<FogSquareCoord> _explored = new HashSet<FogSquareCoord>();
        private readonly HashSet<FogSquareCoord> _currentlyVisible = new HashSet<FogSquareCoord>();

        private SettingsRegistry _settings;
        private long _lastRecomputedTick = -1;

        /// <summary>Bumped every time Explored or Visible changes - for Presentation to cheaply tell whether its own fog-darkened visuals need refreshing, without diffing the grid itself every frame.</summary>
        public long VisibilityRevision { get; private set; }

        public FogModule(MapModule mapModule)
        {
            _mapModule = mapModule ?? throw new ArgumentNullException(nameof(mapModule));
        }

        public string Id => ModuleId;
        public int Version => 1;
        public int SectionVersion => 1;
        public IReadOnlyList<string> Dependencies { get; } = new[] { MapModule.ModuleId };

        /// <summary>The live square-size setting, for Presentation (the ground's per-chunk fog texture, built at this resolution).</summary>
        public double SquareSizeMeters => _settings.Get(SquareSizeMetersSettingId);

        /// <summary>
        /// Called once per recompute (about every setting.fog.update_interval_ticks)
        /// to get every position currently granting sight - wired by
        /// ModuleCatalog to PeopleModule.People's positions once both
        /// modules exist. Null (no people yet, or the module is being used
        /// without Presentation, as in a data test) means nobody currently
        /// grants sight.
        /// </summary>
        public Func<IEnumerable<(double X, double Z)>> SightSourceProvider { get; set; }

        /// <summary>R31 cheat: shows every square as Visible, regardless of sight, for testing.</summary>
        public bool DebugShowAllVisible { get; set; }

        public void Initialize(ModuleContext context)
        {
            _settings = context.Settings;

            context.RegisterSystem(new FogVisibilitySystem(this), interval: 1, offset: 0, order: 0);

            if (!context.IsLoading)
            {
                (double startX, double startZ) = _mapModule.ComputeSection1StartingPoint();
                RevealCircle(startX, startZ, _settings.Get(StartingRevealRadiusMetersSettingId));
            }
        }

        public void Shutdown()
        {
        }

        /// <summary>The state of whatever square covers this world position.</summary>
        public FogVisibility StateAt(double worldX, double worldZ)
        {
            if (DebugShowAllVisible)
            {
                return FogVisibility.Visible;
            }

            FogSquareCoord square = SquareAt(worldX, worldZ);
            if (_currentlyVisible.Contains(square))
            {
                return FogVisibility.Visible;
            }

            return _explored.Contains(square) ? FogVisibility.Explored : FogVisibility.Unexplored;
        }

        public bool IsUnexplored(double worldX, double worldZ) => StateAt(worldX, worldZ) == FogVisibility.Unexplored;

        /// <summary>For Zones/Construction, who only know a cell on the (finer) map grid - converts to world coordinates first.</summary>
        public bool IsCellUnexplored(CellCoord cell)
        {
            double cellSize = _mapModule.CellSizeMeters;
            return IsUnexplored(cell.X * cellSize, cell.Z * cellSize);
        }

        public FogSquareCoord SquareAt(double worldX, double worldZ)
        {
            double squareSize = _settings.Get(SquareSizeMetersSettingId);
            return new FogSquareCoord((int)Math.Floor(worldX / squareSize), (int)Math.Floor(worldZ / squareSize));
        }

        /// <summary>R31 cheat ("Reveal map"): every square ever worth exploring becomes Explored - does not force anything Visible.</summary>
        public void DebugRevealEverythingExplored()
        {
            double squareSize = _settings.Get(SquareSizeMetersSettingId);
            int squaresX = (int)Math.Ceiling(_mapModule.WorldWidthMeters / squareSize);
            int squaresZ = (int)Math.Ceiling(_mapModule.WorldDepthMeters / squareSize);

            for (int x = 0; x < squaresX; x++)
            {
                for (int z = 0; z < squaresZ; z++)
                {
                    _explored.Add(new FogSquareCoord(x, z));
                }
            }

            VisibilityRevision++;
        }

        /// <summary>R31 cheat ("Reset fog"): back to only the starting view plus whatever people currently see.</summary>
        public void DebugResetFog()
        {
            _explored.Clear();
            _currentlyVisible.Clear();

            (double startX, double startZ) = _mapModule.ComputeSection1StartingPoint();
            RevealCircle(startX, startZ, _settings.Get(StartingRevealRadiusMetersSettingId));
            RecomputeVisibility();
        }

        /// <summary>Recomputes who's currently seen from SightSourceProvider - every square they cover becomes (or stays) Explored and Visible; every square nobody currently covers drops out of Visible (Explored, once set, never clears).</summary>
        public void RecomputeVisibility()
        {
            _currentlyVisible.Clear();
            VisibilityRevision++;

            IEnumerable<(double X, double Z)> sources = SightSourceProvider?.Invoke();
            if (sources == null)
            {
                return;
            }

            double sightRadius = _settings.Get(SightRadiusMetersSettingId);
            foreach ((double x, double z) in sources.ToList())
            {
                RevealCircle(x, z, sightRadius);
            }
        }

        private void RevealCircle(double centerX, double centerZ, double radiusMeters)
        {
            double squareSize = _settings.Get(SquareSizeMetersSettingId);
            FogSquareCoord center = SquareAt(centerX, centerZ);
            int squareSpan = (int)Math.Ceiling(radiusMeters / squareSize) + 1;
            double radiusSquared = radiusMeters * radiusMeters;

            for (int dz = -squareSpan; dz <= squareSpan; dz++)
            {
                for (int dx = -squareSpan; dx <= squareSpan; dx++)
                {
                    var square = new FogSquareCoord(center.X + dx, center.Z + dz);
                    double squareCenterX = (square.X + 0.5) * squareSize;
                    double squareCenterZ = (square.Z + 0.5) * squareSize;
                    double offsetX = squareCenterX - centerX;
                    double offsetZ = squareCenterZ - centerZ;

                    if (offsetX * offsetX + offsetZ * offsetZ > radiusSquared)
                    {
                        continue;
                    }

                    _explored.Add(square);
                    _currentlyVisible.Add(square);
                }
            }

            VisibilityRevision++;
        }

        public void Write(SaveWriter writer)
        {
            writer.WriteInt(_explored.Count);
            foreach (FogSquareCoord square in _explored.OrderBy(s => s.X).ThenBy(s => s.Z))
            {
                writer.WriteInt(square.X);
                writer.WriteInt(square.Z);
            }
        }

        public void Read(SaveReader reader, int savedVersion)
        {
            _explored.Clear();
            _currentlyVisible.Clear();

            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                int x = reader.ReadInt();
                int z = reader.ReadInt();
                _explored.Add(new FogSquareCoord(x, z));
            }

            // Visible is left empty on purpose: Dependencies doesn't guarantee PeopleModule.Read
            // runs before this one, so SightSourceProvider's positions may not be live yet.
            // The next scheduled recompute (within UpdateIntervalTicks) fills it back in.
            _lastRecomputedTick = -1;
        }

        private sealed class FogVisibilitySystem : ISimSystem
        {
            private readonly FogModule _module;

            public FogVisibilitySystem(FogModule module)
            {
                _module = module;
            }

            public string Id => VisibilitySystemId;

            public void Update(long tick)
            {
                long interval = (long)_module._settings.Get(UpdateIntervalTicksSettingId);
                if (interval < 1)
                {
                    interval = 1;
                }

                if (_module._lastRecomputedTick >= 0 && tick - _module._lastRecomputedTick < interval)
                {
                    return;
                }

                _module._lastRecomputedTick = tick;
                _module.RecomputeVisibility();
            }
        }
    }
}
