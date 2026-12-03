// <copyright file="TestUnitSamplesController.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Domain
{
    using System.Linq;

    public class TestUnitSamples : IProcedure
    {
        public void Execute(IProcedureContext context, IProcedureInput input, IProcedureOutput output)
        {
            var step = input.GetValueAsInteger("step");

            // The population has a unit sample without values and one with values.
            var unitSamples = new UnitSamples(context.Transaction).Extent();
            var unitSample = step == 0
                ? unitSamples.First(v => !v.ExistAllorsString)
                : unitSamples.First(v => v.ExistAllorsString);

            output.AddObject("unitSample", unitSample);
        }
    }
}
