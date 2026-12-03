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
        public const string DeniesRead = "A revocation can deny only a write or an execute. To restrict reads on particular objects, replace the tokens that grant the read on those objects with tokens that omit it. Check delegated access as well, then remove the read permission from DeniedPermissions.";

        public RevocationDeniedPermissionsRule(MetaPopulation m) : base(m, new Guid("264D5FF2-0559-4581-97FA-5044A47E2BC8")) =>
            this.Patterns = new Pattern[]
            {
                m.Revocation.RolePattern(v => v.DeniedPermissions),
            };

        public static string PermissionError(Operations operation) => operation switch
        {
            Operations.Write or Operations.Execute => null,
            Operations.Read => DeniesRead,
            _ => $"Remove the {operation.ToString().ToLowerInvariant()} permission from DeniedPermissions. A revocation can deny only a write or an execute.",
        };

        public override void Derive(ICycle cycle, IEnumerable<IObject> matches)
        {
            foreach (var @this in matches.Cast<Revocation>())
            {
                var error = @this.DeniedPermissions.Select(v => PermissionError(v.Operation)).FirstOrDefault(v => v != null);
                if (error != null)
                {
                    cycle.Validation.AddError(@this, this.M.Revocation.DeniedPermissions, error);
                }
            }
        }
    }
}
