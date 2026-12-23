#pragma warning disable CS0162, CS1574, CS9191, CS9195

using System.Buffers;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Diagnostics.CodeAnalysis;
using System.Text;
#if NET6_0_OR_GREATER
using System.Runtime.Intrinsics.X86;
using System.Runtime.Intrinsics;
#endif

namespace System // wa-o, System Namespace!?
{
    /// <summary>
    /// Represents a Universally Unique Lexicographically Sortable Identifier (ULID).
    /// Spec: https://github.com/ulid/spec
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    [DebuggerDisplay("{ToString(),nq}")]
    [TypeConverter(typeof(UlidTypeConverter))]
#if NETCOREAPP3_1_OR_GREATER
    [System.Text.Json.Serialization.JsonConverter(typeof(Cysharp.Serialization.Json.UlidJsonConverter))]
#endif
    public readonly partial struct Ulid : IEquatable<Ulid>, IComparable<Ulid>, IComparable
#if NET6_0_OR_GREATER
, ISpanFormattable
#endif
#if NET7_0_OR_GREATER
, ISpanParsable<Ulid>
#endif
#if NET8_0_OR_GREATER
, IUtf8SpanFormattable
#endif

    {
        // https://en.wikipedia.org/wiki/Base32
        static readonly char[] Base32Text = "0123456789ABCDEFGHJKMNPQRSTVWXYZ".ToCharArray();
        static readonly byte[] Base32Bytes = Encoding.UTF8.GetBytes(Base32Text);
        static readonly byte[] CharToBase32 = new byte[] { 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 255, 255, 255, 255, 255, 255, 255, 10, 11, 12, 13, 14, 15, 16, 17, 255, 18, 19, 255, 20, 21, 255, 22, 23, 24, 25, 26, 255, 27, 28, 29, 30, 31, 255, 255, 255, 255, 255, 255, 10, 11, 12, 13, 14, 15, 16, 17, 255, 18, 19, 255, 20, 21, 255, 22, 23, 24, 25, 26, 255, 27, 28, 29, 30, 31 };
        static readonly DateTimeOffset UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static readonly Ulid MinValue = new Ulid(UnixEpoch.ToUnixTimeMilliseconds(), new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });

        public static readonly Ulid MaxValue = new Ulid(DateTimeOffset.MaxValue.ToUnixTimeMilliseconds(), new byte[] { 255, 255, 255, 255, 255, 255, 255, 255, 255, 255 });

        public static readonly Ulid Empty = new Ulid();

        // Core

        // Timestamp(48bits)
        [FieldOffset(0)] readonly byte timestamp0;
        [FieldOffset(1)] readonly byte timestamp1;
        [FieldOffset(2)] readonly byte timestamp2;
        [FieldOffset(3)] readonly byte timestamp3;
        [FieldOffset(4)] readonly byte timestamp4;
        [FieldOffset(5)] readonly byte timestamp5;

        // Randomness(80bits)
        [FieldOffset(6)] readonly byte randomness0;
        [FieldOffset(7)] readonly byte randomness1;
        [FieldOffset(8)] readonly byte randomness2;
        [FieldOffset(9)] readonly byte randomness3;
        [FieldOffset(10)] readonly byte randomness4;
        [FieldOffset(11)] readonly byte randomness5;
        [FieldOffset(12)] readonly byte randomness6;
        [FieldOffset(13)] readonly byte randomness7;
        [FieldOffset(14)] readonly byte randomness8;
        [FieldOffset(15)] readonly byte randomness9;

        [IgnoreDataMember]
        public byte[] Random => new byte[]
        {
            randomness0,
            randomness1,
            randomness2,
            randomness3,
            randomness4,
            randomness5,
            randomness6,
            randomness7,
            randomness8,
            randomness9,
        };

        [IgnoreDataMember]
        public DateTimeOffset Time
        {
            get
            {
                if (BitConverter.IsLittleEndian)
                {
                    // |A|B|C|D|E|F|... -> |F|E|D|C|B|A|0|0|

                    // Lower |A|B|C|D| -> |D|C|B|A|
                    // Upper |E|F| -> |F|E|
                    // Time  |F|E| + |0|0|D|C|B|A|
                    var lower = Unsafe.ReadUnaligned<uint>(ref Unsafe.AsRef(this.timestamp0));
                    var upper = Unsafe.ReadUnaligned<ushort>(ref Unsafe.AsRef(this.timestamp4));
                    var time = (long)BinaryPrimitives.ReverseEndianness(upper) + (((long)BinaryPrimitives.ReverseEndianness(lower)) << 16);
                    return DateTimeOffset.FromUnixTimeMilliseconds(time);
                }
                else
                {
                    // |A|B|C|D|E|F|... -> |0|0|A|B|C|D|E|F|

                    // Upper |A|B|C|D|
                    // Lower |E|F|
                    // Time  |A|B|C|C|0|0| + |E|F|
                    var upper = Unsafe.ReadUnaligned<uint>(ref Unsafe.AsRef(this.timestamp0));
                    var lower = Unsafe.ReadUnaligned<ushort>(ref Unsafe.AsRef(this.timestamp4));
                    var time = ((long)upper << 16) + (long)lower;
                    return DateTimeOffset.FromUnixTimeMilliseconds(time);
                }
            }
        }

        internal Ulid(long timestampMilliseconds, XorShift64 random)
            : this()
        {
            unsafe
            {
                ref var firstByte = ref Unsafe.AsRef<byte>(Unsafe.AsPointer(ref timestampMilliseconds));
                if (BitConverter.IsLittleEndian)
                {
                    // Get memory in stack and copy to ulid(Little->Big reverse order).
                    this.timestamp0 = Unsafe.Add(ref firstByte, 5);
                    this.timestamp1 = Unsafe.Add(ref firstByte, 4);
                    this.timestamp2 = Unsafe.Add(ref firstByte, 3);
                    this.timestamp3 = Unsafe.Add(ref firstByte, 2);
                    this.timestamp4 = Unsafe.Add(ref firstByte, 1);
                    this.timestamp5 = Unsafe.Add(ref firstByte, 0);
                }
                else
                {
                    this.timestamp0 = Unsafe.Add(ref firstByte, 2);
                    this.timestamp1 = Unsafe.Add(ref firstByte, 3);
                    this.timestamp2 = Unsafe.Add(ref firstByte, 4);
                    this.timestamp3 = Unsafe.Add(ref firstByte, 5);
                    this.timestamp4 = Unsafe.Add(ref firstByte, 6);
                    this.timestamp5 = Unsafe.Add(ref firstByte, 7);
                }
            }

            // Get first byte of randomness from Ulid Struct.
            Unsafe.WriteUnaligned(ref randomness0, random.Next()); // randomness0~7(but use 0~1 only)
            Unsafe.WriteUnaligned(ref randomness2, random.Next()); // randomness2~9
        }

        internal Ulid(long timestampMilliseconds, ReadOnlySpan<byte> randomness)
            : this()
        {
            unsafe
            {
                ref var firstByte = ref Unsafe.AsRef<byte>(Unsafe.AsPointer(ref timestampMilliseconds));
                if (BitConverter.IsLittleEndian)
                {
                    // Get memory in stack and copy to ulid(Little->Big reverse order).
                    this.timestamp0 = Unsafe.Add(ref firstByte, 5);
                    this.timestamp1 = Unsafe.Add(ref firstByte, 4);
                    this.timestamp2 = Unsafe.Add(ref firstByte, 3);
                    this.timestamp3 = Unsafe.Add(ref firstByte, 2);
                    this.timestamp4 = Unsafe.Add(ref firstByte, 1);
                    this.timestamp5 = Unsafe.Add(ref firstByte, 0);
                }
                else
                {
                    this.timestamp0 = Unsafe.Add(ref firstByte, 2);
                    this.timestamp1 = Unsafe.Add(ref firstByte, 3);
                    this.timestamp2 = Unsafe.Add(ref firstByte, 4);
                    this.timestamp3 = Unsafe.Add(ref firstByte, 5);
                    this.timestamp4 = Unsafe.Add(ref firstByte, 6);
                    this.timestamp5 = Unsafe.Add(ref firstByte, 7);
                }
            }

            ref var src = ref MemoryMarshal.GetReference(randomness); // length = 10
            randomness0 = randomness[0];
            randomness1 = randomness[1];
            Unsafe.WriteUnaligned(ref randomness2, Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref src, 2))); // randomness2~randomness9
        }

        public Ulid(ReadOnlySpan<byte> bytes)
            : this()
        {
            if (bytes.Length != 16) throw new ArgumentException("invalid bytes length, length:" + bytes.Length);

            ref var src = ref MemoryMarshal.GetReference(bytes);
            Unsafe.WriteUnaligned(ref timestamp0, Unsafe.ReadUnaligned<ulong>(ref src)); // timestamp0~randomness1
            Unsafe.WriteUnaligned(ref randomness2, Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref src, 8))); // randomness2~randomness9
        }

        // HACK: We assume the layout of a Guid is the following:
        // Int32, Int16, Int16, Int8, Int8, Int8, Int8, Int8, Int8, Int8, Int8
        // source: https://github.com/dotnet/runtime/blob/4f9ae42d861fcb4be2fcd5d3d55d5f227d30e723/src/libraries/System.Private.CoreLib/src/System/Guid.cs
        public Ulid(Guid guid)
        {
#if NET6_0_OR_GREATER
            if (IsVector128Supported && BitConverter.IsLittleEndian)
            {
                var vector = Unsafe.As<Guid, Vector128<byte>>(ref guid);
                var shuffled = Shuffle(vector, Vector128.Create((byte)3, 2, 1, 0, 5, 4, 7, 6, 8, 9, 10, 11, 12, 13, 14, 15));

                this = Unsafe.As<Vector128<byte>, Ulid>(ref shuffled);
                return;
            }
#endif
            Span<byte> buf = stackalloc byte[16];
            if (BitConverter.IsLittleEndian)
            {
                // |A|B|C|D|E|F|G|H|I|J|K|L|M|N|O|P|
                // |D|C|B|A|...
                //      ...|F|E|H|G|...
                //              ...|I|J|K|L|M|N|O|P|
                ref var ptr = ref Unsafe.As<Guid, uint>(ref guid);
                var lower = BinaryPrimitives.ReverseEndianness(ptr);
                MemoryMarshal.Write(buf, ref lower);

                ptr = ref Unsafe.Add(ref ptr, 1);
                var upper = ((ptr & 0x00_FF_00_FF) << 8) | ((ptr & 0xFF_00_FF_00) >> 8);
                MemoryMarshal.Write(buf.Slice(4), ref upper);

                var upperBytes = Unsafe.ReadUnaligned<ulong>(ref Unsafe.As<uint, byte>(ref Unsafe.Add(ref ptr, 1)));
                MemoryMarshal.Write(buf.Slice(8), ref upperBytes);
            }
            else
            {
                MemoryMarshal.Write(buf, ref guid);
            }

            this = MemoryMarshal.Read<Ulid>(buf);
        }

        // Factory

        public static Ulid NewUlid()
        {
            return new Ulid(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), RandomProvider.GetXorShift64());
        }

        /// <exception cref="ArgumentOutOfRangeException"><paramref name="timestamp"/> is before the Unix epoch, Ulid can not represent it.</exception>
        public static Ulid NewUlid(DateTimeOffset timestamp)
        {
            return new Ulid(GetTimestampMilliseconds(timestamp), RandomProvider.GetXorShift64());
        }

        /// <exception cref="ArgumentOutOfRangeException"><paramref name="timestamp"/> is before the Unix epoch, Ulid can not represent it.</exception>
        public static Ulid NewUlid(DateTimeOffset timestamp, ReadOnlySpan<byte> randomness)
        {
            if (randomness.Length != 10) throw new ArgumentException("invalid randomness length, length:" + randomness.Length);
            return new Ulid(GetTimestampMilliseconds(timestamp), randomness);
        }

        static long GetTimestampMilliseconds(DateTimeOffset timestamp)
        {
            var milliseconds = timestamp.ToUnixTimeMilliseconds();
            if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(timestamp), timestamp, "timestamp must not be before the Unix epoch(1970-01-01T00:00:00Z).");
            return milliseconds;
        }

        public static Ulid Parse(string base32)
        {
            return Parse(base32.AsSpan());
        }

        public static Ulid Parse(ReadOnlySpan<char> base32)
        {
            if (!TryParseCore(base32, out var ulid)) ThrowInvalidBase32(base32.Length);
            return ulid;
        }

        public static Ulid Parse(ReadOnlySpan<byte> base32)
        {
            if (!TryParseCore(base32, out var ulid)) ThrowInvalidBase32(base32.Length);
            return ulid;
        }

        public static bool TryParse(string base32, out Ulid ulid)
        {
            return TryParse(base32.AsSpan(), out ulid);
        }

        public static bool TryParse(ReadOnlySpan<char> base32, out Ulid ulid)
        {
            return TryParseCore(base32, out ulid);
        }

        public static bool TryParse(ReadOnlySpan<byte> base32, out Ulid ulid)
        {
            return TryParseCore(base32, out ulid);
        }

        static void ThrowInvalidBase32(int length)
        {
            if (length != 26) throw new ArgumentException("invalid base32 length, length:" + length);
            throw new ArgumentException("invalid base32 string, it contains an invalid character or is larger than 7ZZZZZZZZZZZZZZZZZZZZZZZZZ.");
        }

        // T is char or byte(UTF-8).
        static bool TryParseCore<T>(ReadOnlySpan<T> base32, out Ulid ulid)
            where T : struct
        {
            if (base32.Length != 26)
            {
                ulid = default(Ulid);
                return false;
            }

            // unroll-code is based on NUlid.

            var c25 = GetBase32Value(base32[25]); // eliminate bounds-check of span
            var c0 = GetBase32Value(base32[0]);
            var c1 = GetBase32Value(base32[1]);
            var c2 = GetBase32Value(base32[2]);
            var c3 = GetBase32Value(base32[3]);
            var c4 = GetBase32Value(base32[4]);
            var c5 = GetBase32Value(base32[5]);
            var c6 = GetBase32Value(base32[6]);
            var c7 = GetBase32Value(base32[7]);
            var c8 = GetBase32Value(base32[8]);
            var c9 = GetBase32Value(base32[9]);
            var c10 = GetBase32Value(base32[10]);
            var c11 = GetBase32Value(base32[11]);
            var c12 = GetBase32Value(base32[12]);
            var c13 = GetBase32Value(base32[13]);
            var c14 = GetBase32Value(base32[14]);
            var c15 = GetBase32Value(base32[15]);
            var c16 = GetBase32Value(base32[16]);
            var c17 = GetBase32Value(base32[17]);
            var c18 = GetBase32Value(base32[18]);
            var c19 = GetBase32Value(base32[19]);
            var c20 = GetBase32Value(base32[20]);
            var c21 = GetBase32Value(base32[21]);
            var c22 = GetBase32Value(base32[22]);
            var c23 = GetBase32Value(base32[23]);
            var c24 = GetBase32Value(base32[24]);

            // 26 characters are 130 bits but Ulid is 128 bits, so the first character must be 0-7.
            // GetBase32Value returns 255 for the invalid character.
            if (c0 > 7 || (c1 | c2 | c3 | c4 | c5 | c6 | c7 | c8 | c9 | c10 | c11 | c12
                | c13 | c14 | c15 | c16 | c17 | c18 | c19 | c20 | c21 | c22 | c23 | c24 | c25) > 31)
            {
                ulid = default(Ulid);
                return false;
            }

            Span<byte> buf = stackalloc byte[16];

            buf[15] = (byte)((c24 << 5) | c25); // eliminate bounds-check of span

            // timestamp
            buf[0] = (byte)((c0 << 5) | c1);
            buf[1] = (byte)((c2 << 3) | (c3 >> 2));
            buf[2] = (byte)((c3 << 6) | (c4 << 1) | (c5 >> 4));
            buf[3] = (byte)((c5 << 4) | (c6 >> 1));
            buf[4] = (byte)((c6 << 7) | (c7 << 2) | (c8 >> 3));
            buf[5] = (byte)((c8 << 5) | c9);

            // randomness
            buf[6] = (byte)((c10 << 3) | (c11 >> 2));
            buf[7] = (byte)((c11 << 6) | (c12 << 1) | (c13 >> 4));
            buf[8] = (byte)((c13 << 4) | (c14 >> 1));
            buf[9] = (byte)((c14 << 7) | (c15 << 2) | (c16 >> 3));
            buf[10] = (byte)((c16 << 5) | c17);
            buf[11] = (byte)((c18 << 3) | (c19 >> 2));
            buf[12] = (byte)((c19 << 6) | (c20 << 1) | (c21 >> 4));
            buf[13] = (byte)((c21 << 4) | (c22 >> 1));
            buf[14] = (byte)((c22 << 7) | (c23 << 2) | (c24 >> 3));

            ulid = MemoryMarshal.Read<Ulid>(buf);
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static uint GetBase32Value<T>(T c)
            where T : struct
        {
            var table = CharToBase32;
            var index = Unsafe.SizeOf<T>() == 1 ? (uint)Unsafe.As<T, byte>(ref c) : (uint)Unsafe.As<T, char>(ref c);
            return index < (uint)table.Length ? table[index] : 255u;
        }

        // Convert

        public byte[] ToByteArray()
        {
            var bytes = new byte[16];
            Unsafe.WriteUnaligned(ref bytes[0], this);
            return bytes;
        }

        public bool TryWriteBytes(Span<byte> destination)
        {
            if (destination.Length < 16)
            {
                return false;
            }

            Unsafe.WriteUnaligned(ref MemoryMarshal.GetReference(destination), this);
            return true;
        }

        public string ToBase64(Base64FormattingOptions options = Base64FormattingOptions.None)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(16);
            try
            {
                TryWriteBytes(buffer);
                return Convert.ToBase64String(buffer, 0, 16, options);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        public bool TryWriteStringify(Span<byte> span)
        {
            if (span.Length < 26) return false;

            span[25] = Base32Bytes[randomness9 & 31]; // eliminate bounds-check of span

            // timestamp
            span[0] = Base32Bytes[(timestamp0 & 224) >> 5];
            span[1] = Base32Bytes[timestamp0 & 31];
            span[2] = Base32Bytes[(timestamp1 & 248) >> 3];
            span[3] = Base32Bytes[((timestamp1 & 7) << 2) | ((timestamp2 & 192) >> 6)];
            span[4] = Base32Bytes[(timestamp2 & 62) >> 1];
            span[5] = Base32Bytes[((timestamp2 & 1) << 4) | ((timestamp3 & 240) >> 4)];
            span[6] = Base32Bytes[((timestamp3 & 15) << 1) | ((timestamp4 & 128) >> 7)];
            span[7] = Base32Bytes[(timestamp4 & 124) >> 2];
            span[8] = Base32Bytes[((timestamp4 & 3) << 3) | ((timestamp5 & 224) >> 5)];
            span[9] = Base32Bytes[timestamp5 & 31];

            // randomness
            span[10] = Base32Bytes[(randomness0 & 248) >> 3];
            span[11] = Base32Bytes[((randomness0 & 7) << 2) | ((randomness1 & 192) >> 6)];
            span[12] = Base32Bytes[(randomness1 & 62) >> 1];
            span[13] = Base32Bytes[((randomness1 & 1) << 4) | ((randomness2 & 240) >> 4)];
            span[14] = Base32Bytes[((randomness2 & 15) << 1) | ((randomness3 & 128) >> 7)];
            span[15] = Base32Bytes[(randomness3 & 124) >> 2];
            span[16] = Base32Bytes[((randomness3 & 3) << 3) | ((randomness4 & 224) >> 5)];
            span[17] = Base32Bytes[randomness4 & 31];
            span[18] = Base32Bytes[(randomness5 & 248) >> 3];
            span[19] = Base32Bytes[((randomness5 & 7) << 2) | ((randomness6 & 192) >> 6)];
            span[20] = Base32Bytes[(randomness6 & 62) >> 1];
            span[21] = Base32Bytes[((randomness6 & 1) << 4) | ((randomness7 & 240) >> 4)];
            span[22] = Base32Bytes[((randomness7 & 15) << 1) | ((randomness8 & 128) >> 7)];
            span[23] = Base32Bytes[(randomness8 & 124) >> 2];
            span[24] = Base32Bytes[((randomness8 & 3) << 3) | ((randomness9 & 224) >> 5)];

            return true;
        }

        public bool TryWriteStringify(Span<char> span)
        {
            if (span.Length < 26) return false;

            span[25] = Base32Text[randomness9 & 31]; // eliminate bounds-check of span

            // timestamp
            span[0] = Base32Text[(timestamp0 & 224) >> 5];
            span[1] = Base32Text[timestamp0 & 31];
            span[2] = Base32Text[(timestamp1 & 248) >> 3];
            span[3] = Base32Text[((timestamp1 & 7) << 2) | ((timestamp2 & 192) >> 6)];
            span[4] = Base32Text[(timestamp2 & 62) >> 1];
            span[5] = Base32Text[((timestamp2 & 1) << 4) | ((timestamp3 & 240) >> 4)];
            span[6] = Base32Text[((timestamp3 & 15) << 1) | ((timestamp4 & 128) >> 7)];
            span[7] = Base32Text[(timestamp4 & 124) >> 2];
            span[8] = Base32Text[((timestamp4 & 3) << 3) | ((timestamp5 & 224) >> 5)];
            span[9] = Base32Text[timestamp5 & 31];

            // randomness
            span[10] = Base32Text[(randomness0 & 248) >> 3];
            span[11] = Base32Text[((randomness0 & 7) << 2) | ((randomness1 & 192) >> 6)];
            span[12] = Base32Text[(randomness1 & 62) >> 1];
            span[13] = Base32Text[((randomness1 & 1) << 4) | ((randomness2 & 240) >> 4)];
            span[14] = Base32Text[((randomness2 & 15) << 1) | ((randomness3 & 128) >> 7)];
            span[15] = Base32Text[(randomness3 & 124) >> 2];
            span[16] = Base32Text[((randomness3 & 3) << 3) | ((randomness4 & 224) >> 5)];
            span[17] = Base32Text[randomness4 & 31];
            span[18] = Base32Text[(randomness5 & 248) >> 3];
            span[19] = Base32Text[((randomness5 & 7) << 2) | ((randomness6 & 192) >> 6)];
            span[20] = Base32Text[(randomness6 & 62) >> 1];
            span[21] = Base32Text[((randomness6 & 1) << 4) | ((randomness7 & 240) >> 4)];
            span[22] = Base32Text[((randomness7 & 15) << 1) | ((randomness8 & 128) >> 7)];
            span[23] = Base32Text[(randomness8 & 124) >> 2];
            span[24] = Base32Text[((randomness8 & 3) << 3) | ((randomness9 & 224) >> 5)];

            return true;
        }

        public override string ToString()
        {
#if NETCOREAPP2_1_OR_GREATER
            return string.Create<Ulid>(26, this, (span, state) =>
            {
                state.TryWriteStringify(span);
            });
#else
            Span<char> span = stackalloc char[26];
            TryWriteStringify(span);
            unsafe
            {
                return new string((char*)Unsafe.AsPointer(ref MemoryMarshal.GetReference(span)), 0, 26);
            }
#endif
        }

        //
        //ISpanFormattable
        //
        public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider provider)
        {
            if (TryWriteStringify(destination))
            {
                charsWritten = 26;
                return true;
            }
            else
            {
                charsWritten = 0;
                return false;
            }
        }

        public string ToString(string format, IFormatProvider formatProvider) => ToString();

        //
        // IParsable
        //
        /// <inheritdoc cref="IParsable{TSelf}.Parse(string, IFormatProvider?)" />
        public static Ulid Parse(string s, IFormatProvider provider) => Parse(s);

        /// <inheritdoc cref="IParsable{TSelf}.TryParse(string?, IFormatProvider?, out TSelf)" />
        public static bool TryParse(
#if NETSTANDARD2_1_OR_GREATER
            [NotNullWhen(true)] string s,
#else
            string s,
#endif
            IFormatProvider provider, out Ulid result) => TryParse(s, out result);

        //
        // ISpanParsable
        //
        /// <inheritdoc cref="ISpanParsable{TSelf}.Parse(ReadOnlySpan{char}, IFormatProvider?)" />
        public static Ulid Parse(ReadOnlySpan<char> s, IFormatProvider provider) => Parse(s);

        /// <inheritdoc cref="ISpanParsable{TSelf}.TryParse(ReadOnlySpan{char}, IFormatProvider?, out TSelf)" />
        public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider provider, out Ulid result) => TryParse(s, out result);

        //
        // IUtf8SpanFormattable
        //
        public bool TryFormat(Span<byte> destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider provider)
        {
            if (TryWriteStringify(destination))
            {
                bytesWritten = 26;
                return true;
            }
            bytesWritten = 0;
            return false;
        }

        // Comparable/Equatable

        public override int GetHashCode()
        {
            ref var rA = ref Unsafe.As<Ulid, byte>(ref Unsafe.AsRef(in this));
            return Unsafe.ReadUnaligned<int>(ref rA)
                ^ Unsafe.ReadUnaligned<int>(ref Unsafe.Add(ref rA, 4))
                ^ Unsafe.ReadUnaligned<int>(ref Unsafe.Add(ref rA, 8))
                ^ Unsafe.ReadUnaligned<int>(ref Unsafe.Add(ref rA, 12));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool EqualsCore(in Ulid left, in Ulid right)
        {
#if NET7_0_OR_GREATER
            if (Vector128.IsHardwareAccelerated)
            {
                return Unsafe.As<Ulid, Vector128<byte>>(ref Unsafe.AsRef(in left)) == Unsafe.As<Ulid, Vector128<byte>>(ref Unsafe.AsRef(in right));
            }
#endif
#if NET6_0_OR_GREATER
            if (Sse2.IsSupported)
            {
                var vA = Unsafe.As<Ulid, Vector128<byte>>(ref Unsafe.AsRef(in left));
                var vB = Unsafe.As<Ulid, Vector128<byte>>(ref Unsafe.AsRef(in right));
                var cmp = Sse2.CompareEqual(vA, vB);
                return Sse2.MoveMask(cmp) == 0xFFFF;
            }
#endif

            // Ulid has no alignment, so it must be read as unaligned(some ARMv7 devices crash with SIGBUS).
            ref var rA = ref Unsafe.As<Ulid, byte>(ref Unsafe.AsRef(in left));
            ref var rB = ref Unsafe.As<Ulid, byte>(ref Unsafe.AsRef(in right));

            // Compare each element
            return Unsafe.ReadUnaligned<long>(ref rA) == Unsafe.ReadUnaligned<long>(ref rB)
                && Unsafe.ReadUnaligned<long>(ref Unsafe.Add(ref rA, 8)) == Unsafe.ReadUnaligned<long>(ref Unsafe.Add(ref rB, 8));
        }

        public bool Equals(Ulid other) => EqualsCore(this, other);

        public override bool Equals(object obj) => (obj is Ulid other) && EqualsCore(this, other);

        public static bool operator ==(Ulid a, Ulid b) => EqualsCore(a, b);

        public static bool operator !=(Ulid a, Ulid b) => !EqualsCore(a, b);

        public static bool operator <(Ulid a, Ulid b) => a.CompareTo(b) < 0;

        public static bool operator >(Ulid a, Ulid b) => a.CompareTo(b) > 0;

        public static bool operator <=(Ulid a, Ulid b) => a.CompareTo(b) <= 0;

        public static bool operator >=(Ulid a, Ulid b) => a.CompareTo(b) >= 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetResult(byte me, byte them) => me < them ? -1 : 1;

        public int CompareTo(Ulid other)
        {
            if (this.timestamp0 != other.timestamp0) return GetResult(this.timestamp0, other.timestamp0);
            if (this.timestamp1 != other.timestamp1) return GetResult(this.timestamp1, other.timestamp1);
            if (this.timestamp2 != other.timestamp2) return GetResult(this.timestamp2, other.timestamp2);
            if (this.timestamp3 != other.timestamp3) return GetResult(this.timestamp3, other.timestamp3);
            if (this.timestamp4 != other.timestamp4) return GetResult(this.timestamp4, other.timestamp4);
            if (this.timestamp5 != other.timestamp5) return GetResult(this.timestamp5, other.timestamp5);

            if (this.randomness0 != other.randomness0) return GetResult(this.randomness0, other.randomness0);
            if (this.randomness1 != other.randomness1) return GetResult(this.randomness1, other.randomness1);
            if (this.randomness2 != other.randomness2) return GetResult(this.randomness2, other.randomness2);
            if (this.randomness3 != other.randomness3) return GetResult(this.randomness3, other.randomness3);
            if (this.randomness4 != other.randomness4) return GetResult(this.randomness4, other.randomness4);
            if (this.randomness5 != other.randomness5) return GetResult(this.randomness5, other.randomness5);
            if (this.randomness6 != other.randomness6) return GetResult(this.randomness6, other.randomness6);
            if (this.randomness7 != other.randomness7) return GetResult(this.randomness7, other.randomness7);
            if (this.randomness8 != other.randomness8) return GetResult(this.randomness8, other.randomness8);
            if (this.randomness9 != other.randomness9) return GetResult(this.randomness9, other.randomness9);

            return 0;
        }

        public int CompareTo(object value)
        {
            if (value == null)
            {
                return 1;
            }

            if (value is Ulid ulid)
            {
                return this.CompareTo(ulid);
            }
            throw new ArgumentException("Object must be of type ULID.", nameof(value));
        }

        public static explicit operator Guid(Ulid _this)
        {
            return _this.ToGuid();
        }

        /// <summary>
        /// Convert this <c>Ulid</c> value to a <c>Guid</c> value with the same comparability.
        /// </summary>
        /// <remarks>
        /// The byte arrangement between Ulid and Guid is not preserved.
        /// </remarks>
        /// <returns>The converted <c>Guid</c> value</returns>
        public Guid ToGuid()
        {
#if NET6_0_OR_GREATER
            if (IsVector128Supported && BitConverter.IsLittleEndian)
            {
                var vector = Unsafe.As<Ulid, Vector128<byte>>(ref Unsafe.AsRef(in this));
                var shuffled = Shuffle(vector, Vector128.Create((byte)3, 2, 1, 0, 5, 4, 7, 6, 8, 9, 10, 11, 12, 13, 14, 15));

                return Unsafe.As<Vector128<byte>, Guid>(ref shuffled);
            }
#endif
            Span<byte> buf = stackalloc byte[16];
            if (BitConverter.IsLittleEndian)
            {
                // |A|B|C|D|E|F|G|H|I|J|K|L|M|N|O|P|
                // |D|C|B|A|...
                //      ...|F|E|H|G|...
                //              ...|I|J|K|L|M|N|O|P|
                // Ulid has no alignment, so it must be read as unaligned(some ARMv7 devices crash with SIGBUS).
                ref var ptr = ref Unsafe.As<Ulid, byte>(ref Unsafe.AsRef(in this));
                var lower = BinaryPrimitives.ReverseEndianness(Unsafe.ReadUnaligned<uint>(ref ptr));
                MemoryMarshal.Write(buf, ref lower);

                var middle = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref ptr, 4));
                var upper = ((middle & 0x00_FF_00_FF) << 8) | ((middle & 0xFF_00_FF_00) >> 8);
                MemoryMarshal.Write(buf.Slice(4), ref upper);

                var upperBytes = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref ptr, 8));
                MemoryMarshal.Write(buf.Slice(8), ref upperBytes);
            }
            else
            {
                MemoryMarshal.Write(buf, ref Unsafe.AsRef(in this));
            }

            return MemoryMarshal.Read<Guid>(buf);
        }

#if NET6_0_OR_GREATER
        private static bool IsVector128Supported
        {
            get
            {
#if NET7_0_OR_GREATER
                return Vector128.IsHardwareAccelerated;
#else
                return Ssse3.IsSupported; // required by Shuffle
#endif
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector128<byte> Shuffle(Vector128<byte> value, Vector128<byte> mask)
        {
            Debug.Assert(BitConverter.IsLittleEndian);
            Debug.Assert(IsVector128Supported);

#if NET7_0_OR_GREATER
            if (Vector128.IsHardwareAccelerated)
            {
                return Vector128.Shuffle(value, mask);
            }
#endif
            if (Ssse3.IsSupported)
            {
                return Ssse3.Shuffle(value, mask);
            }
            throw new NotImplementedException();
        }
#endif
    }
}
