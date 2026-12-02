// <copyright file="RevocationDeniedPermissionsRule.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Domain
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Database.Derivations;
    using Derivations.Rules;
    using Meta;

    /// <summary>
    /// A revocation denies writes and executes. Who reads a role is decided by the grants alone.
    /// </summary>
    public class RevocationDeniedPermissionsRule : Rule
    {
        public const string DeniesRead = "A revocation cannot deny a read permission. Remove the read permission from its DeniedPermissions, and leave it out of the Role of the grants of the users who should not read the role.";

        public RevocationDeniedPermissionsRule(MetaPopulation m) : base(m, new Guid("264D5FF2-0559-4581-97FA-5044A47E2BC8")) =>
            this.Patterns = new Pattern[]
            {
                m.Revocation.RolePattern(v => v.DeniedPermissions),
            };

        public override void Derive(ICycle cycle, IEnumerable<IObject> matches)
        {
            foreach (var @this in matches.Cast<Revocation>())
            {
                if (@this.DeniedPermissions.Any(v => v is ReadPermission))
                {
                    cycle.Validation.AddError(@this, this.M.Revocation.DeniedPermissions, DeniesRead);
                }
            }
        }
    }
}
