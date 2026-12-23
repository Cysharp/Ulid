#if NETCOREAPP3_1_OR_GREATER || SYSTEM_TEXT_JSON

using System;
using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cysharp.Serialization.Json
{
    public class UlidJsonConverter: JsonConverter<Ulid>
    {
    	/// <summary>
    	/// Read a Ulid value represented by a string from JSON.
    	/// </summary>
    	public override Ulid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    	{
    		if (reader.TokenType != JsonTokenType.String && reader.TokenType != JsonTokenType.PropertyName) throw new JsonException("Expected string");
    
    		var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
    
    		bool success;
    		Ulid ulid;
    		if (length == 26)
    		{
    			if (reader.HasValueSequence)
    			{
    				// Parse using ValueSequence
    				Span<byte> buf = stackalloc byte[26];
    				reader.ValueSequence.CopyTo(buf);
    				success = Ulid.TryParse(buf, out ulid);
    			}
    			else
    			{
    				// Parse using ValueSpan
    				success = Ulid.TryParse(reader.ValueSpan, out ulid);
    			}
    		}
    		else if (26 < length && length <= 26 * 6)
    		{
    			// The raw value may be escaped, the longest form of a character is \uXXXX.
    			success = Ulid.TryParse(reader.GetString(), out ulid);
    		}
    		else
    		{
    			throw new JsonException("Ulid invalid: length must be 26");
    		}
    
    		if (!success) throw new JsonException("Ulid invalid: not a valid Ulid string");
    		return ulid;
    	}
    
    	public override void Write(Utf8JsonWriter writer, Ulid value, JsonSerializerOptions options)
    	{
    		Span<byte> buf = stackalloc byte[26];
    		value.TryWriteStringify(buf);
    		writer.WriteStringValue(buf);
    	}
    
    	public override void WriteAsPropertyName(
    		Utf8JsonWriter writer,
    		Ulid value,
    		JsonSerializerOptions options)
    	{
    		Span<byte> buf = stackalloc byte[26];
    		value.TryWriteStringify(buf);
    		writer.WritePropertyName(buf);
    	}
    
    	public override Ulid ReadAsPropertyName(
    		ref Utf8JsonReader reader,
    		Type typeToConvert,
    		JsonSerializerOptions options)
    	{
    		return Read(ref reader, typeToConvert, options);
    	}
    }
}

#endif
