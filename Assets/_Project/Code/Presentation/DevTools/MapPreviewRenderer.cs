using TheEmptying.Modules.Fog;
using TheEmptying.Modules.Map;
using UnityEngine;

namespace TheEmptying.Presentation.DevTools
{
    /// <summary>
    /// R30: draws a SectionLayout as a small top-down texture for the
    /// debug window's Map tab - the four sections in different tints,
    /// each border in its own color, plus the starting site and the
    /// camera's position marked. Reads MapRegion.RegionAt pixel by pixel
    /// (a resolution far coarser than the world's own cells), so it never
    /// needs the real 3D chunk visuals to show a seed that may not even be
    /// the game's own. R31: optionally darkens pixels for fog - only
    /// meaningful for the game's own seed and layout, never a previewed one.
    /// </summary>
    public static class MapPreviewRenderer
    {
        private const int MarkerHalfSizePixels = 2;

        public static Texture2D BuildTexture(SectionLayout layout, int resolution, (double X, double Z) startingSite, (double X, double Z) cameraPosition, FogModule fogModule = null)
        {
            var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, mipChain: false)
            {
                name = "MapPreviewTexture",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };

            var pixels = new Color32[resolution * resolution];

            for (int py = 0; py < resolution; py++)
            {
                // Row 0 is the texture's bottom when displayed (same bottom-up convention as ColorWheelPicker's texture), and world Z = 0 is the map's south/bottom edge (MapCheat's "Corner: SW" is (0,0)) - so row and world Z both increase together, no flip needed.
                double worldZ = (py + 0.5) / resolution * layout.WorldDepthMeters;
                for (int px = 0; px < resolution; px++)
                {
                    double worldX = (px + 0.5) / resolution * layout.WorldWidthMeters;
                    pixels[py * resolution + px] = ColorFor(layout.RegionAt(worldX, worldZ), fogModule, worldX, worldZ);
                }
            }

            PlotMarker(pixels, resolution, layout, startingSite.X, startingSite.Z, new Color32(255, 255, 255, 255));
            PlotMarker(pixels, resolution, layout, cameraPosition.X, cameraPosition.Z, new Color32(255, 230, 0, 255));

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static void PlotMarker(Color32[] pixels, int resolution, SectionLayout layout, double worldX, double worldZ, Color32 color)
        {
            int centerPx = (int)(worldX / layout.WorldWidthMeters * resolution);
            int centerPy = (int)(worldZ / layout.WorldDepthMeters * resolution);

            for (int dy = -MarkerHalfSizePixels; dy <= MarkerHalfSizePixels; dy++)
            {
                int py = centerPy + dy;
                if (py < 0 || py >= resolution)
                {
                    continue;
                }

                for (int dx = -MarkerHalfSizePixels; dx <= MarkerHalfSizePixels; dx++)
                {
                    int px = centerPx + dx;
                    if (px < 0 || px >= resolution)
                    {
                        continue;
                    }

                    pixels[py * resolution + px] = color;
                }
            }
        }

        private static Color32 ColorFor(MapRegion region, FogModule fogModule, double worldX, double worldZ)
        {
            Color32 baseColor = region switch
            {
                MapRegion.Section1 => new Color32(220, 170, 120, 255),
                MapRegion.Section2 => new Color32(140, 200, 190, 255),
                MapRegion.Section3 => new Color32(180, 150, 210, 255),
                MapRegion.Section4 => new Color32(190, 210, 130, 255),
                MapRegion.BorderMountains => new Color32(115, 97, 82, 255),
                MapRegion.BorderRiver => new Color32(51, 115, 191, 255),
                MapRegion.BorderBarrier => new Color32(77, 230, 115, 255),
                MapRegion.BorderCliff => new Color32(31, 31, 36, 255),
                _ => new Color32(0, 0, 0, 255)
            };

            if (fogModule == null)
            {
                return baseColor;
            }

            switch (fogModule.StateAt(worldX, worldZ))
            {
                case FogVisibility.Unexplored:
                    return new Color32(0, 0, 0, 255);
                case FogVisibility.Explored:
                    return new Color32((byte)(baseColor.r * 0.45f), (byte)(baseColor.g * 0.45f), (byte)(baseColor.b * 0.45f), 255);
                default:
                    return baseColor;
            }
        }
    }
}
