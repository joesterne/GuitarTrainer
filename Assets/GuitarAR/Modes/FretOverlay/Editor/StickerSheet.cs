using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GuitarAR.Modes.FretOverlay.EditorTools
{
    /// <summary>Writes the stickers as a PDF, because a PDF keeps its real size when printed at 100%.</summary>
    public static class StickerSheet
    {
        const double PointsPerMm = 72 / 25.4;

        public static byte[] Create()
        {
            // Fits on both A4 and US Letter.
            const double width = 210, height = 279;
            var page = new StringBuilder();
            void Text(double x, double y, double size, string s) =>
                page.Append($"BT /F1 {N(size)} Tf {N(x * PointsPerMm)} {N(y * PointsPerMm)} Td ({s}) Tj ET\n");
            void Box(double x, double y, double w, double h) =>
                page.Append($"{N(x * PointsPerMm)} {N(y * PointsPerMm)} {N(w * PointsPerMm)} {N(h * PointsPerMm)} re ");

            Text(20, 255, 18, "Guitar AR Practice: neck stickers");
            string[] lines =
            {
                "1. Print at 100% or \"actual size\", not \"fit to page\", on matt paper or matt sticker paper.",
                "2. Check the line at the bottom: it must be 100 mm long.",
                "3. Cut along the grey lines and keep the white border. Use two or more different stickers.",
                "4. Stick them down flat where you see them while you look at your fretting hand: one on the headstock",
                "    or a small card clipped to it, and one on the body beside the neck joint, turned towards your eyes.",
                "5. Low-tack tape protects the finish. If a sticker is moved, set up again in the app."
            };
            for (int i = 0; i < lines.Length; i++) Text(20, 244 - i * 6, 10.5, lines[i].Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)"));

            const double size = StickerCode.Size * 1000, margin = StickerCode.Margin * 1000, whole = size + 2 * margin;
            for (int copy = 0; copy < 2; copy++)
                for (int id = 0; id < StickerCode.Codes.Length; id++)
                {
                    double x = 20 + id * (whole + 3.3), y = 150 - copy * 60;
                    page.Append("0.7 G 0.4 w ");
                    Box(x, y, whole, whole);
                    page.Append("S\n0 g ");
                    double cell = size / StickerCode.Cells;
                    // One black square with white cells on top leaves no hairlines between cells.
                    Box(x + margin, y + margin, size, size);
                    page.Append("f\n1 g ");
                    for (int row = 0; row < StickerCode.Cells; row++)
                        for (int column = 0; column < StickerCode.Cells; column++)
                            if (StickerCode.IsWhite(id, row, column))
                                Box(x + margin + column * cell, y + margin + (StickerCode.Cells - 1 - row) * cell, cell, cell);
                    page.Append("f\n0 g ");
                    Text(x + whole / 2 - 8, y - 5, 9, $"Sticker {id + 1}");
                }

            page.Append("0 G 0.6 w ");
            page.Append($"{N(20 * PointsPerMm)} {N(50 * PointsPerMm)} m {N(120 * PointsPerMm)} {N(50 * PointsPerMm)} l ");
            foreach (double x in new[] { 20.0, 120.0 })
                page.Append($"{N(x * PointsPerMm)} {N(47 * PointsPerMm)} m {N(x * PointsPerMm)} {N(53 * PointsPerMm)} l ");
            page.Append("S\n");
            Text(56, 43, 10, "exactly 100 mm");

            string content = page.ToString();
            var parts = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R /ViewerPreferences << /PrintScaling /None >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(width * PointsPerMm)} {N(height * PointsPerMm)}] " +
                "/Contents 4 0 R /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>",
                $"<< /Length {content.Length} >>\nstream\n{content}endstream"
            };
            var pdf = new StringBuilder("%PDF-1.4\n");
            var offsets = new List<int>();
            for (int i = 0; i < parts.Count; i++)
            {
                offsets.Add(pdf.Length);
                pdf.Append($"{i + 1} 0 obj\n{parts[i]}\nendobj\n");
            }
            int table = pdf.Length;
            pdf.Append($"xref\n0 {parts.Count + 1}\n0000000000 65535 f \n");
            foreach (int offset in offsets) pdf.Append(offset.ToString("D10")).Append(" 00000 n \n");
            pdf.Append($"trailer\n<< /Size {parts.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
            return Encoding.ASCII.GetBytes(pdf.ToString());
        }

        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
