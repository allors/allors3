// <copyright file="ProcedureExtensions.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database
{
    public static class ProcedureExtensions
    {
        /// <summary>
        /// Runs a procedure of a pull. A procedure only reads: while it runs, the transaction of its context refuses
        /// to create, change or delete an object and to commit.
        /// </summary>
        /// <param name="this">The procedure.</param>
        /// <param name="name">The name by which the pull asked for the procedure.</param>
        /// <param name="context">The context of the procedure.</param>
        /// <param name="input">The input of the procedure.</param>
        /// <param name="output">The output of the procedure.</param>
        public static void ExecuteReadOnly(this IProcedure @this, string name, IProcedureContext context, IProcedureInput input, IProcedureOutput output)
        {
            using (context.Transaction.ReadOnly($"The procedure {name} only reads, as every procedure of a pull does. To change objects, use a method that the workspace invokes, or a push."))
            {
                @this.Execute(context, input, output);
            }
        }
    }
}
