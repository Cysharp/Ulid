#nullable enable

using MessagePack;
using SerializerFoundation;
using System;

// A type that has an Ulid member is reported by the analyzer of MessagePack unless the type is known to have a formatter.
[assembly: MessagePackKnownType(typeof(Ulid))]

namespace Cysharp.Serialization.MessagePack
{
    /// <summary>Serializes an <see cref="Ulid"/> as a bin of 16 bytes.</summary>
    public sealed partial class UlidMessagePackFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, Ulid>
    {
        const int Length = 16;

        public void Initialize(MessagePackFormatterResolver resolver)
        {
        }

        public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, Ulid value)
        {
            // bin8 header(2) + payload(16)
            var span = buffer.GetSpan(2 + Length);
            span[0] = MessagePackCode.Bin8;
            span[1] = Length;
            value.TryWriteBytes(span.Slice(2, Length));
            buffer.Advance(2 + Length);
        }

        public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref Ulid value)
        {
            var length = buffer.ReadBinHeader();
            if (length != Length)
            {
                throw new MessagePackSerializationException("Invalid Ulid size. Expected:" + Length + " Actual:" + length);
            }

            if (!buffer.TryGetSpan(Length, out var payload))
            {
                throw new MessagePackSerializationException("Truncated MessagePack data reading Ulid.");
            }

            value = new Ulid(payload.Slice(0, Length));
            buffer.Advance(Length);
        }
    }

    /// <summary>Serves the formatter of <see cref="Ulid"/>. Compose it before the default factory by <see cref="MessagePackFormatterFactory.Combine"/>.</summary>
    public sealed partial class UlidMessagePackFormatterFactory : MessagePackFormatterFactory
    {
        public static readonly UlidMessagePackFormatterFactory Instance = new UlidMessagePackFormatterFactory();

#if NET9_0_OR_GREATER
        public override object? CreateFormatter<TWriteBuffer, TReadBuffer>(Type type)
#else
        public object? CreateFormatter<TWriteBuffer, TReadBuffer>(Type type)
            where TWriteBuffer : struct, IWriteBuffer
            where TReadBuffer : struct, IReadBuffer
#endif
        {
            return type == typeof(Ulid) ? new UlidMessagePackFormatter<TWriteBuffer, TReadBuffer>() : null;
        }
    }
}
