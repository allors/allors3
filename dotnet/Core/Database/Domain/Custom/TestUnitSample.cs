// <copyright file="TestUnitSample.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Domain
{
    using System;

    /// <summary>
    /// The unit sample that the tests of a workspace read: without a value for step 0, and with a value for each
    /// unit for step 1.
    /// </summary>
    public class TestUnitSample
    {
        private readonly ITransaction transaction;

        public TestUnitSample(ITransaction transaction) => this.transaction = transaction;

        /// <summary>
        /// Commits without deriving: the unit sample has no value for its required roles.
        /// </summary>
        public UnitSample Apply(int step)
        {
            var unitSample = new UnitSamples(this.transaction).Extent().First;
            if (unitSample == null)
            {
                unitSample = new UnitSampleBuilder(this.transaction).Build();
                this.transaction.Commit();
            }

            switch (step)
            {
                case 0:
                    unitSample.RemoveAllorsBinary();
                    unitSample.RemoveAllorsBoolean();
                    unitSample.RemoveAllorsDateTime();
                    unitSample.RemoveAllorsDecimal();
                    unitSample.RemoveAllorsDouble();
                    unitSample.RemoveAllorsInteger();
                    unitSample.RemoveAllorsString();
                    unitSample.RemoveAllorsUnique();

                    break;

                case 1:
                    unitSample.AllorsBinary = new byte[] { 1, 2, 3 };
                    unitSample.AllorsBoolean = true;
                    unitSample.AllorsDateTime = new DateTime(1973, 3, 27, 0, 0, 0, DateTimeKind.Utc);
                    unitSample.AllorsDecimal = 12.34m;
                    unitSample.AllorsDouble = 123d;
                    unitSample.AllorsInteger = 1000;
                    unitSample.AllorsString = "a string";
                    unitSample.AllorsUnique = new Guid("2946CF37-71BE-4681-8FE6-D0024D59BEFF");

                    break;
            }

            this.transaction.Commit();

            return unitSample;
        }
    }
}
