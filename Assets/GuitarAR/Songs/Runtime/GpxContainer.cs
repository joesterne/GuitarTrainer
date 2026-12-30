using System;
using System.Collections.Generic;
using System.Text;

namespace GuitarAR.Songs
{
    /// <summary>The small packed file system that Guitar Pro 6 wraps its music in.</summary>
    static class GpxContainer
    {
        const int SectorSize = 0x1000;

        public static byte[] ReadFile(byte[] data, string name)
        {
            if (data[3] == 'Z') data = Unpack(data);
            // The first four bytes are the header. Sector 0 follows it.
            var disk = new byte[data.Length - 4];
            Array.Copy(data, 4, disk, 0, disk.Length);

            for (int offset = SectorSize; offset + 0x98 <= disk.Length; offset += SectorSize)
            {
                if (BitConverter.ToInt32(disk, offset) != 2) continue; // 2 marks a file.
                string found = Encoding.ASCII.GetString(disk, offset + 4, 127);
                int end = found.IndexOf('\0');
                if (end >= 0) found = found.Substring(0, end);
                if (found != name) continue;

                int size = BitConverter.ToInt32(disk, offset + 0x8C), copied = 0;
                if (size < 0 || size > disk.Length) break;
                var result = new byte[size];
                for (int pointer = offset + 0x94; copied < size; pointer += 4)
                {
                    int sector = BitConverter.ToInt32(disk, pointer);
                    if (sector <= 0) break;
                    int from = checked(sector * SectorSize), count = Math.Min(Math.Min(SectorSize, size - copied), disk.Length - from);
                    Array.Copy(disk, from, result, copied, count);
                    copied += count;
                }
                return result;
            }
            throw new SongImportException("This Guitar Pro 6 file is damaged and can't be read.");
        }

        /// <summary>Undoes the compression. The result starts with the header "BCFS".</summary>
        static byte[] Unpack(byte[] data)
        {
            int length = BitConverter.ToInt32(data, 4);
            if (length < 0 || length > SongImporter.MaxBytes) throw new SongImportException("This file is too large to be a song.");
            var output = new List<byte>(length);
            int bit = 8 * 8, end = data.Length * 8;

            int Next()
            {
                int value = data[bit >> 3] >> (7 - (bit & 7)) & 1;
                bit++;
                return value;
            }
            int Bits(int count)
            {
                int value = 0;
                for (int i = 0; i < count; i++) value = value << 1 | Next();
                return value;
            }
            int Reversed(int count)
            {
                int value = 0;
                for (int i = 0; i < count; i++) value |= Next() << i;
                return value;
            }

            // The last block may be cut short by padding.
            while (output.Count < length && bit + 3 <= end)
            {
                if (Next() == 1)
                {
                    if (bit + 4 > end) break;
                    int size = Bits(4);
                    if (bit + 2 * size > end) break;
                    int back = Reversed(size), count = Math.Min(back, Reversed(size)), from = output.Count - back;
                    if (from < 0) throw new SongImportException("This Guitar Pro 6 file is damaged and can't be read.");
                    for (int i = 0; i < count; i++) output.Add(output[from + i]);
                }
                else
                {
                    int count = Reversed(2);
                    for (int i = 0; i < count && bit + 8 <= end; i++) output.Add((byte)Bits(8));
                }
            }
            return output.ToArray();
        }
    }
}
