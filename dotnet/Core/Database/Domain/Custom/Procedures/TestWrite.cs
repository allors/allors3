// <copyright file="TestWrite.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Domain
{
    using Meta;

    /// <summary>
    /// Tries the write that its input names. A procedure only reads, so each of them is refused.
    /// </summary>
    public class TestWrite : IProcedure
    {
        public void Execute(IProcedureContext context, IProcedureInput input, IProcedureOutput output)
        {
            var transaction = context.Transaction;
            var m = transaction.Database.Services.Get<MetaPopulation>();
            var acme = new Organisations(transaction).FindBy(m.Organisation.Name, "Acme");

            switch (input.GetValue("write"))
            {
                case "create":
                    new OrganisationBuilder(transaction).WithName("Created").Build();
                    break;

                case "change":
                    acme.Name = "Changed";
                    break;

                case "delete":
                    acme.Strategy.Delete();
                    break;

                case "commit":
                    transaction.Commit();
                    break;
            }
        }
    }
}
