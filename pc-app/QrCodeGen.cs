using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace PhoneB
{
    /// <summary>
    /// Minimal pure-C# ISO/IEC 18004 QR Code generator (Byte mode, ECC Level L, Versions 1..15).
    /// Zero external dependencies, compatible with .NET Framework 4.x csc.exe (C# 5).
    /// </summary>
    internal static class QrCodeGen
    {
        private static readonly int[][] VersionParamsL = new int[][]
        {
            null,
            new[] {  26,  7, 1,  19, 0,  0 },
            new[] {  44, 10, 1,  34, 0,  0 },
            new[] {  70, 15, 1,  55, 0,  0 },
            new[] { 100, 20, 1,  80, 0,  0 },
            new[] { 134, 26, 1, 108, 0,  0 },
            new[] { 172, 18, 2,  68, 0,  0 },
            new[] { 196, 20, 2,  78, 0,  0 },
            new[] { 242, 24, 2,  97, 0,  0 },
            new[] { 292, 30, 2, 116, 0,  0 },
            new[] { 346, 18, 2,  68, 2, 69 },
            new[] { 404, 20, 4,  81, 0,  0 },
            new[] { 466, 24, 2,  92, 2, 93 },
            new[] { 532, 26, 4, 107, 0,  0 },
            new[] { 581, 30, 3, 115, 1,116 },
            new[] { 655, 22, 5,  87, 1, 88 },
        };

        private static readonly int[][] AlignCoords = new int[][]
        {
            null,
            new int[0],
            new[] { 6, 18 },
            new[] { 6, 22 },
            new[] { 6, 26 },
            new[] { 6, 30 },
            new[] { 6, 34 },
            new[] { 6, 22, 38 },
            new[] { 6, 24, 42 },
            new[] { 6, 26, 46 },
            new[] { 6, 28, 50 },
            new[] { 6, 30, 54 },
            new[] { 6, 32, 58 },
            new[] { 6, 34, 62 },
            new[] { 6, 26, 46, 66 },
            new[] { 6, 26, 48, 70 },
        };

        private static readonly int[] FormatBitsL = new int[]
        {
            0x77C4, 0x72F3, 0x7DAA, 0x789D, 0x662F, 0x6318, 0x6C41, 0x6976
        };

        private static readonly int[] VersionBits = new int[]
        {
            0, 0, 0, 0, 0, 0, 0,
            0x07C94, 0x085BC, 0x09A99, 0x0A4D3, 0x0BBF6, 0x0C762, 0x0D847, 0x0E60D, 0x0F928
        };

        public static bool[,] Encode(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            int ver = -1;
            int totalDataCw = 0;
            for (int v = 1; v <= 15; v++)
            {
                int[] p = VersionParamsL[v];
                int capCw = p[2] * p[3] + p[4] * p[5];
                int countBits = v <= 9 ? 8 : 16;
                int neededBits = 4 + countBits + data.Length * 8;
                if (neededBits <= capCw * 8)
                {
                    ver = v;
                    totalDataCw = capCw;
                    break;
                }
            }
            if (ver < 0) throw new ArgumentException("QR payload too large (>520 bytes)");

            List<bool> bits = new List<bool>(totalDataCw * 8);
            AppendBits(bits, 0x4, 4);
            AppendBits(bits, data.Length, ver <= 9 ? 8 : 16);
            foreach (byte b in data) AppendBits(bits, b, 8);
            int capBits = totalDataCw * 8;
            int term = Math.Min(4, capBits - bits.Count);
            for (int i = 0; i < term; i++) bits.Add(false);
            while (bits.Count % 8 != 0) bits.Add(false);
            byte[] padBytes = new byte[] { 0xEC, 0x11 };
            int padIdx = 0;
            while (bits.Count < capBits)
            {
                AppendBits(bits, padBytes[padIdx & 1], 8);
                padIdx++;
            }

            byte[] dataCw = new byte[totalDataCw];
            for (int i = 0; i < totalDataCw; i++)
            {
                int val = 0;
                for (int b = 0; b < 8; b++)
                    val = (val << 1) | (bits[i * 8 + b] ? 1 : 0);
                dataCw[i] = (byte)val;
            }

            int[] vp = VersionParamsL[ver];
            int ecLen = vp[1];
            byte[] gen = RsComputeDivisor(ecLen);
            List<byte[]> dataBlocks = new List<byte[]>();
            List<byte[]> ecBlocks = new List<byte[]>();
            int offset = 0;
            for (int g = 0; g < 2; g++)
            {
                int numBlk = vp[2 + g * 2];
                int blkLen = vp[3 + g * 2];
                for (int b = 0; b < numBlk; b++)
                {
                    byte[] blk = new byte[blkLen];
                    Array.Copy(dataCw, offset, blk, 0, blkLen);
                    offset += blkLen;
                    dataBlocks.Add(blk);
                    ecBlocks.Add(RsComputeRemainder(blk, gen));
                }
            }

            List<byte> allCw = new List<byte>(vp[0]);
            int maxDataLen = Math.Max(vp[3], vp[5]);
            for (int i = 0; i < maxDataLen; i++)
                foreach (byte[] blk in dataBlocks)
                    if (i < blk.Length) allCw.Add(blk[i]);
            for (int i = 0; i < ecLen; i++)
                foreach (byte[] ec in ecBlocks)
                    allCw.Add(ec[i]);

            int size = ver * 4 + 17;
            bool[,] modules = new bool[size, size];
            bool[,] isFunc = new bool[size, size];
            DrawFunctionPatterns(ver, size, modules, isFunc);
            DrawCodewords(size, allCw, modules, isFunc);

            int bestPenalty = int.MaxValue;
            bool[,] bestMat = null;
            for (int m = 0; m < 8; m++)
            {
                bool[,] cand = (bool[,])modules.Clone();
                ApplyMask(size, cand, isFunc, m);
                DrawFormatBits(size, cand, FormatBitsL[m]);
                int pen = ComputePenalty(size, cand);
                if (pen < bestPenalty)
                {
                    bestPenalty = pen;
                    bestMat = cand;
                }
            }
            return bestMat;
        }

        public static Bitmap RenderBitmap(string text, int targetPixels, int quietModules)
        {
            bool[,] mat = Encode(text);
            int n = mat.GetLength(0);
            int total = n + quietModules * 2;
            int scale = Math.Max(2, targetPixels / total);
            int imgSize = total * scale;
            Bitmap bmp = new Bitmap(imgSize, imgSize);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (SolidBrush black = new SolidBrush(Color.Black))
                {
                    for (int y = 0; y < n; y++)
                    {
                        for (int x = 0; x < n; x++)
                        {
                            if (mat[y, x])
                                g.FillRectangle(black, (x + quietModules) * scale, (y + quietModules) * scale, scale, scale);
                        }
                    }
                }
            }
            return bmp;
        }

        private static void AppendBits(List<bool> bits, int val, int len)
        {
            for (int i = len - 1; i >= 0; i--)
                bits.Add(((val >> i) & 1) != 0);
        }

        private static byte GfMul(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        private static byte[] RsComputeDivisor(int degree)
        {
            byte[] result = new byte[degree];
            result[degree - 1] = 1;
            byte root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = GfMul(result[j], root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = GfMul(root, 0x02);
            }
            return result;
        }

        private static byte[] RsComputeRemainder(byte[] data, byte[] divisor)
        {
            byte[] result = new byte[divisor.Length];
            foreach (byte b in data)
            {
                byte factor = (byte)(b ^ result[0]);
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++)
                    result[i] ^= GfMul(divisor[i], factor);
            }
            return result;
        }

        private static void SetFunc(bool[,] mod, bool[,] isFunc, int x, int y, bool dark)
        {
            mod[y, x] = dark;
            isFunc[y, x] = true;
        }

        private static void DrawFinder(bool[,] mod, bool[,] isFunc, int size, int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= size || y >= size) continue;
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    SetFunc(mod, isFunc, x, y, dist != 2 && dist != 4);
                }
            }
        }

        private static void DrawAlign(bool[,] mod, bool[,] isFunc, int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    SetFunc(mod, isFunc, cx + dx, cy + dy, dist != 1);
                }
            }
        }

        private static void DrawFunctionPatterns(int ver, int size, bool[,] mod, bool[,] isFunc)
        {
            for (int i = 0; i < size; i++)
            {
                SetFunc(mod, isFunc, 6, i, (i & 1) == 0);
                SetFunc(mod, isFunc, i, 6, (i & 1) == 0);
            }
            DrawFinder(mod, isFunc, size, 3, 3);
            DrawFinder(mod, isFunc, size, size - 4, 3);
            DrawFinder(mod, isFunc, size, 3, size - 4);
            int[] ac = AlignCoords[ver];
            for (int i = 0; i < ac.Length; i++)
            {
                for (int j = 0; j < ac.Length; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == ac.Length - 1) || (i == ac.Length - 1 && j == 0))
                        continue;
                    DrawAlign(mod, isFunc, ac[i], ac[j]);
                }
            }
            for (int i = 0; i <= 5; i++) SetFunc(mod, isFunc, 8, i, false);
            SetFunc(mod, isFunc, 8, 7, false);
            SetFunc(mod, isFunc, 8, 8, false);
            SetFunc(mod, isFunc, 7, 8, false);
            for (int i = 9; i < 15; i++) SetFunc(mod, isFunc, 14 - i, 8, false);
            for (int i = 0; i < 8; i++) SetFunc(mod, isFunc, size - 1 - i, 8, false);
            for (int i = 8; i < 15; i++) SetFunc(mod, isFunc, 8, size - 15 + i, false);
            SetFunc(mod, isFunc, 8, size - 8, true);

            if (ver >= 7)
            {
                int vbits = VersionBits[ver];
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((vbits >> i) & 1) != 0;
                    int a = size - 11 + (i % 3);
                    int b = i / 3;
                    SetFunc(mod, isFunc, a, b, bit);
                    SetFunc(mod, isFunc, b, a, bit);
                }
            }
        }

        private static void DrawFormatBits(int size, bool[,] mod, int bits)
        {
            for (int i = 0; i <= 5; i++) mod[i, 8] = ((bits >> i) & 1) != 0;
            mod[7, 8] = ((bits >> 6) & 1) != 0;
            mod[8, 8] = ((bits >> 7) & 1) != 0;
            mod[8, 7] = ((bits >> 8) & 1) != 0;
            for (int i = 9; i < 15; i++) mod[8, 14 - i] = ((bits >> i) & 1) != 0;
            for (int i = 0; i < 8; i++) mod[8, size - 1 - i] = ((bits >> i) & 1) != 0;
            for (int i = 8; i < 15; i++) mod[size - 15 + i, 8] = ((bits >> i) & 1) != 0;
            mod[size - 8, 8] = true;
        }

        private static void DrawCodewords(int size, List<byte> cw, bool[,] mod, bool[,] isFunc)
        {
            int bitIdx = 0;
            int totalBits = cw.Count * 8;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? size - 1 - vert : vert;
                        if (!isFunc[y, x] && bitIdx < totalBits)
                        {
                            mod[y, x] = ((cw[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                            bitIdx++;
                        }
                    }
                }
            }
        }

        private static void ApplyMask(int size, bool[,] mod, bool[,] isFunc, int mask)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (isFunc[y, x]) continue;
                    bool inv;
                    switch (mask)
                    {
                        case 0: inv = (x + y) % 2 == 0; break;
                        case 1: inv = y % 2 == 0; break;
                        case 2: inv = x % 3 == 0; break;
                        case 3: inv = (x + y) % 3 == 0; break;
                        case 4: inv = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: inv = (x * y) % 2 + (x * y) % 3 == 0; break;
                        case 6: inv = ((x * y) % 2 + (x * y) % 3) % 2 == 0; break;
                        default: inv = ((x + y) % 2 + (x * y) % 3) % 2 == 0; break;
                    }
                    if (inv) mod[y, x] = !mod[y, x];
                }
            }
        }

        private static int ComputePenalty(int size, bool[,] mod)
        {
            int penalty = 0;
            for (int y = 0; y < size; y++)
            {
                int run = 1;
                for (int x = 1; x < size; x++)
                {
                    if (mod[y, x] == mod[y, x - 1]) run++;
                    else { if (run >= 5) penalty += 3 + (run - 5); run = 1; }
                }
                if (run >= 5) penalty += 3 + (run - 5);
            }
            for (int x = 0; x < size; x++)
            {
                int run = 1;
                for (int y = 1; y < size; y++)
                {
                    if (mod[y, x] == mod[y - 1, x]) run++;
                    else { if (run >= 5) penalty += 3 + (run - 5); run = 1; }
                }
                if (run >= 5) penalty += 3 + (run - 5);
            }
            for (int y = 0; y < size - 1; y++)
                for (int x = 0; x < size - 1; x++)
                    if (mod[y, x] == mod[y, x + 1] && mod[y, x] == mod[y + 1, x] && mod[y, x] == mod[y + 1, x + 1])
                        penalty += 3;
            return penalty;
        }
    }
}
