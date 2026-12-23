using System;
using System.Collections.Generic;
using System.Text;
using Xunit;
using FluentAssertions;
using System.Text.Json;
using System.Diagnostics.CodeAnalysis;

namespace UlidTests
{
    public class UlidJsonConverterTest
    {
        class TestSerializationClass
        {
            public Ulid value { get; set; }
        }

        JsonSerializerOptions GetOptions()
        {
            return new JsonSerializerOptions()
            {
                Converters =
                {
                    new Cysharp.Serialization.Json.UlidJsonConverter()
                }
            };
        }

        [Fact]
        public void DeserializeTest()
        {
            var target = Ulid.NewUlid();
            var src = $"{{\"value\": \"{target.ToString()}\"}}";

            var parsed = JsonSerializer.Deserialize<TestSerializationClass>(src, GetOptions());
            parsed.value.Should().BeEquivalentTo(target, "JSON deserialization should parse string as Ulid");
        }

        [Fact]
        public void DeserializeExceptionTest()
        {
            var target = Ulid.NewUlid();
            var src = $"{{\"value\": \"{target.ToString().Substring(1)}\"}}";
            try
            {
                var parsed = JsonSerializer.Deserialize<TestSerializationClass>(src, GetOptions());
                throw new Exception("Test should fail here: no exception were thrown");
            }
            catch (JsonException)
            {
                // silentlly success
            }
            catch (Exception e)
            {
                throw new Exception($"Test should fail here: Got exception {e}");
            }

        }

        [Theory]
        [InlineData("01ARZ3NDEUTSV4RRFFQ69G5FAV")]
        [InlineData("01ARZ3NDE{TSV4RRFFQ69G5FAV")]
        [InlineData("8ZZZZZZZZZZZZZZZZZZZZZZZZZ")]
        [InlineData("01ARZ3NDEKTSV4RRFFQ69G5FAV0")]
        [InlineData("\\u00301ARZ3NDEUTSV4RRFFQ69G5FAV")]
        [InlineData("\\ud8001ARZ3NDEKTSV4RRFFQ69G5FAV")]
        public void DeserializeInvalidStringTest(string value)
        {
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Ulid>($"\"{value}\"", GetOptions()));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Ulid, int>>($"{{\"{value}\":1}}", GetOptions()));

            var stream = new System.IO.MemoryStream(Encoding.UTF8.GetBytes($"\"{value}\""));
            Assert.Throws<JsonException>(() => JsonSerializer.DeserializeAsync<Ulid>(stream, GetOptions()).AsTask().GetAwaiter().GetResult());
        }

        [Fact]
        public void DeserializeEscapedStringTest()
        {
            const string Value = "01ARZ3NDEKTSV4RRFFQ69G5FAV";
            var partial = "\\u0030" + Value.Substring(1);
            var full = string.Concat(System.Linq.Enumerable.Select(Value, x => "\\u" + ((int)x).ToString("x4")));

            foreach (var escaped in new[] { partial, full })
            {
                JsonSerializer.Deserialize<Ulid>($"\"{escaped}\"", GetOptions()).Should().Be(Ulid.Parse(Value));
                JsonSerializer.Deserialize<Dictionary<Ulid, int>>($"{{\"{escaped}\":1}}", GetOptions()).Should().ContainKey(Ulid.Parse(Value));
            }
        }

        [Fact]
        public void DeserializeValueSequenceTest()
        {
            const string Value = "01ARZ3NDEKTSV4RRFFQ69G5FAV";
            var partial = "\\u0030" + Value.Substring(1);

            // split in the middle of the string, the reader has ValueSequence
            Read(Value).Should().Be(Ulid.Parse(Value));
            Read(partial).Should().Be(Ulid.Parse(Value));
            Assert.Throws<JsonException>(() => Read("01ARZ3NDEUTSV4RRFFQ69G5FAV"));

            Ulid Read(string value)
            {
                var json = Encoding.UTF8.GetBytes($"\"{value}\"");
                var first = new Segment(json.AsMemory(0, 10), null);
                var last = new Segment(json.AsMemory(10), first);
                var reader = new Utf8JsonReader(new System.Buffers.ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
                reader.Read().Should().BeTrue();
                reader.HasValueSequence.Should().BeTrue();
                return new Cysharp.Serialization.Json.UlidJsonConverter().Read(ref reader, typeof(Ulid), GetOptions());
            }
        }

        class Segment : System.Buffers.ReadOnlySequenceSegment<byte>
        {
            public Segment(ReadOnlyMemory<byte> memory, Segment previous)
            {
                Memory = memory;
                if (previous != null)
                {
                    RunningIndex = previous.RunningIndex + previous.Memory.Length;
                    previous.Next = this;
                }
            }
        }

        [Fact]
        public void SerializeTest()
        {
            var groundTruth = new TestSerializationClass()
            {
                value = Ulid.NewUlid()
            };

            var serialized = JsonSerializer.Serialize(groundTruth, GetOptions());
            var deserialized = JsonSerializer.Deserialize<TestSerializationClass>(serialized, GetOptions());
            deserialized.value.Should().BeEquivalentTo(groundTruth.value, "JSON serialize roundtrip");
        }

        [Fact]
        public void WithtoutOptionsTest()
        {
            var groundTruth = new TestSerializationClass()
            {
                value = Ulid.NewUlid()
            };

            var serialized = JsonSerializer.Serialize(groundTruth);
            var deserialized = JsonSerializer.Deserialize<TestSerializationClass>(serialized);
            deserialized.value.Should().BeEquivalentTo(groundTruth.value, "JSON serialize roundtrip");
        }
    }
}
