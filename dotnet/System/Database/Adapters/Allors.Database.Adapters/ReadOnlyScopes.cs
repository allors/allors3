// <copyright file="ReadOnlyScopes.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The read-only scopes of a transaction. A transaction is read-only while one of them lasts.
    /// </summary>
    public sealed class ReadOnlyScopes
    {
        private readonly List<Scope> scopes = new List<Scope>();

        public bool IsReadOnly => this.scopes.Count > 0;

        public IDisposable Enter(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new ArgumentException("A read-only scope needs a reason. Say why the transaction is read-only and what to do instead.", nameof(reason));
            }

            var scope = new Scope(this, reason);
            this.scopes.Add(scope);
            return scope;
        }

        /// <summary>
        /// Refuses a write while the transaction is read-only.
        /// </summary>
        /// <param name="write">What the transaction is asked to do, such as "create an object".</param>
        public void AssertWritable(string write)
        {
            if (this.scopes.Count > 0)
            {
                throw new InvalidOperationException($"The transaction is read-only and cannot {write}. {this.scopes[this.scopes.Count - 1].Reason}");
            }
        }

        private sealed class Scope : IDisposable
        {
            private ReadOnlyScopes owner;

            internal Scope(ReadOnlyScopes owner, string reason)
            {
                this.owner = owner;
                this.Reason = reason;
            }

            internal string Reason { get; }

            public void Dispose()
            {
                this.owner?.scopes.Remove(this);
                this.owner = null;
            }
        }
    }
}
