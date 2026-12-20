namespace Meitou.Data.Textures;

/// <summary>
/// The ETC2 / EAC block layouts <see cref="Etc2Encoder"/> writes. Each has the block size of the BC format it stands in for.
/// </summary>
public enum Etc2Layout
{
    /// <summary>
    /// ETC2 RGB with one-bit alpha, 8 bytes a block (for BC1).
    /// </summary>
    RgbA1,
    /// <summary>
    /// ETC2 RGB with an EAC alpha block in front, 16 bytes a block (for BC2, BC3 and BC7).
    /// </summary>
    Rgba8,
    /// <summary>
    /// EAC R11 from the red channel, 8 bytes a block (for BC4).
    /// </summary>
    R11,
    /// <summary>
    /// EAC RG11 from the red and green channels, 16 bytes a block (for BC5).
    /// </summary>
    Rg11,
}

/// <summary>
/// A small ETC2 / EAC encoder: RGBA8 texels to 4x4 blocks, for GPUs without BC formats (docs/android.md, "BC textures"). Colour uses ETC1's
/// modes (two sub-blocks, each a base colour plus one of eight brightness tables) and, where it fits an opaque block closer, ETC2's planar
/// mode (three corner colours blended across the block); the single-channel blocks search all sixteen EAC tables. Block layouts are the Khronos Data Format Specification's (ETC2 chapter); pixels of a block are numbered down its columns.
/// </summary>
public static class Etc2Encoder
{
    #region Surfaces

    /// <summary>
    /// Bytes of one 4x4 block of <paramref name="layout"/>.
    /// </summary>
    public static int BlockBytes(Etc2Layout layout) => layout is Etc2Layout.RgbA1 or Etc2Layout.R11 ? 8 : 16;

    /// <summary>
    /// Encodes one row of blocks (<paramref name="blockRow"/>, counted from the top) of an RGBA8 surface of <paramref name="width"/> x
    /// <paramref name="height"/> texels into <paramref name="row"/>. A block past the surface's edge repeats the edge texels.
    /// </summary>
    public static void EncodeRow(Etc2Layout layout, ReadOnlySpan<byte> rgba, int width, int height, int blockRow, Span<byte> row)
    {
        int blockBytes = BlockBytes(layout), blocksX = (width + 3) / 4;
        Span<byte> texels = stackalloc byte[64];
        for (int bx = 0; bx < blocksX; bx++)
        {
            Gather(rgba, width, height, bx * 4, blockRow * 4, texels);
            EncodeBlock(layout, texels, row.Slice(bx * blockBytes, blockBytes));
        }
    }

    /// <summary>
    /// Copies the 4x4 texels at (<paramref name="x"/>, <paramref name="y"/>) into <paramref name="texels"/> in row order, clamped to the surface.
    /// </summary>
    static void Gather(ReadOnlySpan<byte> rgba, int width, int height, int x, int y, Span<byte> texels)
    {
        for (int row = 0; row < 4; row++)
        {
            int sourceRow = Math.Min(y + row, height - 1) * width;
            for (int column = 0; column < 4; column++)
            {
                int source = (sourceRow + Math.Min(x + column, width - 1)) * 4;
                rgba.Slice(source, 4).CopyTo(texels[((row * 4 + column) * 4)..]);
            }
        }
    }

    /// <summary>
    /// Encodes one block's 16 texels (row order) in <paramref name="layout"/>.
    /// </summary>
    static void EncodeBlock(Etc2Layout layout, ReadOnlySpan<byte> texels, Span<byte> block)
    {
        switch (layout)
        {
            case Etc2Layout.RgbA1:
                EncodeColour(texels, punchThrough: true, block);
                break;
            case Etc2Layout.Rgba8:
                EncodeChannel(texels, 3, block);
                EncodeColour(texels, punchThrough: false, block[8..]);
                break;
            case Etc2Layout.R11:
                EncodeChannel(texels, 0, block);
                break;
            default:
                EncodeChannel(texels, 0, block);
                EncodeChannel(texels, 1, block[8..]);
                break;
        }
    }

    #endregion

    #region Colour blocks

    /// <summary>
    /// ETC1's brightness tables: each row's small and large step, added to or taken from all three channels of a sub-block's base colour.
    /// </summary>
    static ReadOnlySpan<byte> Steps => [2, 8, 5, 17, 9, 29, 13, 42, 18, 60, 24, 80, 33, 106, 47, 183];

    /// <summary>
    /// Alpha below this is a transparent texel of a one-bit-alpha block.
    /// </summary>
    const int OpaqueFrom = 128;

    /// <summary>
    /// The pixel index of a transparent texel in a one-bit-alpha block that is not all opaque.
    /// </summary>
    const int TransparentIndex = 2;

    /// <summary>
    /// A block's two sub-block base colours as stored (<see cref="Differential"/>: five bits and a three-bit step to the second; otherwise
    /// four bits each) and as the decoder widens them to eight bits.
    /// </summary>
    ref struct Bases
    {
        /// <summary>
        /// Whether the second colour is stored as a step from the first.
        /// </summary>
        public bool Differential;
        /// <summary>
        /// The first sub-block's stored channels, the second's (or its step), then both widened: four groups of three.
        /// </summary>
        public Span<int> Values;

        /// <summary>
        /// The widened colour of sub-block <paramref name="part"/> (0 or 1).
        /// </summary>
        public readonly ReadOnlySpan<int> Wide(int part) => Values.Slice(6 + part * 3, 3);
    }

    /// <summary>
    /// Encodes an ETC2 colour block (8 bytes). With <paramref name="punchThrough"/> it is the one-bit-alpha layout: a texel with alpha
    /// under <see cref="OpaqueFrom"/> becomes transparent, and the block has no four-bit mode.
    /// </summary>
    static void EncodeColour(ReadOnlySpan<byte> texels, bool punchThrough, Span<byte> block)
    {
        int transparent = punchThrough ? TransparentMask(texels) : 0;
        if (transparent == 0xFFFF)
        {
            WriteAllTransparent(block);
            return;
        }

        Span<int> sums = stackalloc int[16];
        QuadrantSums(texels, transparent, sums);
        bool flip = SplitsBetterAcross(sums);

        Span<int> values = stackalloc int[12];
        var bases = new Bases { Values = values };
        Quantise(sums, flip, allowFourBit: !punchThrough, ref bases);

        bool opaque = transparent == 0;
        uint indices = 0;
        long error = 0;
        int table0 = BestTable(texels, flip, 0, bases.Wide(0), transparent, !opaque, ref indices, ref error);
        int table1 = BestTable(texels, flip, 1, bases.Wide(1), transparent, !opaque, ref indices, ref error);
        if (opaque && TryPlanar(texels, error, block)) return;

        bool modeBit = punchThrough ? opaque : bases.Differential;
        WriteColour(bases, table0, table1, modeBit, flip, indices, block);
    }

    /// <summary>
    /// One bit per pixel index (column order) whose texel is transparent.
    /// </summary>
    static int TransparentMask(ReadOnlySpan<byte> texels)
    {
        int mask = 0;
        for (int i = 0; i < 16; i++)
        {
            if (texels[i * 4 + 3] < OpaqueFrom) mask |= 1 << PixelIndex(i);
        }

        return mask;
    }

    /// <summary>
    /// The block's pixel index (down the columns) of texel <paramref name="i"/> in row order.
    /// </summary>
    static int PixelIndex(int i) => (i & 3) * 4 + (i >> 2);

    /// <summary>
    /// A one-bit-alpha block of transparent texels only: not opaque, every pixel index <see cref="TransparentIndex"/>.
    /// </summary>
    static void WriteAllTransparent(Span<byte> block)
    {
        block.Clear();
        block[4] = block[5] = 0xFF;
    }

    /// <summary>
    /// Per 2x2 quadrant (top-left, top-right, bottom-left, bottom-right) the sums of red, green and blue and the texel count, over the
    /// texels not in <paramref name="transparent"/>.
    /// </summary>
    static void QuadrantSums(ReadOnlySpan<byte> texels, int transparent, Span<int> sums)
    {
        sums.Clear();
        for (int i = 0; i < 16; i++)
        {
            if ((transparent >> PixelIndex(i) & 1) != 0) continue;

            int quadrant = ((i >> 3) * 2 + (i >> 1 & 1)) * 4;
            sums[quadrant] += texels[i * 4];
            sums[quadrant + 1] += texels[i * 4 + 1];
            sums[quadrant + 2] += texels[i * 4 + 2];
            sums[quadrant + 3]++;
        }
    }

    /// <summary>
    /// Whether a top and a bottom half fit their averages closer than a left and a right half do (the block's flip bit). The halves with
    /// the larger summed squared means leave the smaller spread around them.
    /// </summary>
    static bool SplitsBetterAcross(ReadOnlySpan<int> sums) =>
        MeanEnergy(sums, 0, 1) + MeanEnergy(sums, 2, 3) > MeanEnergy(sums, 0, 2) + MeanEnergy(sums, 1, 3);

    /// <summary>
    /// The summed squared channel sums of two quadrants together over their texel count (0 for no texels).
    /// </summary>
    static float MeanEnergy(ReadOnlySpan<int> sums, int a, int b)
    {
        int count = sums[a * 4 + 3] + sums[b * 4 + 3];
        if (count == 0) return 0;

        float energy = 0;
        for (int c = 0; c < 3; c++)
        {
            float sum = sums[a * 4 + c] + sums[b * 4 + c];
            energy += sum * sum;
        }

        return energy / count;
    }

    /// <summary>
    /// The two sub-blocks' base colours from their averages (<see cref="NearestHue"/>): five bits with a step where every channel's step
    /// fits -4..3, otherwise four bits each where <paramref name="allowFourBit"/>, otherwise five bits pulled together until the step fits.
    /// </summary>
    static void Quantise(ReadOnlySpan<int> sums, bool flip, bool allowFourBit, ref Bases bases)
    {
        Span<int> average = stackalloc int[6];
        Averages(sums, flip, average);
        NearestHue(average[..3], 31, bases.Values[..3]);
        NearestHue(average[3..], 31, bases.Values.Slice(3, 3));

        bool fits = true;
        for (int c = 0; c < 3; c++)
        {
            bases.Values[3 + c] -= bases.Values[c];
            fits &= bases.Values[3 + c] is >= -4 and <= 3;
        }

        bases.Differential = fits || !allowFourBit;
        if (!fits && allowFourBit) FourBit(average, bases.Values);
        if (!fits && !allowFourBit) PullTogether(bases.Values);

        Widen(ref bases);
    }

    /// <summary>
    /// The average colour of each sub-block (three channels each); a sub-block without texels takes the other's.
    /// </summary>
    static void Averages(ReadOnlySpan<int> sums, bool flip, Span<int> average)
    {
        Span<int> counts = stackalloc int[2];
        for (int part = 0; part < 2; part++)
        {
            int a = flip ? part * 2 : part, b = flip ? part * 2 + 1 : part + 2;
            counts[part] = sums[a * 4 + 3] + sums[b * 4 + 3];
            for (int c = 0; c < 3 && counts[part] > 0; c++)
            {
                average[part * 3 + c] = (sums[a * 4 + c] + sums[b * 4 + c] + counts[part] / 2) / counts[part];
            }
        }

        if (counts[0] == 0) average[3..].CopyTo(average);
        if (counts[1] == 0) average[..3].CopyTo(average[3..]);
    }

    /// <summary>
    /// Both colours as four bits a channel.
    /// </summary>
    static void FourBit(ReadOnlySpan<int> average, Span<int> values)
    {
        NearestHue(average[..3], 15, values[..3]);
        NearestHue(average[3..], 15, values.Slice(3, 3));
    }

    /// <summary>
    /// <paramref name="average"/> stored in 0..<paramref name="top"/> a channel (31 or 15), each channel rounded down or up so that what
    /// is left over is as near as it can be the same on all three: a brightness table moves every channel alike, so it makes up a common
    /// remainder and leaves an uneven one as a tint over the whole sub-block.
    /// </summary>
    static void NearestHue(ReadOnlySpan<int> average, int top, Span<int> stored)
    {
        Span<int> left = stackalloc int[3];
        float bestScore = float.MaxValue;
        for (int ups = 0; ups < 8; ups++)
        {
            for (int c = 0; c < 3; c++)
            {
                int level = Math.Min(average[c] * top / 255 + (ups >> c & 1), top);
                left[c] = average[c] - (top == 31 ? level << 3 | level >> 2 : level * 17);
            }

            float common = (left[0] + left[1] + left[2]) / 3f;
            float score = 3 * (Square(left[0] - common) + Square(left[1] - common) + Square(left[2] - common)) + common * common;
            if (score >= bestScore) continue;

            bestScore = score;
            for (int c = 0; c < 3; c++) stored[c] = Math.Min(average[c] * top / 255 + (ups >> c & 1), top);
        }
    }

    /// <summary>
    /// <paramref name="value"/> squared.
    /// </summary>
    static float Square(float value) => value * value;

    /// <summary>
    /// Moves both five-bit colours towards each other, channel by channel, until the step from the first to the second is within -4..3.
    /// </summary>
    static void PullTogether(Span<int> values)
    {
        for (int c = 0; c < 3; c++)
        {
            int step = values[3 + c];
            int excess = step > 3 ? step - 3 : step < -4 ? step + 4 : 0;
            values[c] += excess / 2;
            values[3 + c] = step - excess;
        }
    }

    /// <summary>
    /// Fills in the eight-bit colours the decoder makes of the stored ones (bit replication).
    /// </summary>
    static void Widen(ref Bases bases)
    {
        for (int c = 0; c < 3; c++)
        {
            int first = bases.Values[c], second = bases.Values[3 + c];
            if (bases.Differential) second += first;

            bases.Values[6 + c] = bases.Differential ? first << 3 | first >> 2 : first * 17;
            bases.Values[9 + c] = bases.Differential ? second << 3 | second >> 2 : second * 17;
        }
    }

    /// <summary>
    /// The brightness table that fits sub-block <paramref name="part"/> best around <paramref name="colour"/>, its pixel indices put into
    /// <paramref name="indices"/> (high bits in the upper half, low bits in the lower) and its squared error added to
    /// <paramref name="error"/>. With <paramref name="zeroSmallStep"/> (a
    /// one-bit-alpha block with a transparent texel) the small step is 0 and transparent texels take <see cref="TransparentIndex"/>.
    /// </summary>
    static int BestTable(ReadOnlySpan<byte> texels, bool flip, int part, ReadOnlySpan<int> colour, int transparent, bool zeroSmallStep,
        ref uint indices, ref long error)
    {
        int best = 0;
        long bestError = long.MaxValue;
        uint bestIndices = 0;
        for (int table = 0; table < 8; table++)
        {
            int small = zeroSmallStep ? 0 : Steps[table * 2], large = Steps[table * 2 + 1];
            long tableError = FitTable(texels, flip, part, colour, transparent, small, large, bestError, out uint tableIndices);
            if (tableError >= bestError) continue;

            (best, bestError, bestIndices) = (table, tableError, tableIndices);
        }

        indices |= bestIndices;
        error += bestError;
        return best;
    }

    /// <summary>
    /// The squared error of sub-block <paramref name="part"/> with one table's steps, each texel on its nearest step, and the pixel
    /// indices that give it. Stops early once past <paramref name="limit"/>.
    /// </summary>
    static long FitTable(ReadOnlySpan<byte> texels, bool flip, int part, ReadOnlySpan<int> colour, int transparent, int small, int large,
        long limit, out uint indices)
    {
        long error = 0;
        indices = 0;
        for (int i = 0; i < 16 && error < limit; i++)
        {
            if ((flip ? i >> 3 : i >> 1 & 1) != part) continue;

            int pixel = PixelIndex(i);
            if ((transparent >> pixel & 1) != 0)
            {
                indices |= 1u << (16 + pixel);
                continue;
            }

            var texel = texels.Slice(i * 4, 3);
            int offset = texel[0] - colour[0] + texel[1] - colour[1] + texel[2] - colour[2];
            bool far = Math.Abs(offset) * 2 >= 3 * (small + large), down = offset < 0 && (far || small != 0);
            int step = far ? large : small;
            error += StepError(texel, colour, down ? -step : step);
            if (far) indices |= 1u << pixel;
            if (down) indices |= 1u << (16 + pixel);
        }

        return error;
    }

    /// <summary>
    /// The squared distance of <paramref name="texel"/> from <paramref name="colour"/> moved by <paramref name="step"/> on every channel
    /// and clamped as the decoder does.
    /// </summary>
    static int StepError(ReadOnlySpan<byte> texel, ReadOnlySpan<int> colour, int step)
    {
        int error = 0;
        for (int c = 0; c < 3; c++)
        {
            int difference = Math.Clamp(colour[c] + step, 0, 255) - texel[c];
            error += difference * difference;
        }

        return error;
    }

    /// <summary>
    /// Packs a colour block: three colour bytes, the two table numbers with the mode bit (differential, or opaque in the one-bit-alpha
    /// layout) and the flip bit, then the pixel indices' high and low bits, most significant byte first.
    /// </summary>
    static void WriteColour(in Bases bases, int table0, int table1, bool modeBit, bool flip, uint indices, Span<byte> block)
    {
        for (int c = 0; c < 3; c++)
        {
            int first = bases.Values[c], second = bases.Values[3 + c];
            block[c] = (byte)(bases.Differential ? first << 3 | second & 7 : first << 4 | second);
        }

        block[3] = (byte)(table0 << 5 | table1 << 2 | (modeBit ? 2 : 0) | (flip ? 1 : 0));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(block[4..], indices);
    }

    #endregion

    #region Planar blocks

    /// <summary>
    /// Writes the block in planar mode where that leaves less squared error than <paramref name="limit"/>: the colours at the block's
    /// origin and one block right and below it (red and blue six bits, green seven), every texel blended between them.
    /// </summary>
    static bool TryPlanar(ReadOnlySpan<byte> texels, long limit, Span<byte> block)
    {
        Span<int> corners = stackalloc int[9];
        for (int c = 0; c < 3; c++) FitPlane(texels, c, corners);

        if (PlaneError(texels, corners, limit) >= limit) return false;

        WritePlanar(corners, block);
        return true;
    }

    /// <summary>
    /// The least-squares plane through one channel of the texels, as the stored origin, right and lower corner values (at
    /// <paramref name="channel"/>, +3 and +6 of <paramref name="corners"/>).
    /// </summary>
    static void FitPlane(ReadOnlySpan<byte> texels, int channel, Span<int> corners)
    {
        float sum = 0, across = 0, down = 0;
        for (int i = 0; i < 16; i++)
        {
            int value = texels[i * 4 + channel];
            sum += value;
            across += ((i & 3) - 1.5f) * value;
            down += ((i >> 2) - 1.5f) * value;
        }

        // Sixteen texels at -1.5, -0.5, 0.5, 1.5 along each axis: the squared distances sum to 20.
        float slopeAcross = across / 20, slopeDown = down / 20, origin = sum / 16 - 1.5f * (slopeAcross + slopeDown);
        int top = channel == 1 ? 127 : 63;
        corners[channel] = Stored(origin, top);
        corners[3 + channel] = Stored(origin + 4 * slopeAcross, top);
        corners[6 + channel] = Stored(origin + 4 * slopeDown, top);
    }

    /// <summary>
    /// An eight-bit <paramref name="value"/> as the nearest of 0..<paramref name="top"/>.
    /// </summary>
    static int Stored(float value, int top) => (int)MathF.Round(Math.Clamp(value, 0, 255) * top / 255);

    /// <summary>
    /// The squared error of the texels against the plane the decoder draws from <paramref name="corners"/>. Stops early once past
    /// <paramref name="limit"/>.
    /// </summary>
    static long PlaneError(ReadOnlySpan<byte> texels, ReadOnlySpan<int> corners, long limit)
    {
        long error = 0;
        for (int c = 0; c < 3 && error < limit; c++)
        {
            int origin = WidePlanar(corners[c], c), right = WidePlanar(corners[3 + c], c), below = WidePlanar(corners[6 + c], c);
            for (int i = 0; i < 16; i++)
            {
                int value = Math.Clamp(((i & 3) * (right - origin) + (i >> 2) * (below - origin) + 4 * origin + 2) >> 2, 0, 255);
                error += (value - texels[i * 4 + c]) * (value - texels[i * 4 + c]);
            }
        }

        return error;
    }

    /// <summary>
    /// The eight-bit value the decoder makes of a stored planar value of <paramref name="channel"/> (bit replication from six or seven bits).
    /// </summary>
    static int WidePlanar(int stored, int channel) => channel == 1 ? stored << 1 | stored >> 6 : stored << 2 | stored >> 4;

    /// <summary>
    /// Packs a planar block. The mode is the differential layout whose blue byte reads as a base plus step outside 0..31 while red's and
    /// green's stay inside, so the three bytes' spare bits are set to make that so.
    /// </summary>
    static void WritePlanar(ReadOnlySpan<int> c, Span<byte> block)
    {
        block[0] = InRange((byte)(c[0] << 1 | c[1] >> 6), 0x80);
        block[1] = InRange((byte)((c[1] & 0x3F) << 1 | c[2] >> 5), 0x80);
        block[2] = OutOfRange((byte)(c[2] & 0x18 | c[2] >> 1 & 3));
        block[3] = (byte)((c[2] & 1) << 7 | c[3] >> 1 << 2 | 2 | c[3] & 1);
        block[4] = (byte)(c[4] << 1 | c[5] >> 5);
        block[5] = (byte)((c[5] & 0x1F) << 3 | c[6] >> 3);
        block[6] = (byte)((c[6] & 7) << 5 | c[7] >> 2);
        block[7] = (byte)((c[7] & 3) << 6 | c[8]);
    }

    /// <summary>
    /// Whether a colour byte read as five bits plus a signed three-bit step leaves 0..31.
    /// </summary>
    static bool Overflows(byte colour)
    {
        int sum = (colour >> 3) + ((colour & 7) >= 4 ? (colour & 7) - 8 : colour & 7);
        return sum is < 0 or > 31;
    }

    /// <summary>
    /// <paramref name="colour"/> with its spare bit (<paramref name="spare"/>) set where it would otherwise overflow.
    /// </summary>
    static byte InRange(byte colour, byte spare) => Overflows(colour) ? (byte)(colour | spare) : colour;

    /// <summary>
    /// The planar blue byte with its four spare bits (the top three and bit 2) set so that it overflows.
    /// </summary>
    static byte OutOfRange(byte colour)
    {
        for (int spare = 0; spare < 16; spare++)
        {
            byte candidate = (byte)(colour | (spare & 7) << 5 | (spare & 8) >> 1);
            if (Overflows(candidate)) return candidate;
        }

        throw new InvalidOperationException("no planar blue byte overflows");
    }

    #endregion

    #region Single-channel blocks

    /// <summary>
    /// EAC's sixteen tables of eight offsets, each multiplied by the block's multiplier and added to its base value.
    /// </summary>
    static ReadOnlySpan<sbyte> Offsets =>
    [
        -3, -6, -9, -15, 2, 5, 8, 14,
        -3, -7, -10, -13, 2, 6, 9, 12,
        -2, -5, -8, -13, 1, 4, 7, 12,
        -2, -4, -6, -13, 1, 3, 5, 12,
        -3, -6, -8, -12, 2, 5, 7, 11,
        -3, -7, -9, -11, 2, 6, 8, 10,
        -4, -7, -8, -11, 3, 6, 7, 10,
        -3, -5, -8, -11, 2, 4, 7, 10,
        -2, -6, -8, -10, 1, 5, 7, 9,
        -2, -5, -8, -10, 1, 4, 7, 9,
        -2, -4, -8, -10, 1, 3, 7, 9,
        -2, -5, -7, -10, 1, 4, 6, 9,
        -3, -4, -7, -10, 2, 3, 6, 9,
        -1, -2, -3, -10, 0, 1, 2, 9,
        -4, -6, -8, -9, 3, 5, 7, 8,
        -3, -5, -7, -9, 2, 4, 6, 8,
    ];

    /// <summary>
    /// The table whose fifth offset is 0: a block of one value stores it exactly.
    /// </summary>
    const int FlatTable = 13;

    /// <summary>
    /// The index of <see cref="FlatTable"/>'s zero offset.
    /// </summary>
    const int FlatIndex = 4;

    /// <summary>
    /// Encodes one channel of the texels as an EAC block (8 bytes): a base value, a multiplier and table number, and sixteen three-bit
    /// offset indices. The same eight-bit fit serves ETC2's alpha and R11 / RG11, whose 11-bit values are the eight-bit ones times eight
    /// (the multiplier is never 0, which R11 alone reads differently).
    /// </summary>
    static void EncodeChannel(ReadOnlySpan<byte> texels, int channel, Span<byte> block)
    {
        Span<byte> values = stackalloc byte[16];
        int low = 255, high = 0;
        for (int i = 0; i < 16; i++)
        {
            byte value = texels[i * 4 + channel];
            values[PixelIndex(i)] = value;
            low = Math.Min(low, value);
            high = Math.Max(high, value);
        }

        if (low == high)
        {
            WriteChannel(low, 1, FlatTable, FlatIndices, block);
            return;
        }

        var (start, multiplier, table, indices) = BestOffsets(values, low, high);
        WriteChannel(start, multiplier, table, indices, block);
    }

    /// <summary>
    /// Every pixel on <see cref="FlatIndex"/>.
    /// </summary>
    static ulong FlatIndices
    {
        get
        {
            ulong indices = 0;
            for (int pixel = 0; pixel < 16; pixel++) indices |= (ulong)FlatIndex << (45 - 3 * pixel);

            return indices;
        }
    }

    /// <summary>
    /// The base, multiplier, table and indices with the least squared error for <paramref name="values"/> spanning
    /// <paramref name="low"/>..<paramref name="high"/>: per table, the multiplier and base that stretch its offsets over that span.
    /// </summary>
    static (int Start, int Multiplier, int Table, ulong Indices) BestOffsets(ReadOnlySpan<byte> values, int low, int high)
    {
        (int Start, int Multiplier, int Table, ulong Indices) best = default;
        int bestError = int.MaxValue;
        for (int table = 0; table < 16; table++)
        {
            var offsets = Offsets.Slice(table * 8, 8);
            int least = offsets[3], most = offsets[7];
            int multiplier = Math.Clamp((high - low + (most - least) / 2) / (most - least), 1, 15);
            int start = Math.Clamp((low + high - (least + most) * multiplier + 1) / 2, 0, 255);
            int error = FitOffsets(values, offsets, start, multiplier, bestError, out ulong indices);
            if (error >= bestError) continue;

            (best, bestError) = ((start, multiplier, table, indices), error);
        }

        return best;
    }

    /// <summary>
    /// The squared error of <paramref name="values"/> on one table's offsets, each on its nearest, and the indices that give it. Stops
    /// early once past <paramref name="limit"/>.
    /// </summary>
    static int FitOffsets(ReadOnlySpan<byte> values, ReadOnlySpan<sbyte> offsets, int start, int multiplier, int limit, out ulong indices)
    {
        int error = 0;
        indices = 0;
        for (int pixel = 0; pixel < 16 && error < limit; pixel++)
        {
            int nearest = 0, nearestDistance = int.MaxValue;
            for (int index = 0; index < 8; index++)
            {
                int distance = Math.Abs(Math.Clamp(start + offsets[index] * multiplier, 0, 255) - values[pixel]);
                if (distance < nearestDistance) (nearest, nearestDistance) = (index, distance);
            }

            error += nearestDistance * nearestDistance;
            indices |= (ulong)nearest << (45 - 3 * pixel);
        }

        return error;
    }

    /// <summary>
    /// Packs an EAC block: the base, the multiplier and table in one byte, then the 48 bits of indices, pixel 0 first.
    /// </summary>
    static void WriteChannel(int start, int multiplier, int table, ulong indices, Span<byte> block)
    {
        block[0] = (byte)start;
        block[1] = (byte)(multiplier << 4 | table);
        for (int i = 0; i < 6; i++) block[2 + i] = (byte)(indices >> (40 - 8 * i));
    }

    #endregion
}
