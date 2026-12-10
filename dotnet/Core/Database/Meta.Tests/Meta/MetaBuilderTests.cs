// <copyright file="FilterTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>
//   Defines the ApplicationTests type.
// </summary>

namespace Allors.Database.Domain.Tests
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using Meta;
    using Xunit;

    public class MetaBuilderTests
    {
        [Fact]
        public void Build()
        {
            var metaBuilder = new MetaBuilder();
            var meta = metaBuilder.Build();

            Assert.True(meta.User.NormalizedUserName.IsUnique);
        }

        // A dictionary or a set with types of the model as its keys asks a key at every lookup whether it
        // equals another one. An answer that puts the id of the other one in a box allocates 32 bytes for
        // each question, which adds up where the lookups are many, as in the extents of the adapters.
        [Fact]
        public void ComparingTypesOfTheModelDoesNotAllocate()
        {
            var meta = new MetaBuilder().Build();

            var kinds = new Dictionary<string, object[]>
            {
                ["domain"] = meta.Domains.Take(2).ToArray<object>(),
                ["inheritance"] = meta.Inheritances.Take(2).ToArray<object>(),
                ["unit"] = meta.Units.Take(2).ToArray<object>(),
                ["composite"] = meta.Composites.Take(2).ToArray<object>(),
                ["relation type"] = meta.RelationTypes.Take(2).ToArray<object>(),
                ["association type"] = meta.RelationTypes.Take(2).Select(v => v.AssociationType).ToArray<object>(),
                ["role type"] = meta.RelationTypes.Take(2).Select(v => v.RoleType).ToArray<object>(),
                ["method type"] = meta.MethodTypes.Take(2).ToArray<object>(),
            };

            var allocating = new List<string>();

            foreach (var kind in kinds)
            {
                Assert.NotEmpty(kind.Value);

                // With itself and with another one of its kind.
                var allocated = kind.Value.SelectMany(left => kind.Value.Select(right => Allocated(left, right))).Max();
                if (allocated != 0)
                {
                    allocating.Add($"{kind.Key}: {allocated} bytes in 1,000 comparisons");
                }
            }

            Assert.True(allocating.Count == 0, string.Join("; ", allocating));
        }

        // A composite keeps its supertypes, its subtypes, its association types and its role types in
        // sets, and answers whether it has one with a lookup in such a set. An answer that walks the set
        // takes longer as the set grows, and allocates the enumerator that it walks with for each
        // question, which adds up where the questions are many, as in the predicates of the adapters.
        [Fact]
        public void LookingUpATypeOfACompositeDoesNotAllocate()
        {
            var meta = new MetaBuilder().Build();

            var user = meta.User;
            var person = meta.Person;
            var organisation = meta.Organisation;
            var lastName = person.LastName;
            var employer = organisation.Employees.AssociationType;

            var lookups = new Dictionary<string, (Func<bool> Lookup, bool Answer)>
            {
                ["a supertype"] = (() => person.ExistSupertype(user), true),
                ["an interface that is no supertype"] = (() => organisation.ExistSupertype(user), false),
                ["an association type"] = (() => person.ExistAssociationType(employer), true),
                ["an association type of another class"] = (() => organisation.ExistAssociationType(employer), false),
                ["a role type"] = (() => person.ExistRoleType(lastName), true),
                ["a role type of another class"] = (() => organisation.ExistRoleType(lastName), false),
                ["a subtype"] = (() => user.IsAssignableFrom(person), true),
                ["a class that is no subtype"] = (() => user.IsAssignableFrom(organisation), false),
            };

            var allocating = new List<string>();

            foreach (var lookup in lookups)
            {
                Assert.True(lookup.Value.Lookup() == lookup.Value.Answer, lookup.Key);

                var allocated = Allocated(lookup.Value.Lookup);
                if (allocated != 0)
                {
                    allocating.Add($"{lookup.Key}: {allocated} bytes in 1,000 lookups");
                }
            }

            Assert.True(allocating.Count == 0, string.Join("; ", allocating));
        }

        // A composite hands its sets out as sequences, of the interface that the implementation uses and of
        // the public one. Enumerable.Contains, Count and Any ask a sequence itself only when it is a
        // collection of the type that they are called with, and walk it otherwise. A walk takes longer as
        // the set grows and allocates the enumerator that it walks with.
        [Fact]
        public void AskingASetOfACompositeDoesNotWalkIt()
        {
            var meta = new MetaBuilder().Build();

            var composites = meta.Composites.Cast<Composite>().ToArray();
            var interfaces = composites.OfType<IInterfaceBase>().ToArray();
            var classes = meta.Classes.ToArray();
            var associationTypes = meta.RelationTypes.Select(v => v.AssociationType).ToArray();
            var roleTypes = meta.RelationTypes.Select(v => v.RoleType).ToArray();
            var methodTypes = meta.MethodTypes.ToArray();

            Assert.NotEmpty(interfaces);
            Assert.NotEmpty(classes);
            Assert.NotEmpty(associationTypes);
            Assert.NotEmpty(roleTypes);
            Assert.NotEmpty(methodTypes);

            var failures = new List<string>();

            foreach (var composite in composites)
            {
                var name = composite.Name + ".";

                CheckSet<IInterfaceBase, IInterface>(failures, name + nameof(composite.DirectSupertypes), composite.DirectSupertypes, interfaces);
                CheckSet<IInterfaceBase, IInterface>(failures, name + nameof(composite.Supertypes), composite.Supertypes, interfaces);
                CheckSet<IAssociationTypeBase, IAssociationType>(failures, name + nameof(composite.AssociationTypes), composite.AssociationTypes, associationTypes);
                CheckSet<IAssociationTypeBase, IAssociationType>(failures, name + nameof(composite.DatabaseAssociationTypes), composite.DatabaseAssociationTypes, associationTypes);
                CheckSet<IRoleTypeBase, IRoleType>(failures, name + nameof(composite.RoleTypes), composite.RoleTypes, roleTypes);
                CheckSet<IRoleTypeBase, IRoleType>(failures, name + nameof(composite.DatabaseRoleTypes), composite.DatabaseRoleTypes, roleTypes);
                CheckSet<IMethodTypeBase, IMethodType>(failures, name + nameof(composite.MethodTypes), composite.MethodTypes, methodTypes);
                CheckSet<IClassBase, IClass>(failures, name + nameof(composite.Classes), composite.Classes, classes);
                CheckSet<IClassBase, IClass>(failures, name + nameof(composite.DatabaseClasses), composite.DatabaseClasses, classes);
                CheckSet<ICompositeBase, IComposite>(failures, name + nameof(composite.Subtypes), composite.Subtypes, composites);
                CheckSet<ICompositeBase, IComposite>(failures, name + nameof(composite.DatabaseSubtypes), composite.DatabaseSubtypes, composites);
            }

            Assert.True(failures.Count == 0, $"{failures.Count} failures, the first of them: {string.Join("; ", failures.Take(12))}");

            var rootSupertypes = meta.Object.Supertypes;
            Assert.Empty(rootSupertypes);
            Assert.Equal(0, Allocated(() => rootSupertypes.GetEnumerator().MoveNext()));
            Assert.Equal(0, Allocated(() => ((IEnumerable<IInterface>)rootSupertypes).GetEnumerator().MoveNext()));
            Assert.Equal(0, Allocated(() => ((IEnumerable)rootSupertypes).GetEnumerator().MoveNext()));
        }

        // A set that a composite hands out is a collection, by both interfaces. It is the set that the
        // composite answers from, so it refuses a change.
        [Fact]
        public void ASetOfACompositeIsAReadOnlyCollection()
        {
            var meta = new MetaBuilder().Build();

            var user = meta.User;
            var person = meta.Person;
            var supertypes = person.Supertypes.ToArray();
            Assert.Contains(user, supertypes);

            CheckReadOnlyCollection<IInterfaceBase>(person.Supertypes, supertypes, user);
            CheckReadOnlyCollection<IInterface>(person.Supertypes, supertypes, user);
        }

        // Asks a set of a composite, by both interfaces, what a walk over it finds: which objects it has
        // and how many, and for each candidate whether it holds it. The questions that need no walk
        // allocate nothing.
        private static void CheckSet<TBase, T>(List<string> failures, string name, IEnumerable<T> set, TBase[] candidates)
            where TBase : class, T
            where T : class
        {
            var own = (IEnumerable<TBase>)set;

            var walked = new List<TBase>();
            foreach (var item in own)
            {
                walked.Add(item);
            }

            var walkedByThePublicInterface = new List<T>();
            foreach (var item in set)
            {
                walkedByThePublicInterface.Add(item);
            }

            if (!walkedByThePublicInterface.SequenceEqual(walked))
            {
                failures.Add($"{name}: a walk by the public interface differs from a walk by the interface of the implementation");
            }

            // A sequence of a less derived type can be either of the two sequences that the set is.
            var walkedAsObjects = new List<object>();
            foreach (var item in (IEnumerable<object>)set)
            {
                walkedAsObjects.Add(item);
            }

            if (!walkedAsObjects.SequenceEqual(walked))
            {
                failures.Add($"{name}: a walk as objects differs from a walk by the interface of the implementation");
            }

            if (set.Count() != walked.Count || own.Count() != walked.Count)
            {
                failures.Add($"{name}: counts {set.Count()} and {own.Count()}, a walk {walked.Count}");
            }

            if (set.Any() != (walked.Count != 0) || own.Any() != (walked.Count != 0))
            {
                failures.Add($"{name}: any {set.Any()} and {own.Any()}, a walk {walked.Count}");
            }

            if (!set.ToArray().SequenceEqual(walked) || !own.ToArray().SequenceEqual(walked))
            {
                failures.Add($"{name}: a copy differs from a walk");
            }

            if (set.Contains(null) || own.Contains(null))
            {
                failures.Add($"{name}: holds null");
            }

            foreach (var candidate in candidates)
            {
                var held = walked.Contains(candidate);
                if (set.Contains(candidate) != held || own.Contains(candidate) != held)
                {
                    failures.Add($"{name}: {candidate} is {(held ? string.Empty : "not ")}in a walk");
                }
            }

            var questions = new Dictionary<string, Func<bool>>
            {
                ["its count"] = () => set.Count() == walked.Count,
                ["its count, by the interface of the implementation"] = () => own.Count() == walked.Count,
                ["whether it has any"] = () => set.Any(),
                ["whether it has any, by the interface of the implementation"] = () => own.Any(),
                ["null"] = () => set.Contains(null),
                ["null, by the interface of the implementation"] = () => own.Contains(null),
            };

            var one = candidates.FirstOrDefault(walked.Contains);
            if (one != null)
            {
                questions["an object that it holds"] = () => set.Contains(one);
                questions["an object that it holds, by the interface of the implementation"] = () => own.Contains(one);
            }

            var other = candidates.FirstOrDefault(v => !walked.Contains(v));
            if (other != null)
            {
                questions["an object that it does not hold"] = () => set.Contains(other);
                questions["an object that it does not hold, by the interface of the implementation"] = () => own.Contains(other);
            }

            foreach (var question in questions)
            {
                var allocated = Allocated(question.Value);
                if (allocated != 0)
                {
                    failures.Add($"{name}, {question.Key}: {allocated} bytes in 1,000 questions");
                }
            }
        }

        // Takes a set of a composite as a collection of one of its interfaces: it refuses a change, a walk
        // gives its objects and a copy goes where it is asked to.
        private static void CheckReadOnlyCollection<T>(IEnumerable<T> set, T[] items, T item)
            where T : class
        {
            var collection = Assert.IsType<ICollection<T>>(set, exactMatch: false);
            Assert.Equal(items.Length, Assert.IsType<IReadOnlyCollection<T>>(set, exactMatch: false).Count);

            Assert.True(collection.IsReadOnly);
            Assert.Throws<NotSupportedException>(() => collection.Add(item));
            Assert.Throws<NotSupportedException>(() => collection.Remove(item));
            Assert.Throws<NotSupportedException>(collection.Clear);

            // A walk by the type of the collection, and one that names no type.
            var walked = new List<T>();
            foreach (var walkedItem in collection)
            {
                walked.Add(walkedItem);
            }

            Assert.Equal(items, walked);

            var walkedWithoutAType = new List<object>();
            foreach (var walkedItem in (IEnumerable)collection)
            {
                walkedWithoutAType.Add(walkedItem);
            }

            Assert.Equal(items, walkedWithoutAType);

            // A copy goes to the index asked for and needs room from there on.
            var copy = new T[items.Length + 2];
            collection.CopyTo(copy, 1);
            Assert.Null(copy[0]);
            Assert.Equal(items, copy.Skip(1).Take(items.Length));
            Assert.Null(copy[^1]);

            Assert.Throws<ArgumentNullException>(() => collection.CopyTo(null, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => collection.CopyTo(copy, -1));
            Assert.Throws<ArgumentException>(() => collection.CopyTo(copy, 3));
        }

        private static long Allocated(object left, object right)
        {
            left.Equals(right);

            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 1000; i++)
            {
                left.Equals(right);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private static long Allocated(Func<bool> lookup)
        {
            lookup();

            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 1000; i++)
            {
                lookup();
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
