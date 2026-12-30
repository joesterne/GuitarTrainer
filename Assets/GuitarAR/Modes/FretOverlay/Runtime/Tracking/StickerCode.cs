namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// The printed stickers: a black square, six cells wide, holding a 4 by 4 pattern. Bit
    /// row * 4 + column is set where the cell is white, counting from the top left.
    /// </summary>
    public static class StickerCode
    {
        /// <summary>Width of the black square, in metres. The printed sheet uses this size.</summary>
        public const float Size = 0.030f;
        /// <summary>White border that must stay around the black square, in metres.</summary>
        public const float Margin = 0.005f;
        public const int Cells = 6;

        /// <summary>Any two of these differ in at least 6 cells, however they are turned or mirrored.</summary>
        public static readonly ushort[] Codes = { 0x3e8c, 0xbc20, 0x70b5, 0x11d2 };

        public static bool IsWhite(int id, int row, int column) =>
            row > 0 && row < Cells - 1 && column > 0 && column < Cells - 1 &&
            (Codes[id] >> ((row - 1) * 4 + column - 1) & 1) != 0;

        /// <summary>The pattern as it reads after turning the sticker a quarter turn clockwise.</summary>
        public static ushort Turn(ushort code)
        {
            int turned = 0;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    if ((code >> (r * 4 + c) & 1) != 0) turned |= 1 << (c * 4 + 3 - r);
            return (ushort)turned;
        }

        public static ushort Mirror(ushort code)
        {
            int mirrored = 0;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    if ((code >> (r * 4 + c) & 1) != 0) mirrored |= 1 << (r * 4 + 3 - c);
            return (ushort)mirrored;
        }
    }
}
