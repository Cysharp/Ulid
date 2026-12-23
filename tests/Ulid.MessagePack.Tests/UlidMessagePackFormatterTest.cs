using Cysharp.Serialization.MessagePack;
using FluentAssertions;
using MessagePack;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace UlidTests
{
    [MessagePackObject(true)]
    public class TestSerializationClass
    {
        public Ulid value { get; set; }
    }

    [MessagePackObject]
    public class TestCollectionClass
    {
        [Key(0)]
        public Ulid? Nullable { get; set; }
        [Key(1)]
        public Ulid[] Array { get; set; }
        [Key(2)]
        public Dictionary<Ulid, int> Dictionary { get; set; }
    }

    [MessagePackObject]
    public class TestAttributeClass
    {
        [Key(0)]
        [MessagePackFormatter(typeof(UlidMessagePackFormatter<,>))]
        public Ulid Value { get; set; }
    }

    public class UlidMessagePackFormatterTest
    {
        static readonly MessagePackSerializerOptions Options = CreateOptions(MessagePackFormatterFactory.Default);
        static readonly MessagePackSerializerOptions AotOptions = CreateOptions(MessagePackFormatterFactory.DefaultAot);

        static MessagePackSerializerOptions CreateOptions(MessagePackFormatterFactory baseFactory)
        {
            return new MessagePackSerializerOptions(MessagePackFormatterFactory.Combine(UlidMessagePackFormatterFactory.Instance, baseFactory));
        }

        [Fact]
        public void SerializeTest()
        {
            var groundTruth = new TestSerializationClass()
            {
                value = Ulid.NewUlid()
            };

            var serialized = MessagePackSerializer.Serialize(groundTruth, Options);
            var deserialized = MessagePackSerializer.Deserialize<TestSerializationClass>(serialized, Options);
            deserialized.value.Should().BeEquivalentTo(groundTruth.value, "MSGPACK serialize roundtrip");
        }

        // The format is bin8 of 16 bytes since Ulid.MessagePack 1.0 (MessagePack v2).
        [Fact]
        public void BinaryFormat()
        {
            var payload = Enumerable.Range(1, 16).Select(x => (byte)x).ToArray();
            var expected = new byte[] { 196, 16 }.Concat(payload).ToArray();
            var ulid = new Ulid(payload);

            Assert.Equal(expected, MessagePackSerializer.Serialize(ulid, Options));
            Assert.Equal(ulid, MessagePackSerializer.Deserialize<Ulid>(expected, Options));

            var writer = new ArrayBufferWriter<byte>();
            MessagePackSerializer.Serialize(writer, ulid, Options);
            Assert.Equal(expected, writer.WrittenSpan.ToArray());
        }

        [Fact]
        public void MultiSegment()
        {
            var ulid = Ulid.NewUlid();
            var bin = MessagePackSerializer.Serialize(ulid, Options);

            for (int i = 1; i < bin.Length; i++)
            {
                var first = new Segment(bin.AsMemory(0, i), null);
                var last = new Segment(bin.AsMemory(i), first);
                var sequence = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
                Assert.Equal(ulid, MessagePackSerializer.Deserialize<Ulid>(sequence, Options));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Collections(bool aot)
        {
            var options = aot ? AotOptions : Options;
            var value = new TestCollectionClass
            {
                Nullable = Ulid.NewUlid(),
                Array = new[] { Ulid.NewUlid(), Ulid.NewUlid() },
                Dictionary = new Dictionary<Ulid, int> { { Ulid.NewUlid(), 1 } }
            };

            var deserialized = MessagePackSerializer.Deserialize<TestCollectionClass>(MessagePackSerializer.Serialize(value, options), options);
            Assert.Equal(value.Nullable, deserialized.Nullable);
            Assert.Equal(value.Array, deserialized.Array);
            Assert.Equal(value.Dictionary, deserialized.Dictionary);
        }

        [Fact]
        public void MemberAttribute()
        {
            var value = new TestAttributeClass { Value = Ulid.NewUlid() };

            // without options
            var deserialized = MessagePackSerializer.Deserialize<TestAttributeClass>(MessagePackSerializer.Serialize(value));
            Assert.Equal(value.Value, deserialized.Value);
        }

        [Fact]
        public void InvalidData()
        {
            var nil = new byte[] { 192 };
            var shorter = new byte[] { 196, 15 }.Concat(new byte[15]).ToArray();
            var longer = new byte[] { 196, 17 }.Concat(new byte[17]).ToArray();
            var truncated = new byte[] { 196, 16 }.Concat(new byte[15]).ToArray();

            foreach (var bin in new[] { nil, shorter, longer, truncated })
            {
                Assert.Throws<MessagePackSerializationException>(() => MessagePackSerializer.Deserialize<Ulid>(bin, Options));
            }
        }

        [Fact]
        public void DoesNotFallback()
        {
            // net9.0 and later must run the formatter over the ref struct buffers.
            var resolver = new MessagePackFormatterResolver(MessagePackFormatterFactory.Combine(UlidMessagePackFormatterFactory.Instance, MessagePackFormatterFactory.Default))
            {
                ThrowOnLegacyFormatter = true
            };
            var options = new MessagePackSerializerOptions(resolver);
            var ulid = Ulid.NewUlid();
            Assert.Equal(ulid, MessagePackSerializer.Deserialize<Ulid>(MessagePackSerializer.Serialize(ulid, options), options));
        }

        class Segment : ReadOnlySequenceSegment<byte>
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
    }
}
