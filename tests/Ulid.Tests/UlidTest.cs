using System;
using System.Linq;
using FluentAssertions;
using Xunit;

namespace UlidTests
{
    public class UlidTest
    {
        [Fact]
        public void New_ByteEquals_ToString_Equals()
        {
            for (int i = 0; i < 100; i++)
            {
                {
                    var ulid = Ulid.NewUlid();
                    var nulid = new NUlid.Ulid(ulid.ToByteArray());

                    ulid.ToByteArray().Should().BeEquivalentTo(nulid.ToByteArray());
                    ulid.ToString().Should().Be(nulid.ToString());
                    ulid.Equals(ulid).Should().BeTrue();
                    ulid.Equals(Ulid.NewUlid()).Should().BeFalse();
                }
                {
                    var nulid = NUlid.Ulid.NewUlid();
                    var ulid = new Ulid(nulid.ToByteArray());

                    ulid.ToByteArray().Should().BeEquivalentTo(nulid.ToByteArray());
                    ulid.ToString().Should().Be(nulid.ToString());
                    ulid.Equals(ulid).Should().BeTrue();
                    ulid.Equals(Ulid.NewUlid()).Should().BeFalse();
                }
            }
        }

        [Fact]
        public void Compare_Time()
        {
            var times = new DateTimeOffset[]
            {
                new DateTime(2012,12,4),
                new DateTime(2011,12,31),
                new DateTime(2012,1,5),
                new DateTime(2013,12,4),
                new DateTime(2016,12,4),
            };

            times.Select(x => Ulid.NewUlid(x)).OrderBy(x => x).Select(x => x.Time).Should().BeEquivalentTo(times.OrderBy(x => x));
        }

        [Fact]
        public void HashCode()
        {
            var ulid = Ulid.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAV");

            Assert.Equal(-1363483029, ulid.GetHashCode());
        }

        [Fact]
        public void Parse()
        {
            for (int i = 0; i < 100; i++)
            {
                var nulid = NUlid.Ulid.NewUlid();
                Ulid.Parse(nulid.ToString()).ToByteArray().Should().BeEquivalentTo(nulid.ToByteArray());
            }
        }

        [Fact]
        public void Randomness()
        {
            var d = DateTime.Parse("1970/1/1 00:00:00Z");
            var r = new byte[10];
            var first = Ulid.NewUlid(d, r);
            var second = Ulid.NewUlid(d, r);
            first.ToString().Should().BeEquivalentTo(second.ToString());
            // Console.WriteLine($"first={first.ToString()}, second={second.ToString()}");
        }

        [Fact]
        public void GuidInterop()
        {
            var ulid = Ulid.NewUlid();
            var guid = ulid.ToGuid();
            var ulid2 = new Ulid(guid);

            ulid2.Should().BeEquivalentTo(ulid, "a Ulid-Guid roundtrip should result in identical values");
        }

        [Fact]
        public void UlidCompareTo()
        {
            var largeUlid = Ulid.MaxValue;
            var smallUlid = Ulid.MinValue;

            largeUlid.CompareTo(smallUlid).Should().Be(1);
            smallUlid.CompareTo(largeUlid).Should().Be(-1);
            smallUlid.CompareTo(smallUlid).Should().Be(0);

            object smallObject = (object)smallUlid;
            largeUlid.CompareTo(smallUlid).Should().Be(1);
            largeUlid.CompareTo(null).Should().Be(1);
            largeUlid.Invoking(u=> u.CompareTo("")).Should().Throw<ArgumentException>();
        }

        [Fact]
        public void GuidComparison()
        {
            var data_smaller = new byte[] { 0, 255, 255, 255, 255, 255, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 };
            var data_larger = new byte[] { 1, 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 };
            var ulid_smaller = new Ulid(data_smaller);
            var ulid_larger = new Ulid(data_larger);

            var guid_smaller = ulid_smaller.ToGuid();
            var guid_larger = ulid_larger.ToGuid();

            ulid_smaller.CompareTo(ulid_larger).Should().BeLessThan(0, "a Ulid comparison should compare byte to byte");
            guid_smaller.CompareTo(guid_larger).Should().BeLessThan(0, "a Ulid to Guid cast should preserve order");
        }

        [Fact]
        public void UlidParseRejectsInvalidStrings()
        {
            Assert.Throws<ArgumentException>(() => Ulid.Parse("1234"));
            Assert.Throws<ArgumentException>(() => Ulid.Parse(Guid.NewGuid().ToString()));
        }

        [Fact]
        public void UlidTryParseFailsForInvalidStrings()
        {
            Assert.False(Ulid.TryParse("1234", out _));
            Assert.False(Ulid.TryParse(Guid.NewGuid().ToString(), out _));
        }

        [Theory]
        // I, L, O, U are not in the alphabet
        [InlineData("01ARZ3NDEITSV4RRFFQ69G5FAV")]
        [InlineData("01ARZ3NDELTSV4RRFFQ69G5FAV")]
        [InlineData("01ARZ3NDEOTSV4RRFFQ69G5FAV")]
        [InlineData("01ARZ3NDEUTSV4RRFFQ69G5FAV")]
        [InlineData("01arz3ndeutsv4rrffq69g5fav")]
        [InlineData(",,,,,,,,,,,,,,,,,,,,,,,,,,")]
        [InlineData("01ARZ3NDE{TSV4RRFFQ69G5FAV")]
        [InlineData("01ARZ3NDE\u3042TSV4RRFFQ69G5FAV")]
        // the lower byte is '0'
        [InlineData("01ARZ3NDE\u0130TSV4RRFFQ69G5FAV")]
        // larger than 128 bits
        [InlineData("80000000000000000000000000")]
        [InlineData("ZZZZZZZZZZZZZZZZZZZZZZZZZZ")]
        public void ParseRejectsInvalidCharacters(string value)
        {
            var utf8 = System.Text.Encoding.UTF8.GetBytes(value);

            Assert.Throws<ArgumentException>(() => Ulid.Parse(value));
            Assert.Throws<ArgumentException>(() => Ulid.Parse(utf8));

            Ulid.TryParse(value, out var ulid).Should().BeFalse();
            ulid.Should().Be(default(Ulid));
            Ulid.TryParse(utf8, out ulid).Should().BeFalse();
            ulid.Should().Be(default(Ulid));
        }

        [Fact]
        public void ParseChecksAllPositions()
        {
            const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZabcdefghjkmnpqrstvwxyz";

            for (int i = 0; i < 26; i++)
            {
                for (int c = 0; c <= 255; c++)
                {
                    var chars = "01ARZ3NDEKTSV4RRFFQ69G5FAV".ToCharArray();
                    chars[i] = (char)c;
                    var bytes = chars.Select(x => (byte)x).ToArray();

                    var expected = Alphabet.IndexOf((char)c) >= 0 && (i != 0 || c <= '7');
                    Ulid.TryParse(chars, out var fromChars).Should().Be(expected);
                    Ulid.TryParse(bytes, out var fromBytes).Should().Be(expected);

                    if (expected)
                    {
                        fromChars.ToString().Should().Be(new string(chars).ToUpperInvariant());
                        fromBytes.Should().Be(fromChars);
                    }
                }
            }
        }

        [Fact]
        public void ParseLargest()
        {
            var ulid = Ulid.Parse("7ZZZZZZZZZZZZZZZZZZZZZZZZZ");
            ulid.ToByteArray().Should().OnlyContain(x => x == 255);
            ulid.ToString().Should().Be("7ZZZZZZZZZZZZZZZZZZZZZZZZZ");
        }

        [Fact]
        public void NewUlidRejectsTimestampBeforeUnixEpoch()
        {
            var epoch = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);

            Assert.Throws<ArgumentOutOfRangeException>(() => Ulid.NewUlid(default(DateTimeOffset)));
            Assert.Throws<ArgumentOutOfRangeException>(() => Ulid.NewUlid(epoch.AddMilliseconds(-1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => Ulid.NewUlid(epoch.AddMilliseconds(-1), new byte[10]));

            Ulid.NewUlid(epoch).Time.Should().Be(epoch);
            Ulid.NewUlid(DateTimeOffset.MaxValue).Time.ToUnixTimeMilliseconds().Should().Be(DateTimeOffset.MaxValue.ToUnixTimeMilliseconds());
        }

        [Fact]
        public void ComparisonOperators()
        {
            var small = Ulid.MinValue;
            var large = Ulid.MaxValue;
            var same = new Ulid(small.ToByteArray());

            (small < large).Should().BeTrue();
            (large < small).Should().BeFalse();
            (small < same).Should().BeFalse();

            (large > small).Should().BeTrue();
            (small > large).Should().BeFalse();
            (small > same).Should().BeFalse();

            (small <= large).Should().BeTrue();
            (large <= small).Should().BeFalse();
            (small <= same).Should().BeTrue();

            (large >= small).Should().BeTrue();
            (small >= large).Should().BeFalse();
            (small >= same).Should().BeTrue();
        }

#if NET6_0_OR_GREATER
        [Fact]
        public void UlidTryFormatReturnsStringAndLength()
        {
            var asString = "01ARZ3NDEKTSV4RRFFQ69G5FAV";
            var ulid = Ulid.Parse(asString);
            var destination = new char[26];
            var largeDestination = new char[27];

            ulid.TryFormat(destination, out int length, default, null).Should().BeTrue();
            destination.Should().BeEquivalentTo(asString);
            length.Should().Be(26);

            ulid.TryFormat(largeDestination, out int largeLength, default, null).Should().BeTrue();
            largeDestination.AsSpan().Slice(0,26).ToArray().Should().BeEquivalentTo(asString);
            largeLength.Should().Be(26);
        }

        [Fact]
        public void UlidTryFormatReturnsFalseWhenInvalidDestination()
        {
            var asString = "01ARZ3NDEKTSV4RRFFQ69G5FAV";
            var ulid = Ulid.Parse(asString);
            var formatted = new char[25];

            ulid.TryFormat(formatted, out int length, default, null).Should().BeFalse();
            formatted.Should().BeEquivalentTo(new char[25]);
            length.Should().Be(0);
        }
#endif
#if NET7_0_OR_GREATER

        [Fact]
        public void IParsable()
        {
            for (int i = 0; i < 100; i++)
            {
                var nulid = NUlid.Ulid.NewUlid();
                Ulid.Parse(nulid.ToString(),null).ToByteArray().Should().BeEquivalentTo(nulid.ToByteArray());

                Ulid.TryParse(nulid.ToString(), null, out Ulid ulid).Should().BeTrue();
                ulid.ToByteArray().Should().BeEquivalentTo(nulid.ToByteArray());
            }
        }

        [Fact]
        public void ISpanParsable()
        {
            for (int i = 0; i < 100; i++)
            {
                var nulid = NUlid.Ulid.NewUlid();
                Ulid.Parse(nulid.ToString().AsSpan(), null).ToByteArray().Should().BeEquivalentTo(nulid.ToByteArray());

                Ulid.TryParse(nulid.ToString().AsSpan(), null, out Ulid ulid).Should().BeTrue();
                ulid.ToByteArray().Should().BeEquivalentTo(nulid.ToByteArray());
            }
        }
#endif

        [Fact]
        public void TryFormatUtf8Bytes()
        {
            var value = Ulid.NewUlid();
            var utf8Value = System.Text.Encoding.UTF8.GetBytes(value.ToString());

            var result = new byte[26];
            value.TryFormat(result, out var bytesWritten, Array.Empty<char>(), null).Should().BeTrue();
            bytesWritten.Should().Be(26);
            result.Should().Equal(utf8Value);
        }
    }
}
