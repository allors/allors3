// <copyright file="Convert.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Protocol.Json.SystemTextJson
{
    using System;
    using System.Globalization;
    using System.Linq;
    using System.Text.Json;
    using System.Xml;

    public class UnitConvert : IUnitConvert
    {
        public object ToJson(object value) =>
            value switch
            {
                DateTime dateTime => dateTime,
                Blob blob => Convert.ToBase64String(BlobMarshal.AsArray(blob)),
                byte[] _ => throw new ArgumentException($"An array of bytes is not a binary: a binary is a {nameof(Blob)}, whose bytes never change. Pass new {nameof(Blob)}(bytes), which copies the array."),
                bool @bool => @bool,
                decimal @decimal => @decimal.ToString(CultureInfo.InvariantCulture),
                double @double => @double,
                int @int => @int,
                string @string => @string,
                Guid @guid => @guid.ToString("D"),
                null => null,
                _ => throw new ArgumentException()
            };

        public object UnitFromJson(string tag, object value)
        {
            switch (value)
            {
                case null:
                    return null;
                case string @string:
                    return tag switch
                    {
                        UnitTags.DateTime => XmlConvert.ToDateTime(@string, XmlDateTimeSerializationMode.Utc),
                        UnitTags.Binary => BlobMarshal.AsBlob(Convert.FromBase64String(@string)),
                        UnitTags.Boolean => XmlConvert.ToBoolean(@string),
                        UnitTags.Decimal => XmlConvert.ToDecimal(@string),
                        UnitTags.Float => XmlConvert.ToDouble(@string),
                        UnitTags.Integer => XmlConvert.ToInt32(@string),
                        UnitTags.String => @string,
                        UnitTags.Unique => XmlConvert.ToGuid(@string),
                        _ => throw new Exception($"{@string} not supported for tag {tag}")
                    };
                default:
                {
                    var element = (JsonElement)value;
                    return element.ValueKind switch
                    {
                        JsonValueKind.Null => null,
                        JsonValueKind.Undefined => null,
                        JsonValueKind.False => false,
                        JsonValueKind.True => true,
                        _ => tag switch
                        {
                            UnitTags.DateTime => element.GetDateTime(),
                            UnitTags.Binary => BlobMarshal.AsBlob(Convert.FromBase64String(element.GetString())),
                            UnitTags.Decimal => element.ValueKind == JsonValueKind.String
                                ? Convert.ToDecimal(element.GetString(), CultureInfo.InvariantCulture)
                                : element.GetDecimal(),
                            UnitTags.Float => element.GetDouble(),
                            UnitTags.Integer => element.GetInt32(),
                            UnitTags.String => element.GetString(),
                            UnitTags.Unique => element.GetGuid(),
                            _ => throw new Exception($"{element.ValueKind} not supported for tag {tag}")
                        }
                    };
                }
            }
        }


        public long? LongFromJson(object value) =>
            value switch
            {
                null => null,
                JsonElement element => element.GetInt64(),
                _ => (long?)value
            };

        public long[] LongArrayFromJson(object value) =>
            value switch
            {
                null => null,
                long longValue => new[] { longValue },
                JsonElement element => element.ValueKind switch
                {
                    JsonValueKind.Null => null,
                    JsonValueKind.Undefined => null,
                    JsonValueKind.Array => element.EnumerateArray().Select(v => v.GetInt64()).ToArray(),
                    JsonValueKind.Number => new[] { element.GetInt64() },
                },
                _ => (long[])value
            };

        public string StringFromJson(object value) => value switch
        {
            null => null,
            JsonElement element => element.GetString(),
            _ => (string)value
        };
    }
}
