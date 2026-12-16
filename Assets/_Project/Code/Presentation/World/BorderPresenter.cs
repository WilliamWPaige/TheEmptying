using System.Collections.Generic;
using TheEmptying.Modules.Map;
using UnityEngine;
using UnityEngine.Rendering;

namespace TheEmptying.Presentation.World
{
    /// <summary>
    /// R30: PLACEHOLDER looks for the section borders - a low grey-brown
    /// box for the mountains, a thin blue box (a band, really) for the
    /// river, a translucent green box for the barrier and a dark box for
    /// the cliff, one box per border band per chunk, drawn and pooled
    /// chunk by chunk exactly like WorldMapView's ground tiles and
    /// TemporaryChunkDecorations. A stand-in until the real terrain
    /// exists; delete this whole class then.
    /// </summary>
    public sealed class BorderPresenter
    {
        private const float MountainsHeightMeters = 3f;
        private const float RiverHeightMeters = 0.08f;
        private const float BarrierHeightMeters = 4f;
        private const float CliffHeightMeters = 6f;

        private MapModule _mapModule;
        private readonly FloatingOrigin _floatingOrigin;
        private readonly Transform _root;
        private readonly Mesh _boxMesh;
        private readonly Dictionary<MapRegion, Material> _materialsByRegion;

        private readonly Dictionary<ChunkCoord, List<GameObject>> _activeByChunk = new Dictionary<ChunkCoord, List<GameObject>>();
        private readonly Stack<GameObject> _pool = new Stack<GameObject>();

        public BorderPresenter(MapModule mapModule, FloatingOrigin floatingOrigin)
        {
            _mapModule = mapModule;
            _floatingOrigin = floatingOrigin;

            _root = new GameObject("Section Borders (TEMPORARY, R30)").transform;
            _floatingOrigin.Shifted += delta => _root.position -= delta;

            _boxMesh = BuildUnitBoxMesh();
            _materialsByRegion = BuildMaterials();
        }

        /// <summary>After a load, the simulation (and its MapModule) is a new instance; every band goes back to its pool.</summary>
        public void Rebind(MapModule mapModule)
        {
            _mapModule = mapModule;

            foreach (ChunkCoord coord in new List<ChunkCoord>(_activeByChunk.Keys))
            {
                HideChunk(coord);
            }
        }

        public void ShowChunk(ChunkCoord coord)
        {
            if (_activeByChunk.ContainsKey(coord))
            {
                return;
            }

            (double originX, double originZ) = _mapModule.ChunkOrigin(coord);
            double chunkSize = _mapModule.ChunkSizeMeters;

            IReadOnlyList<(MapRegion Region, double MinX, double MinZ, double MaxX, double MaxZ)> bands =
                _mapModule.Layout.BorderBandsInRect(originX, originZ, originX + chunkSize, originZ + chunkSize);

            var instances = new List<GameObject>(bands.Count);
            foreach ((MapRegion region, double minX, double minZ, double maxX, double maxZ) in bands)
            {
                GameObject instance = Spawn();
                instance.GetComponent<MeshRenderer>().sharedMaterial = _materialsByRegion[region];
                instance.transform.localScale = new Vector3((float)(maxX - minX), HeightMetersFor(region), (float)(maxZ - minZ));

                var worldOrigin = new Vector3((float)minX, 0f, (float)minZ);
                instance.transform.position = _floatingOrigin.WorldToRender(worldOrigin);
                instance.SetActive(true);
                instances.Add(instance);
            }

            _activeByChunk[coord] = instances;
        }

        public void HideChunk(ChunkCoord coord)
        {
            if (!_activeByChunk.TryGetValue(coord, out List<GameObject> instances))
            {
                return;
            }

            foreach (GameObject instance in instances)
            {
                instance.SetActive(false);
                _pool.Push(instance);
            }

            _activeByChunk.Remove(coord);
        }

        private GameObject Spawn()
        {
            if (_pool.Count > 0)
            {
                return _pool.Pop();
            }

            var instance = new GameObject("Border Band");
            instance.transform.SetParent(_root, worldPositionStays: true);

            var meshFilter = instance.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = _boxMesh;

            var meshRenderer = instance.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;

            return instance;
        }

        private static float HeightMetersFor(MapRegion region)
        {
            return region switch
            {
                MapRegion.BorderMountains => MountainsHeightMeters,
                MapRegion.BorderRiver => RiverHeightMeters,
                MapRegion.BorderBarrier => BarrierHeightMeters,
                MapRegion.BorderCliff => CliffHeightMeters,
                _ => 0f
            };
        }

        /// <summary>A corner-pivot unit cube, (0,0,0) to (1,1,1) - scaled by transform.localScale to any band's width/height/depth and positioned at its own (minX, 0, minZ) world corner, the same corner-pivot convention WorldMapView's ground tile mesh uses.</summary>
        private static Mesh BuildUnitBoxMesh()
        {
            var mesh = new Mesh { name = "BorderBandBoxMesh" };

            var vertices = new[]
            {
                new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1),
                new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 1, 1), new Vector3(0, 1, 1)
            };

            var triangles = new[]
            {
                0, 2, 1, 0, 3, 2, // bottom
                4, 5, 6, 4, 6, 7, // top
                0, 1, 5, 0, 5, 4, // -Z side
                2, 3, 7, 2, 7, 6, // +Z side
                1, 2, 6, 1, 6, 5, // +X side
                3, 0, 4, 3, 4, 7 // -X side
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            return mesh;
        }

        private static Dictionary<MapRegion, Material> BuildMaterials()
        {
            return new Dictionary<MapRegion, Material>
            {
                [MapRegion.BorderMountains] = BuildOpaqueMaterial("BorderMountainsMaterial", new Color(0.45f, 0.38f, 0.32f)),
                [MapRegion.BorderRiver] = BuildOpaqueMaterial("BorderRiverMaterial", new Color(0.20f, 0.45f, 0.75f)),
                [MapRegion.BorderBarrier] = BuildTransparentMaterial("BorderBarrierMaterial", new Color(0.30f, 0.90f, 0.45f, 0.4f)),
                [MapRegion.BorderCliff] = BuildOpaqueMaterial("BorderCliffMaterial", new Color(0.12f, 0.12f, 0.14f))
            };
        }

        private static Material BuildOpaqueMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            return new Material(shader) { name = name, color = color };
        }

        /// <summary>The barrier's translucent wall - same URP script recipe WorldSelection/ZoneVisual uses to toggle a Lit/Unlit material's Surface Type to Transparent.</summary>
        private static Material BuildTransparentMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            var material = new Material(shader) { name = name };

            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.DisableKeyword("_ALPHATEST_ON");
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }
            else
            {
                material.color = color;
            }

            return material;
        }
    }
}
