// <copyright file="Convert.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Protocol.Json.Newtonsoft
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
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

        public object UnitFromJson(string tag, object value) =>
            value switch
            {
                null => null,
                string stringValue => tag switch
                {
                    UnitTags.DateTime => XmlConvert.ToDateTime(stringValue, XmlDateTimeSerializationMode.Utc),
                    UnitTags.Binary => BlobMarshal.AsBlob(Convert.FromBase64String(stringValue)),
                    UnitTags.Boolean => XmlConvert.ToBoolean(stringValue),
                    UnitTags.Decimal => XmlConvert.ToDecimal(stringValue),
                    UnitTags.Float => XmlConvert.ToDouble(stringValue),
                    UnitTags.Integer => XmlConvert.ToInt32(stringValue),
                    UnitTags.String => value,
                    UnitTags.Unique => XmlConvert.ToGuid(stringValue),
                    _ => throw new Exception($"Can not convert from string for unit type with tag {tag}"),
                },
                int intValue => tag switch
                {
                    UnitTags.Decimal => Convert.ToDecimal(intValue),
                    UnitTags.Float => Convert.ToDouble(intValue),
                    UnitTags.Integer => intValue,
                    _ => throw new Exception($"Can not convert from long to unit type with tag {tag}"),
                },
                long longValue => tag switch
                {
                    UnitTags.Decimal => Convert.ToDecimal(longValue),
                    UnitTags.Float => Convert.ToDouble(longValue),
                    UnitTags.Integer => Convert.ToInt32(longValue),
                    _ => throw new Exception($"Can not convert from long to unit type with tag {tag}"),
                },
                float floatValue => tag switch
                {
                    UnitTags.Decimal => Convert.ToDecimal(floatValue),
                    UnitTags.Float => Convert.ToDouble(floatValue),
                    _ => throw new Exception($"Can not convert from long to unit type with tag {tag}"),
                },
                double doubleValue => tag switch
                {
                    UnitTags.Decimal => Convert.ToDecimal(doubleValue),
                    UnitTags.Float => doubleValue,
                    _ => throw new Exception($"Can not convert from long to unit type with tag {tag}"),
                },
                DateTime dateValue => tag switch
                {
                    UnitTags.DateTime => dateValue,
                    _ => throw new Exception($"Can not convert from DateTime to unit type with tag {tag}"),
                },
                bool boolValue => tag switch
                {
                    UnitTags.Boolean => boolValue,
                    _ => throw new Exception($"Can not convert from bool to unit type with tag {tag}"),
                },
                _ => value,
            };

        public long? LongFromJson(object value) => (long?)value;

        public long[] LongArrayFromJson(object value) => value switch
        {
            null => null,
            IEnumerable _ => ((IEnumerable<object>)value).Select(v => (long)v).ToArray(),
            _ => new[] { (long)value }
        };

        public string StringFromJson(object value) => (string)value;
    }
}
