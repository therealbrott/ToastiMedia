using System.Text;

namespace ToastiMedia;

/// <summary>Small QR encoder: byte mode, level L, versions 1-5 (up to 106 bytes), which covers a LAN pairing link.</summary>
public static class Qr
{
    static readonly int[] DataLen = [0, 19, 34, 55, 80, 108], EcLen = [0, 7, 10, 15, 20, 26];

    public static bool[,] Encode(string text)
    {
        var b = Encoding.UTF8.GetBytes(text);
        int v = 1; while (v <= 5 && b.Length + 2 > DataLen[v]) v++;
        if (v > 5) throw new ArgumentException("Text too long for QR");
        int n = 17 + 4 * v, cap = DataLen[v];

        var bits = new List<bool>();
        void Put(int val, int len) { for (int i = len - 1; i >= 0; i--) bits.Add((val >> i & 1) == 1); }
        Put(4, 4); Put(b.Length, 8); foreach (var x in b) Put(x, 8);
        for (int i = 0; i < 4 && bits.Count < cap * 8; i++) bits.Add(false);
        while (bits.Count % 8 != 0) bits.Add(false);
        for (int pad = 0xEC; bits.Count < cap * 8; pad ^= 0xEC ^ 0x11) Put(pad, 8);
        var data = new byte[cap];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i / 8] |= (byte)(0x80 >> i % 8);
        var all = data.Concat(Ecc(data, EcLen[v])).ToArray();

        var m = new bool[n, n]; var fixedCell = new bool[n, n];
        void F(int r, int c, bool on) { if (r < 0 || c < 0 || r >= n || c >= n) return; m[r, c] = on; fixedCell[r, c] = true; }
        for (int i = 0; i < n; i++) { F(6, i, i % 2 == 0); F(i, 6, i % 2 == 0); }
        foreach (var (r0, c0) in new[] { (0, 0), (0, n - 7), (n - 7, 0) })
            for (int r = -1; r <= 7; r++) for (int c = -1; c <= 7; c++)
            {
                int d = Math.Max(Math.Abs(r - 3), Math.Abs(c - 3));
                F(r0 + r, c0 + c, d != 2 && d <= 3);
            }
        if (v > 1) for (int r = -2; r <= 2; r++) for (int c = -2; c <= 2; c++) F(n - 7 + r, n - 7 + c, Math.Max(Math.Abs(r), Math.Abs(c)) != 1);

        const int mask = 0; // (row + col) % 2
        int f = 1 << 3 | mask, rem = f;
        for (int i = 0; i < 10; i++) rem = rem << 1 ^ (rem >> 9) * 0x537;
        int fmt = (f << 10 | rem) ^ 0x5412;
        bool Bit(int i) => (fmt >> i & 1) == 1;
        for (int i = 0; i <= 5; i++) F(i, 8, Bit(i));
        F(7, 8, Bit(6)); F(8, 8, Bit(7)); F(8, 7, Bit(8));
        for (int i = 9; i < 15; i++) F(8, 14 - i, Bit(i));
        for (int i = 0; i < 8; i++) F(8, n - 1 - i, Bit(i));
        for (int i = 8; i < 15; i++) F(n - 15 + i, 8, Bit(i));
        F(n - 8, 8, true);

        int k = 0;
        for (int right = n - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int step = 0; step < n; step++)
                for (int j = 0; j < 2; j++)
                {
                    int c = right - j; bool up = (right + 1 & 2) == 0; int r = up ? n - 1 - step : step;
                    if (fixedCell[r, c]) continue;
                    bool on = k < all.Length * 8 && (all[k / 8] >> 7 - k % 8 & 1) == 1; k++;
                    m[r, c] = on ^ (r + c) % 2 == 0;
                }
        }
        return m;
    }

    static int Mul(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (y >> i & 1) * x; } return z; }

    static byte[] Ecc(byte[] data, int deg)
    {
        var g = new int[deg]; g[deg - 1] = 1; int root = 1;
        for (int i = 0; i < deg; i++) { for (int j = 0; j < deg; j++) { g[j] = Mul(g[j], root); if (j + 1 < deg) g[j] ^= g[j + 1]; } root = Mul(root, 2); }
        var r = new byte[deg];
        foreach (var x in data) { int fac = x ^ r[0]; Array.Copy(r, 1, r, 0, deg - 1); r[deg - 1] = 0; for (int i = 0; i < deg; i++) r[i] ^= (byte)Mul(g[i], fac); }
        return r;
    }
}
