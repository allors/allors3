// <copyright file="PullValueTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests
{
    using System;
    using System.Threading;
    using Allors.Database.Protocol.Json;
    using Xunit;

    public class PullValueTests : ApiTest, IClassFixture<Fixture>
    {
        public PullValueTests(Fixture fixture) : base(fixture) { }

        // No pull adds a value to its response. This checks what AddValue of the builder sends, and
        // ValuesSurviveSerialization, in the PullTests of both Remote adapters, that a workspace reads it.
        [Fact]
        public void ValueOfEachUnit()
        {
            this.SetUser("jane@example.com");

            var api = new Api(this.Transaction, "Default", CancellationToken.None);
            var builder = new PullResponseBuilder(api.Transaction, api.AccessControl, api.AllowedClasses, api.PreparedSelects, api.PreparedExtents, api.UnitConvert, api.Ranges, null, api.PrefetchPolicyCache, api.CancellationToken);

            builder.AddValue("allorsBinary", new byte[] { 1, 2, 3 });
            builder.AddValue("allorsBoolean", true);
            builder.AddValue("allorsDateTime", new DateTime(1973, 3, 27, 0, 0, 0, DateTimeKind.Utc));
            builder.AddValue("allorsDecimal", 12.34m);
            builder.AddValue("allorsDecimalPrecise", 123456789012345.67m);
            builder.AddValue("allorsDecimalMax", decimal.MaxValue);
            builder.AddValue("allorsDouble", 123d);
            builder.AddValue("allorsInteger", 1000);
            builder.AddValue("allorsString", "a string");
            builder.AddValue("allorsUnique", new Guid("2946CF37-71BE-4681-8FE6-D0024D59BEFF"));

            var values = builder.Build().v;

            Assert.Equal(10, values.Count);

            Assert.Equal(new byte[] { 1, 2, 3 }, values["allorsBinary"]);
            Assert.Equal(true, values["allorsBoolean"]);
            Assert.Equal(new DateTime(1973, 3, 27, 0, 0, 0, DateTimeKind.Utc), values["allorsDateTime"]);
            Assert.Equal(123d, values["allorsDouble"]);
            Assert.Equal(1000, values["allorsInteger"]);
            Assert.Equal("a string", values["allorsString"]);
            Assert.Equal(new Guid("2946CF37-71BE-4681-8FE6-D0024D59BEFF"), values["allorsUnique"]);

            // A decimal travels as an invariant string, which keeps its precision in both JSON libraries.
            Assert.Equal("12.34", values["allorsDecimal"]);
            Assert.Equal("123456789012345.67", values["allorsDecimalPrecise"]);
            Assert.Equal("79228162514264337593543950335", values["allorsDecimalMax"]);
        }
    }
}
