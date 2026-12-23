// Reads a zip file held in memory (RFC 1951 for the packed data). The runtime's own DeflateStream depends on a native helper
// DLL of Unity, which may not be there yet when the updater runs, so the few lines this takes are written out here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SpiritIslandKoUpdater
{
    static class Zip
    {
        const int MaxTotal = 256 << 20;   // a broken size field must not eat the memory

        // Every file of the archive by its name, with '/' between folders. Each one is checked against its length and CRC;
        // anything that does not fit throws an InvalidDataException.
        public static List<KeyValuePair<string, byte[]>> Read(byte[] zip)
        {
            int end = -1;
            for (int i = zip.Length - 22; i >= 0 && i >= zip.Length - 22 - 0xFFFF; i--)
                if (U32(zip, i) == 0x06054B50 && i + 22 + U16(zip, i + 20) <= zip.Length) { end = i; break; }
            if (end < 0) throw Bad("no end record");
            int count = U16(zip, end + 10); long at = U32(zip, end + 16), listEnd = at + U32(zip, end + 12), total = 0;
            var files = new List<KeyValuePair<string, byte[]>>();
            for (int i = 0; i < count; i++)
            {
                if (at + 46 > end || U32(zip, at) != 0x02014B50) throw Bad("file list");
                int flags = U16(zip, at + 8), method = U16(zip, at + 10), nameLength = U16(zip, at + 28);
                uint crc = U32(zip, at + 16), packed = U32(zip, at + 20), size = U32(zip, at + 24), local = U32(zip, at + 42);
                if (at + 46 + nameLength > end) throw Bad("file list");
                string name = Encoding.UTF8.GetString(zip, (int)at + 46, nameLength).Replace('\\', '/');
                at += 46 + nameLength + U16(zip, at + 30) + U16(zip, at + 32);
                if (name.EndsWith("/", StringComparison.Ordinal)) continue;   // a folder
                if ((flags & 1) != 0) throw Bad(name + " is encrypted");
                if ((long)local + 30 > zip.Length || U32(zip, local) != 0x04034B50) throw Bad(name + ": header");
                long data = (long)local + 30 + U16(zip, (long)local + 26) + U16(zip, (long)local + 28);
                if (data + packed > zip.Length || (total += size) > MaxTotal) throw Bad(name + ": size");
                byte[] content;
                if (method == 8) content = new Inflater(zip, (int)data, (int)(data + packed), (int)size).Run();
                else if (method == 0 && packed == size) { content = new byte[size]; Buffer.BlockCopy(zip, (int)data, content, 0, (int)size); }
                else throw Bad(name + ": packing method " + method);
                if (Crc(content) != crc) throw Bad(name + ": checksum");
                files.Add(new KeyValuePair<string, byte[]>(name, content));
            }
            if (at != listEnd) throw Bad("file list");
            return files;
        }

        internal static InvalidDataException Bad(string what) => new InvalidDataException("broken zip: " + what);
        static int U16(byte[] b, long i) => i + 2 <= b.Length ? b[i] | b[i + 1] << 8 : throw Bad("cut off");
        static uint U32(byte[] b, long i) => (uint)(U16(b, i) | U16(b, i + 2) << 16);

        static uint[] table;
        static uint Crc(byte[] data)
        {
            if (table == null)
            {
                var t = new uint[256];
                for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; t[i] = c; }
                table = t;
            }
            uint crc = 0xFFFFFFFF;
            foreach (byte b in data) crc = table[(crc ^ b) & 0xFF] ^ crc >> 8;
            return ~crc;
        }
    }

    sealed class Inflater
    {
        // Huffman code of up to 15 bits: how many codes each length has, and the symbols in the order of their codes.
        sealed class Code
        {
            readonly int[] count = new int[16], symbols;
            public Code(int[] lengths, int from, int n)
            {
                symbols = new int[n];
                for (int i = 0; i < n; i++) count[lengths[from + i]]++;
                int left = 1, used = n - count[0];
                for (int length = 1; length < 16; length++) { left = (left << 1) - count[length]; if (left < 0) throw Zip.Bad("code lengths"); }
                if (left > 0 && used > 1) throw Zip.Bad("code lengths");   // only a code of a single symbol may leave gaps
                var next = new int[16];
                for (int length = 1; length < 15; length++) next[length + 1] = next[length] + count[length];
                for (int i = 0; i < n; i++) if (lengths[from + i] != 0) symbols[next[lengths[from + i]]++] = i;
                count[0] = 0;
            }
            public int Next(Inflater data)
            {
                int code = 0, first = 0, index = 0;
                for (int length = 1; length < 16; length++)
                {
                    code |= data.Bits(1);
                    int n = count[length];
                    if (code - first < n) return symbols[index + code - first];
                    index += n; first = first + n << 1; code <<= 1;
                }
                throw Zip.Bad("unknown code");
            }
        }

        static readonly int[] LengthBase = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
        static readonly int[] LengthBits = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };
        static readonly int[] DistanceBase = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
        static readonly int[] DistanceBits = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };
        static readonly int[] LengthOrder = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };
        static Code fixedLiterals, fixedDistances;

        readonly byte[] input, output;
        readonly int end;
        int at, size, bits, bitCount;

        public Inflater(byte[] input, int start, int end, int outputSize) { this.input = input; at = start; this.end = end; output = new byte[outputSize]; }

        int Bits(int n)
        {
            while (bitCount < n) { if (at >= end) throw Zip.Bad("data ends early"); bits |= input[at++] << bitCount; bitCount += 8; }
            int value = bits & (1 << n) - 1;
            bits >>= n; bitCount -= n;
            return value;
        }

        public byte[] Run()
        {
            bool last;
            do
            {
                last = Bits(1) == 1;
                switch (Bits(2))
                {
                    case 0: Stored(); break;
                    case 1:
                        if (fixedDistances == null)
                        {
                            var l = new int[320];
                            for (int i = 0; i < 288; i++) l[i] = i < 144 ? 8 : i < 256 ? 9 : i < 280 ? 7 : 8;
                            for (int i = 288; i < 320; i++) l[i] = 5;
                            fixedLiterals = new Code(l, 0, 288); fixedDistances = new Code(l, 288, 32);
                        }
                        Packed(fixedLiterals, fixedDistances); break;
                    case 2: Dynamic(); break;
                    default: throw Zip.Bad("block type");
                }
            } while (!last);
            if (size != output.Length) throw Zip.Bad("data ends early");
            return output;
        }

        void Stored()
        {
            bits = bitCount = 0;   // the rest of the current byte is not used
            int length = Bits(16);
            if (Bits(16) != (length ^ 0xFFFF)) throw Zip.Bad("block length");
            if (length > end - at || length > output.Length - size) throw Zip.Bad("block length");
            Buffer.BlockCopy(input, at, output, size, length);
            at += length; size += length;
        }

        void Dynamic()
        {
            int literals = Bits(5) + 257, distances = Bits(5) + 1, ordered = Bits(4) + 4;
            if (literals > 286 || distances > 30) throw Zip.Bad("too many codes");
            var lengths = new int[320];
            for (int i = 0; i < ordered; i++) lengths[LengthOrder[i]] = Bits(3);
            var code = new Code(lengths, 0, 19);
            lengths = new int[320];
            for (int i = 0; i < literals + distances;)
            {
                int symbol = code.Next(this), value = 0, times = 1;
                if (symbol < 16) value = symbol;
                else if (symbol == 16) { if (i == 0) throw Zip.Bad("code lengths"); value = lengths[i - 1]; times = 3 + Bits(2); }
                else times = symbol == 17 ? 3 + Bits(3) : 11 + Bits(7);
                if (i + times > literals + distances) throw Zip.Bad("code lengths");
                while (times-- > 0) lengths[i++] = value;
            }
            Packed(new Code(lengths, 0, literals), new Code(lengths, literals, distances));
        }

        void Packed(Code literals, Code distances)
        {
            for (;;)
            {
                int symbol = literals.Next(this);
                if (symbol == 256) return;
                if (symbol < 256) { if (size == output.Length) throw Zip.Bad("too much data"); output[size++] = (byte)symbol; continue; }
                if ((symbol -= 257) >= LengthBase.Length) throw Zip.Bad("length code");
                int length = LengthBase[symbol] + Bits(LengthBits[symbol]);
                if ((symbol = distances.Next(this)) >= DistanceBase.Length) throw Zip.Bad("distance code");
                int distance = DistanceBase[symbol] + Bits(DistanceBits[symbol]);
                if (distance > size || length > output.Length - size) throw Zip.Bad("distance");
                for (; length > 0; length--, size++) output[size] = output[size - distance];   // may overlap itself: byte by byte
            }
        }
    }
}
