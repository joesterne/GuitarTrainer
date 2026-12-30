using System;
using System.Collections.Generic;
using GuitarAR.Modes.FretOverlay;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace GuitarAR.Tests
{
    /// <summary>
    /// Draws what a headset camera would see of the stickers: perspective, focus blur, movement during
    /// the exposure, uneven light, sensor noise and a cluttered background. The amounts are guesses,
    /// because nothing has been captured on a real headset yet.
    /// </summary>
    sealed class SimulatedCamera : IDisposable
    {
        public const int Width = 1280, Height = 960;
        public static readonly double2 Focal = 867, Centre = new double2(643, 476);

        public float Blur = 0.8f, Noise = 4f;
        public double Exposure = 0.008;

        public NativeArray<Color32> Image = new NativeArray<Color32>(Width * Height, Allocator.Persistent);
        NativeArray<ushort> _codes = new NativeArray<ushort>(StickerCode.Codes, Allocator.Persistent);
        uint _seed = 1;

        public static CameraView View(Rigid pose) => new CameraView { Pose = pose, Focal = Focal, Centre = Centre };

        /// <param name="stickers">World pose of each sticker as a function of time.</param>
        public void Draw(double time, Func<double, Rigid> camera, IReadOnlyList<(int id, Func<double, Rigid> pose)> stickers)
        {
            using var starts = new NativeArray<double3x3>(stickers.Count, Allocator.TempJob);
            using var ends = new NativeArray<double3x3>(stickers.Count, Allocator.TempJob);
            using var ids = new NativeArray<int>(stickers.Count, Allocator.TempJob);
            NativeArray<double3x3> a = starts, b = ends;
            NativeArray<int> n = ids;
            for (int i = 0; i < stickers.Count; i++)
            {
                a[i] = PixelToSticker(camera(time - Exposure / 2), stickers[i].pose(time - Exposure / 2));
                b[i] = PixelToSticker(camera(time + Exposure / 2), stickers[i].pose(time + Exposure / 2));
                n[i] = stickers[i].id;
            }
            new DrawJob { Image = Image, Starts = a, Ends = b, Ids = n, Codes = _codes, Blur = Blur, Noise = Noise, Seed = _seed++ }
                .Schedule(Height, 16).Complete();
        }

        static double3x3 PixelToSticker(Rigid camera, Rigid sticker)
        {
            Rigid inCamera = camera.Inverse() * sticker;
            var lens = new double3x3(Focal.x, 0, Centre.x, 0, Focal.y, Centre.y, 0, 0, 1);
            return math.inverse(math.mul(lens, new double3x3(inCamera.Rotation.c0, inCamera.Rotation.c1, inCamera.Position)));
        }

        public void Dispose()
        {
            Image.Dispose();
            _codes.Dispose();
        }

        [BurstCompile(CompileSynchronously = true)]
        struct DrawJob : IJobParallelFor
        {
            const int Rays = 24;
            [NativeDisableParallelForRestriction] public NativeArray<Color32> Image;
            [ReadOnly] public NativeArray<double3x3> Starts, Ends;
            [ReadOnly] public NativeArray<int> Ids;
            [ReadOnly] public NativeArray<ushort> Codes;
            public float Blur, Noise;
            public uint Seed;

            public void Execute(int y)
            {
                var random = new Unity.Mathematics.Random(Seed * 7919u + (uint)y * 104729u + 1u);
                for (int x = 0; x < Width; x++)
                {
                    float light = 0;
                    bool near = false;
                    for (int s = 0; s < Ids.Length && !near; s++) near = Hit(s, new double2(x + 0.5, y + 0.5), 0.5, 1.4, out _);
                    int rays = near ? Rays : 1;
                    for (int r = 0; r < rays; r++)
                    {
                        // Box-Muller, for a soft lens. Each ray also samples its own moment of the exposure.
                        float radius = near ? Blur * math.sqrt(-2f * math.log(1f - random.NextFloat())) : 0f;
                        float angle = random.NextFloat() * 2f * math.PI;
                        double2 p = new double2(x + 0.5 + radius * math.cos(angle), y + 0.5 + radius * math.sin(angle));
                        float value = Background(p);
                        for (int s = 0; s < Ids.Length; s++)
                            if (Hit(s, p, (r + 0.5) / rays, 1, out float ink)) value = ink;
                        light += value / rays;
                    }
                    light *= 0.75f + 0.35f * x / Width - 0.15f * y / Height;
                    float grain = Noise * math.sqrt(-2f * math.log(1f - random.NextFloat())) * math.cos(random.NextFloat() * 2f * math.PI);
                    byte g = (byte)math.clamp(light + grain, 0f, 255f);
                    Image[y * Width + x] = new Color32(g, g, g, 255);
                }
            }

            bool Hit(int s, double2 pixel, double moment, double scale, out float ink)
            {
                ink = 0;
                double3 h = math.lerp(math.mul(Starts[s], new double3(pixel, 1)), math.mul(Ends[s], new double3(pixel, 1)), moment);
                if (h.z <= 0) return false;
                double2 p = h.xy / h.z;
                const double half = StickerCode.Size / 2;
                if (math.cmax(math.abs(p)) > (half + StickerCode.Margin) * scale) return false;
                int column = (int)math.floor((p.x + half) / StickerCode.Size * StickerCode.Cells);
                int row = StickerCode.Cells - 1 - (int)math.floor((p.y + half) / StickerCode.Size * StickerCode.Cells);
                bool outside = column < 0 || row < 0 || column >= StickerCode.Cells || row >= StickerCode.Cells;
                bool white = outside || row > 0 && column > 0 && row < 5 && column < 5 &&
                    (Codes[Ids[s]] >> ((row - 1) * 4 + column - 1) & 1) != 0;
                ink = white ? 205f : 38f;
                return true;
            }

            static float Background(double2 p)
            {
                // Overlapping boxes of random brightness, so that there are plenty of false corners.
                int2 cell = (int2)math.floor(p / 46);
                uint hash = math.hash(cell);
                double2 inside = p / 46 - cell;
                float value = 60 + hash % 110;
                if (inside.x > 0.2 && inside.x < 0.75 && inside.y > 0.25 && inside.y < 0.8) value = 40 + (hash >> 8) % 150;
                return value;
            }
        }
    }
}
