using System.Collections.Generic;

namespace GuitarAR.Modes.FretOverlay
{
    public enum GuitarKind { Acoustic, Classical, DoubleCutElectric, SingleCutElectric }

    /// <summary>
    /// A type of guitar to choose from. Its usual neck measurements decide where notes land on the real guitar,
    /// so this matters on the headset too, not only for the drawn guitar in the editor.
    /// </summary>
    public sealed class GuitarStyle
    {
        public readonly GuitarKind Kind;
        public readonly string Name;
        readonly GuitarNeckShape _neck;

        GuitarStyle(GuitarKind kind, string name, float scaleLength, float spreadAtNut, float spreadAtBridge, int frets)
        {
            Kind = kind;
            Name = name;
            _neck = new GuitarNeckShape
            {
                ScaleLength = scaleLength, StringSpreadAtNut = spreadAtNut, StringSpreadAtBridge = spreadAtBridge, StringCount = 6, FretCount = frets
            };
        }

        /// <summary>In the order of <see cref="GuitarKind"/>, which is also how the choice is saved.</summary>
        public static readonly IReadOnlyList<GuitarStyle> All = new[]
        {
            new GuitarStyle(GuitarKind.Acoustic, "Acoustic", 0.648f, 0.036f, 0.054f, 20),
            new GuitarStyle(GuitarKind.Classical, "Classical", 0.650f, 0.043f, 0.058f, 19),
            new GuitarStyle(GuitarKind.DoubleCutElectric, "Electric, double cut", 0.648f, 0.035f, 0.052f, 22),
            new GuitarStyle(GuitarKind.SingleCutElectric, "Electric, single cut", 0.628f, 0.035f, 0.050f, 22)
        };

        public static GuitarStyle Get(int index) => All[index >= 0 && index < All.Count ? index : 0];

        public GuitarNeckShape Neck(bool leftHanded)
        {
            GuitarNeckShape neck = _neck;
            neck.LeftHanded = leftHanded;
            return neck;
        }
    }
}
