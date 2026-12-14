using System.Text;

namespace MyGym.Application;

public static class EntryQr
{
    // QR Model 2, version 4-L. One block of 80 data and 20 error correction codewords.
    public static bool[,] Encode(string payload)
    {
        var bytes = Encoding.UTF8.GetBytes(payload);
        if (bytes.Length > 78)
            throw new ArgumentException("The entry QR payload exceeds 78 UTF-8 bytes.", nameof(payload));

        var bits = new List<bool>();
        Append(4, 4);
        Append(bytes.Length, 8);
        foreach (var value in bytes)
            Append(value, 8);
        Append(0, Math.Min(4, 640 - bits.Count));
        while (bits.Count % 8 != 0)
            bits.Add(false);
        var data = new byte[80];
        var count = bits.Count / 8;
        for (var i = 0; i < count; i++)
        {
            for (var bit = 0; bit < 8; bit++)
                data[i] = (byte)((data[i] << 1) | (bits[i * 8 + bit] ? 1 : 0));
        }
        for (var i = count; i < data.Length; i++)
            data[i] = (i - count) % 2 == 0 ? (byte)0xEC : (byte)0x11;
        var codewords = data.Concat(Parity(data, 20)).ToArray();

        const int size = 33;
        var cells = new bool[size, size];
        var reserved = new bool[size, size];
        for (var i = 0; i < size; i++)
        {
            Function(6, i, i % 2 == 0);
            Function(i, 6, i % 2 == 0);
        }
        Finder(3, 3);
        Finder(size - 4, 3);
        Finder(3, size - 4);
        for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                Function(26 + dx, 26 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);

        // Error correction level L and fixed checkerboard mask 0.
        var format = FormatBits(0b01000);
        for (var i = 0; i <= 5; i++) Function(8, i, Bit(format, i));
        Function(8, 7, Bit(format, 6));
        Function(8, 8, Bit(format, 7));
        Function(7, 8, Bit(format, 8));
        for (var i = 9; i < 15; i++) Function(14 - i, 8, Bit(format, i));
        for (var i = 0; i < 8; i++) Function(size - 1 - i, 8, Bit(format, i));
        for (var i = 8; i < 15; i++) Function(8, size - 15 + i, Bit(format, i));
        Function(8, size - 8, true);

        var index = 0;
        var up = true;
        for (var end = size - 1; end >= 1; end -= 2)
        {
            if (end == 6) end--;
            for (var offset = 0; offset < size; offset++)
            {
                var y = up ? size - 1 - offset : offset;
                for (var column = 0; column < 2; column++)
                {
                    var x = end - column;
                    if (reserved[x, y]) continue;
                    var module = index < codewords.Length * 8 && Bit(codewords[index / 8], 7 - index % 8);
                    cells[x, y] = module ^ ((x + y) % 2 == 0);
                    index++;
                }
            }
            up = !up;
        }
        return cells;

        void Append(int value, int length)
        {
            for (var i = length - 1; i >= 0; i--)
                bits.Add(Bit(value, i));
        }

        void Function(int x, int y, bool dark)
        {
            if (x < 0 || x >= size || y < 0 || y >= size) return;
            cells[x, y] = dark;
            reserved[x, y] = true;
        }

        void Finder(int cx, int cy)
        {
            for (var dy = -4; dy <= 4; dy++)
                for (var dx = -4; dx <= 4; dx++)
                {
                    var distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Function(cx + dx, cy + dy, distance is not (2 or 4));
                }
        }
    }

    private static bool Bit(int value, int position) => ((value >> position) & 1) != 0;

    private static int FormatBits(int value)
    {
        var remainder = value;
        for (var i = 0; i < 10; i++)
            remainder = (remainder << 1) ^ ((remainder >> 9) * 0x537);
        return ((value << 10) | remainder) ^ 0x5412;
    }

    private static byte[] Parity(byte[] data, int degree)
    {
        var generator = new byte[degree];
        generator[^1] = 1;
        byte root = 1;
        for (var i = 0; i < degree; i++)
        {
            for (var j = 0; j < degree; j++)
            {
                generator[j] = Multiply(generator[j], root);
                if (j + 1 < degree)
                    generator[j] ^= generator[j + 1];
            }
            root = Multiply(root, 2);
        }
        var result = new byte[degree];
        foreach (var datum in data)
        {
            var factor = (byte)(datum ^ result[0]);
            Array.Copy(result, 1, result, 0, degree - 1);
            result[^1] = 0;
            for (var i = 0; i < degree; i++)
                result[i] ^= Multiply(generator[i], factor);
        }
        return result;
    }

    private static byte Multiply(byte first, byte second)
    {
        var value = 0;
        for (var i = 7; i >= 0; i--)
        {
            value = (value << 1) ^ ((value >> 7) * 0x11D);
            value ^= ((second >> i) & 1) * first;
        }
        return (byte)value;
    }
}
