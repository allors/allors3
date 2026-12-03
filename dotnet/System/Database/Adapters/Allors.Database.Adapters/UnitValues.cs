// <copyright file="UnitValues.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters
{
    using System;
    using System.Runtime.CompilerServices;

    public static class UnitValues
    {
        // Memory and SQL distinguish separately assigned buffers with the same bytes. Each copy keeps
        // its source's identity, and a weak key lets each buffer be collected independently.
        private static readonly ConditionalWeakTable<byte[], object> Identities = new();

        public static object Copy(object value)
        {
            if (value is not byte[] binary)
            {
                return value;
            }

            var copy = (byte[])binary.Clone();
            Identities.Add(copy, Identities.GetValue(binary, static _ => new object()));
            return copy;
        }

        public static bool AreEqual(object first, object second)
        {
            if (Equals(first, second))
            {
                return true;
            }

            return first is byte[] firstBinary && second is byte[] secondBinary &&
                   Identities.TryGetValue(firstBinary, out var firstIdentity) &&
                   Identities.TryGetValue(secondBinary, out var secondIdentity) &&
                   ReferenceEquals(firstIdentity, secondIdentity) &&
                   firstBinary.AsSpan().SequenceEqual(secondBinary);
        }
    }
}
