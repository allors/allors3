// <copyright file="Security.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Domain
{
    using Meta;

    public partial class Security
    {
        public void GrantOperations(ObjectType objectType, params Operations[] operations) => this.Grant(Roles.OperationsId, objectType, operations);

        public void GrantOperations(ObjectType objectType, IOperandType operandType, params Operations[] operations) => this.Grant(Roles.OperationsId, objectType, operandType, operations);

        public void GrantProcurement(ObjectType objectType, params Operations[] operations) => this.Grant(Roles.ProcurementId, objectType, operations);

        public void GrantProcurement(ObjectType objectType, IOperandType operandType, params Operations[] operations) => this.Grant(Roles.ProcurementId, objectType, operandType, operations);

        public void GrantSales(ObjectType objectType, params Operations[] operations) => this.Grant(Roles.SalesId, objectType, operations);

        public void GrantSales(ObjectType objectType, IOperandType operandType, params Operations[] operations) => this.Grant(Roles.SalesId, objectType, operandType, operations);

        private void CustomOnPostSetup()
        {
            // Default access policy
            var security = new Security(this.transaction);

            var full = new[] { Operations.Read, Operations.Write, Operations.Execute };

            foreach (ObjectType @class in this.transaction.Database.MetaPopulation.DatabaseClasses)
            {
                security.GrantAdministrator(@class, full);
                security.GrantCreator(@class, full);
                security.GrantGuest(@class, Operations.Read);
            }

            var trimFrom = this.transaction.Database.Services.Get<MetaPopulation>().TrimFrom;
            security.Grant(Roles.TrimReaderId, trimFrom, trimFrom.Many2One, Operations.Read);
            security.Grant(Roles.TrimReaderId, trimFrom, trimFrom.Many2Manies, Operations.Read);
        }

        private void CustomOnPreSetup()
        {
        }
    }
}
