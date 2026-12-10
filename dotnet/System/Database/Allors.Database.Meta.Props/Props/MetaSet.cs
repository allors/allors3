// <copyright file="MetaSet.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Meta
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// A read-only set of objects of the meta population, as a collection of the interface that the implementation uses.
    /// </summary>
    /// <typeparam name="TBase">The interface that the implementation uses.</typeparam>
    internal abstract class MetaSet<TBase> : ICollection<TBase>, IReadOnlyCollection<TBase>
        where TBase : class
    {
        protected const string ReadOnly = "A set of the meta population is read-only.";

        protected MetaSet(IEnumerable<TBase> items) => this.Set = new HashSet<TBase>(items);

        public int Count => this.Set.Count;

        bool ICollection<TBase>.IsReadOnly => true;

        protected HashSet<TBase> Set { get; }

        public bool Contains(TBase item) => this.Set.Contains(item);

        public void CopyTo(TBase[] array, int arrayIndex) => this.Set.CopyTo(array, arrayIndex);

        public HashSet<TBase>.Enumerator GetEnumerator() => this.Set.GetEnumerator();

        IEnumerator<TBase> IEnumerable<TBase>.GetEnumerator() => ((IEnumerable<TBase>)this.Set).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)this.Set).GetEnumerator();

        void ICollection<TBase>.Add(TBase item) => throw new NotSupportedException(ReadOnly);

        void ICollection<TBase>.Clear() => throw new NotSupportedException(ReadOnly);

        bool ICollection<TBase>.Remove(TBase item) => throw new NotSupportedException(ReadOnly);
    }

    /// <summary>
    /// A read-only set of objects of the meta population. It is a collection of both interfaces by which the meta
    /// population hands its objects out: the one that the implementation uses and the public one.
    /// </summary>
    /// <remarks>
    /// Enumerable.Contains, Count, Any and ToArray ask a sequence itself only when it is an ICollection of the type that
    /// they are called with, and walk it otherwise. A HashSet of the implementation's interface that is read as a
    /// sequence of the public interface is no such collection. One generic class cannot implement ICollection for two
    /// of its type parameters, so the collection of the implementation's interface is the base class.
    /// </remarks>
    /// <typeparam name="TBase">The interface that the implementation uses.</typeparam>
    /// <typeparam name="T">The public interface.</typeparam>
    internal sealed class MetaSet<TBase, T> : MetaSet<TBase>, ICollection<T>
        where TBase : class, T
        where T : class
    {
        internal MetaSet(IEnumerable<TBase> items)
            : base(items)
        {
        }

        bool ICollection<T>.IsReadOnly => true;

        // An object of another implementation of the public interface is compared with each object of the set.
        bool ICollection<T>.Contains(T item) => item is TBase own
            ? this.Set.Contains(own)
            : item is null ? this.Set.Contains(null) : Enumerable.Contains<T>(this.Set, item);

        void ICollection<T>.CopyTo(T[] array, int arrayIndex)
        {
            ArgumentNullException.ThrowIfNull(array);
            ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);

            if (array.Length - arrayIndex < this.Set.Count)
            {
                throw new ArgumentException("The array has no room for the objects of the set from the given index on.", nameof(array));
            }

            foreach (var item in this.Set)
            {
                array[arrayIndex++] = item;
            }
        }

        IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<TBase>)this.Set).GetEnumerator();

        void ICollection<T>.Add(T item) => throw new NotSupportedException(ReadOnly);

        void ICollection<T>.Clear() => throw new NotSupportedException(ReadOnly);

        bool ICollection<T>.Remove(T item) => throw new NotSupportedException(ReadOnly);
    }
}
